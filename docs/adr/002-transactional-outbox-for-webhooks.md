# ADR 002 — Transactional Outbox for Webhooks

## Status

Accepted.

## Context

When a payment succeeds, every active webhook endpoint must be notified. The naive
design calls the endpoint URLs inside the request (or fires a background task after
the response). Both have the same defect: **the database commit and the HTTP send are
two separate writes that can disagree.**

- Direct HTTP call: a slow or down endpoint either fails the payment request or is
  fire-and-forget — and a fire-and-forget send that dies with the process loses the
  event forever.
- Post-commit background task: the payment is committed, the process crashes before
  the send — the event is lost. This is the classic dual-write problem.

Webhook receivers also need delivery semantics that survive endpoint outages: retries,
bounded attempts, and a visible dead-letter state.

## Decision

**Transactional outbox.** `CreatePaymentUseCase` writes the payment row and one
`OutboxMessage` row per active endpoint in the **same `SaveChangesAsync`** — one ACID
transaction. If the payment commits, the intent to notify is durable; if it rolls
back, neither exists.

Delivery is a separate concern, owned by `OutboxWorker` (a `BackgroundService`):

1. **Claim** pending messages with
   `SELECT ... FROM outbox_messages WHERE "Status" = Pending ORDER BY "CreatedAtUtc"
   LIMIT n FOR UPDATE SKIP LOCKED` inside a transaction. `SKIP LOCKED` makes claiming
   safe across instances: concurrent workers never lock the same row, and a worker
   that dies mid-batch releases its locks for the others to pick up (at-least-once).
2. **Deliver** each claimed message through a named `webhook` HttpClient whose
   resilience pipeline (Microsoft.Extensions.Http.Resilience, Polly v8) provides
   retry with exponential backoff + jitter, a per-attempt timeout, and a circuit
   breaker. The payload is signed `X-Signature: HMAC-SHA256(secret, payload)`.
3. **Settle** the outcome in the same transaction: `Delivered` on 2xx; `DeadLetter`
   once the configured number of attempts (default 5) is recorded; otherwise the
   message stays `Pending` (e.g. circuit breaker open, endpoint inactive) for the next
   poll.
4. **Trace** — each message stores the originating request's W3C trace/span ids; the
   worker starts its `outbox.deliver` activity with that remote parent, so one
   distributed trace covers `POST /api/payments` through webhook delivery (Jaeger).

## Trade-offs

- **At-least-once, not exactly-once.** A worker crash between delivery and commit
  re-delivers the message. Consumers deduplicate with `X-Delivery-Id` (and the
  payload's `paymentId`). Trade-off accepted because outbox + idempotent consumers is
  the standard, simpler alternative to distributed transactions.
- **Delivery latency = poll interval** (default 1 s, configurable). Trade-off: events
  are never synchronous with the request, but the request path stays fast and the
  endpoint's availability stops mattering to it.
- **Fan-out is snapshotted at creation time.** Outbox rows target the endpoints active
  when the payment was created; endpoints registered later do not receive past events.
  Trade-off: predictable semantics for a demo gateway; a backfill/replay mechanism is
  the obvious extension.
- **The claim transaction is held during dispatch.** Row locks are held while HTTP
  attempts run (bounded by per-attempt timeout × attempts). Trade-off: simple
  correctness (a claimed message cannot be double-processed) in exchange for lock
  hold time; `SKIP LOCKED` keeps multi-instance throughput acceptable.
- **Dead-letter is terminal and visible.** After 5 attempts the message stops
  retrying and surfaces via `GET /api/outbox` (status, attempt count, last error).
  Trade-off: redelivery of dead letters needs an operator action — deliberate, so a
  permanently broken endpoint cannot spin forever.
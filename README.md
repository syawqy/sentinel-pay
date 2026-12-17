# SentinelPay

Idempotent payment & webhook gateway in **.NET 10**: payments that are safe to retry,
webhook delivery that survives endpoint outages, and one distributed trace from
`POST /api/payments` all the way to webhook delivery — with real PostgreSQL, Redis and
Jaeger in Docker, and no mocked database anywhere in the tests.

![Demo](docs/demo.gif)

**Live demo:** https://sentinel.syawqy.my.id

---

## What & Why

A payment API is only as good as its failure modes. Three of them decide whether a
gateway can be trusted with money:

- **Retries must not double-charge.** Clients time out, load balancers re-send, mobile
  networks flap. Every `POST /api/payments` carries an `Idempotency-Key`; the same key
  with the same payload replays the original response, and the same key with a different
  payload is rejected — never booked twice.
- **Events must not be lost between the database and the network.** A payment that
  commits but whose webhook send dies with the process is a lost event. So the
  `PaymentSucceeded` event goes into a **transactional outbox**: payment row + outbox
  row in one ACID `SaveChanges`, delivered later by a background worker.
- **Delivery must not take the endpoint's word for it.** Webhook receivers go down.
  The dispatcher retries with exponential backoff + jitter, a per-attempt timeout and a
  circuit breaker, signs every payload with HMAC-SHA256, and dead-letters after five
  attempts instead of spinning forever.

Why build it: it is the smallest system that exercises the four things a payments
service is actually judged on — idempotency, atomicity, resilient delivery and
observability — end to end, with the infrastructure (PostgreSQL, Redis, Jaeger) running
for real in Docker.

## Features

- **Idempotent payments** — `Idempotency-Key` required on `POST /api/payments`. A Redis
  `SETNX` in-flight lock (24 h TTL) serializes concurrent requests for the same key;
  completed requests replay their stored response byte-for-byte; a different payload
  under the same key gets `409 Conflict`. PostgreSQL's unique index is the final
  arbiter, so a Redis flush degrades to the database replay path instead of breaking.
- **Transactional outbox** — `PaymentSucceeded` is serialized into `outbox_messages`
  in the same `SaveChangesAsync` as the payment row, fanned out to every active webhook
  endpoint.
- **Resilient webhook dispatcher** — a `BackgroundService` claims pending messages with
  `SELECT ... FOR UPDATE SKIP LOCKED` (safe across instances) and delivers them through
  a Polly v8 pipeline: retry with exponential backoff + jitter, per-attempt timeout,
  circuit breaker. Every delivery carries `X-Signature: HMAC-SHA256(secret, payload)`;
  five failed attempts → `DeadLetter`, visible via `GET /api/outbox`.
- **ProblemDetails (RFC 9457)** — an `IExceptionHandler` maps domain exceptions
  (not-found, conflict, validation) to consistent `application/problem+json` bodies.
- **OpenTelemetry** — automatic instrumentation for ASP.NET Core, EF Core, HttpClient
  and StackExchange.Redis, plus a custom `SentinelPay.Outbox` ActivitySource. Each
  outbox row stores the originating request's trace ids, so the worker's delivery span
  joins the same distributed trace as the payment request (OTLP → Jaeger, or console).
- **Built-in sandbox receiver** — `POST /sandbox/webhook` records deliveries and
  verifies their signatures, so the whole loop can be demoed with curl.
- **OpenAPI + Scalar** — `GET /openapi/v1.json` and the Scalar UI at `/scalar/v1`.
- **Real-infrastructure tests** — Testcontainers PostgreSQL + Redis, WireMock.Net for
  webhook targets, `Microsoft.AspNetCore.Mvc.Testing` hosting the real API: the four
  scenarios from the spec plus unit tests and a gated E2E flow.

## Built-in dashboard

The API ships a zero-build frontend at `/` (vanilla JS + fetch under `wwwroot/`,
served via `UseDefaultFiles`/`UseStaticFiles`) so the whole gateway story is
visible without writing a client:

- **Create payment** — amount / currency / description plus an auto-generated
  `Idempotency-Key`; **Replay same request** re-sends the identical request and
  the badge flips to `REPLAYED` (the API answers with the stored body plus an
  `X-Idempotent-Replay: true` header).
- **Outbox — transactional delivery log** — auto-refreshing table of
  `PaymentSucceeded` messages: `Pending → Delivered / DeadLetter`, attempt
  count, last error and target endpoint.
- **Webhook endpoints** — register delivery targets (URL + HMAC secret) live.
- **Sandbox inbox** — deliveries received by the built-in receiver with the
  HMAC verdict (`valid` / `invalid`).
- **Payments** — booked transactions with their idempotency keys and replay
  flags.

Open <https://sentinel.syawqy.my.id> and watch one payment travel from the
form to a signed webhook delivery.

## Architecture

```mermaid
flowchart LR
  C[Client] -->|"POST /api/payments + Idempotency-Key"| MW[IdempotencyMiddleware: Redis SETNX lock, replay stored response]
  MW --> API[Controllers + IExceptionHandler ProblemDetails RFC 9457]
  API --> UC[CreatePaymentUseCase]
  UC -->|"Payment + PaymentSucceeded in ONE SaveChanges"| PG[(PostgreSQL: payments, outbox_messages, webhook_endpoints)]
  UC -->|"store response for replay"| RD[(Redis: idempotency results, 24h TTL)]
  W[OutboxWorker BackgroundService] -->|"SELECT ... FOR UPDATE SKIP LOCKED"| PG
  W --> D[WebhookDispatcher: Polly retry + backoff + jitter, timeout, circuit breaker]
  D -->|"POST + X-Signature HMAC-SHA256"| T[Webhook endpoints, incl. /sandbox/webhook receiver]
  D -->|"2xx Delivered / 5 attempts DeadLetter"| PG
  OTEL[OpenTelemetry: ASP.NET Core, EF, HttpClient, Redis + SentinelPay.Outbox source] -.->|OTLP| JA[Jaeger]
```

### Distributed trace (Jaeger)

One end-to-end trace connects `POST /api/payments` (Redis idempotency lock, PostgreSQL
atomic payment + outbox write) with the asynchronous `SentinelPay.Outbox` (`outbox.deliver`)
worker spans and the signed `POST /sandbox/webhook` deliveries:

![Distributed trace in Jaeger](docs/jaeger-trace.png)

## Quick start

```bash
make up      # docker compose up --build -d → API on http://localhost:8825, Jaeger UI on http://localhost:16686
make test    # dotnet test — Testcontainers PostgreSQL + Redis, WireMock.Net (offline)
make e2e     # end-to-end flow against the deployed app (https://sentinel.syawqy.my.id)
make smoke   # start the stack, then exercise the idempotency flow with curl
make down
```

Requirements: Docker (compose v2+) for `up`/`smoke`, the .NET 10 SDK for `test`/`e2e`.
EF migrations are applied automatically at startup, so one `make up` is a fully
running system.

### Idempotency in two curls

```bash
curl -X POST http://localhost:8825/api/payments \
  -H 'Content-Type: application/json' \
  -H 'Idempotency-Key: order-42' \
  -d '{"amount": 42.50, "currency": "USD", "description": "first order"}'

# 201 {"id":"...","amount":42.5,"currency":"USD","status":"Succeeded", ...}

curl -X POST http://localhost:8825/api/payments \
  -H 'Content-Type: application/json' \
  -H 'Idempotency-Key: order-42' \
  -d '{"amount": 42.50, "currency": "USD", "description": "first order"}'

# 201 with the IDENTICAL stored response — no second payment, no re-execution.
# A different body under the same key → 409 Conflict (ProblemDetails).
```

Watch the event travel: `GET /api/outbox` shows the `PaymentSucceeded` row move from
`Pending` to `Delivered` (or `DeadLetter`), and `GET /sandbox/webhook/deliveries` shows
the receiver-side inbox with the verified signature. In Jaeger
(http://localhost:16686), one trace contains the payment request *and* the webhook
delivery.

## Tests

`make test` runs the full suite offline: real PostgreSQL and Redis via Testcontainers,
WireMock.Net as the webhook target, and the API hosted through
`Microsoft.AspNetCore.Mvc.Testing`. No mocked database.

```text
$ dotnet test
Passed!  - Failed:     0, Passed:    13, Skipped:     0, Total:    13, Duration: 13 s - SentinelPay.IntegrationTests.dll (net10.0)
```

The four integration scenarios from the spec:

1. **Happy path + outbox** — `POST /api/payments` → 201; a `payments` row and an
   `outbox_messages` row exist (written in one transaction).
2. **Concurrency & idempotency** — 20 parallel requests with the same
   `Idempotency-Key` produce exactly one payment and byte-identical responses; a
   different payload under the same key → 409; a missing key → 400.
3. **Webhook retry & dead-letter** — a WireMock endpoint answering 500 is retried
   (exponential backoff + jitter) until the message becomes `DeadLetter` after the
   configured five attempts.
4. **HMAC verification** — the delivered payload's `X-Signature` equals an independent
   HMAC-SHA256 computation over the exact payload; a different secret changes it.

Plus unit tests (HMAC calculator, request hasher) and an E2E flow gated behind
`E2E_BASE_URL` (`make e2e`): register webhook → idempotent payment (×2) → sandbox
delivery with a valid signature → outbox row `Delivered`.

## Technical decisions

- **Idempotency with Redis + PostgreSQL, not Redis alone.** Redis provides the fast
  path (SETNX in-flight lock + stored responses); PostgreSQL's unique index on
  `idempotency_key` is the durable guarantee. A Redis flush degrades to the database
  replay path instead of losing idempotency. Full context and trade-offs in
  [ADR 001](docs/adr/001-idempotency-with-redis-and-postgres.md) — including why a
  payload mismatch is `409 Conflict` rather than `422`.
- **Transactional outbox instead of a direct HTTP call.** Calling endpoints from the
  request couples their availability to the payment and risks losing the event on a
  crash between commit and send. The outbox makes "payment committed ⇒ event durable"
  atomic; the worker claims with `FOR UPDATE SKIP LOCKED` so instances never double
  process. Trade-offs (at-least-once delivery, poll-interval latency, snapshotted
  fan-out) in [ADR 002](docs/adr/002-transactional-outbox-for-webhooks.md).
- **Controllers + middleware over minimal APIs.** The idempotency contract (required
  header, response capture/replay, 409 semantics) is cross-cutting and reads better as
  middleware than as per-endpoint filters; `[ApiController]` gives consistent
  model-validation ProblemDetails for free.
- **Testcontainers over mocked storage.** The scenarios are about database behavior
  (unique-index races, `FOR UPDATE SKIP LOCKED`, transactional writes) — mocking EF
  would test the mock. WireMock.Net covers only the external HTTP boundary.
- **Self-contained local & containerized workflow.** One command (`make up` /
  `make test`) brings up the full stack or runs the real-infrastructure test suite
  with zero external SaaS dependencies, matching the rest of the portfolio.

## HTTP surface

| Method & path | Purpose |
| --- | --- |
| `POST /api/payments` | Create a payment (requires `Idempotency-Key`; replays on retry) |
| `GET /api/payments/{id}` | Fetch one payment |
| `GET /api/payments` | List recent payments |
| `POST /api/webhooks` | Register a webhook endpoint (url + HMAC secret) |
| `GET /api/webhooks` | List registered endpoints |
| `GET /api/outbox` | Delivery log: status, attempts, last error, payload |
| `POST /sandbox/webhook` | Built-in sandbox receiver (records + verifies signature) |
| `GET /sandbox/webhook/deliveries` | Sandbox inbox |
| `GET /health` | Health probe |
| `GET /scalar/v1` | Scalar OpenAPI UI |
| `GET /openapi/v1.json` | OpenAPI document |

Headers sent to webhook endpoints: `X-Signature` (HMAC-SHA256 hex of the payload),
`X-Event-Type`, `X-Delivery-Id`, `X-Delivery-Attempt`, `Content-Type: application/json`.

## Repository layout

```text
src/SentinelPay.Domain/          entities (Payment, OutboxMessage, WebhookEndpoint),
                                 value objects (Money), domain events, enums
src/SentinelPay.Application/     use cases, repository/idempotency abstractions, DTOs
src/SentinelPay.Infrastructure/  EF Core + Npgsql, Redis idempotency store, outbox
                                 worker, Polly resilience pipeline, HMAC signing
src/SentinelPay.Api/             controllers, idempotency middleware, ProblemDetails
                                 handler, OpenTelemetry wiring, sandbox receiver
tests/SentinelPay.IntegrationTests/  four scenarios + unit tests + gated E2E flow
docs/adr/                        ADR 001 (idempotency), ADR 002 (transactional outbox)
```

## License

[MIT](LICENSE)
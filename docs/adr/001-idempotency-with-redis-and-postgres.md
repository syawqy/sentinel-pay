# ADR 001 — Idempotency with Redis and PostgreSQL

## Status

Accepted.

## Context

`POST /api/payments` creates money movement, so every retry must be safe: client
timeouts, mobile networks and load-balancer retries all re-send the same request, and
a double-charged customer is the failure mode this gateway exists to prevent. Two
stores are available with complementary properties:

- **Redis** — sub-millisecond reads/writes, atomic `SETNX`, TTLs, shared across API
  instances. But it is a cache: entries can expire or be flushed, and it is not the
  system of record.
- **PostgreSQL** — durable, transactional, and already written to for the payment
  itself. A unique index on `idempotency_key` gives a database-enforced guarantee —
  at the cost of a round trip per lookup.

The design question is how to combine them so that concurrent and retried requests are
cheap, correct, and survivable across a Redis flush.

## Decision

A hybrid, ordered strategy implemented by `IdempotencyMiddleware` (API) plus
`CreatePaymentUseCase` (Application):

1. **Completed request → replay.** The middleware stores the full response
   (status, content type, body bytes) of a completed request in Redis under
   `sentinel:idempotency:result:{key}` with a 24 h TTL. Any later request with the
   same key and same payload hash is answered from that entry without executing the
   use case again.
2. **In-flight lock → serialize.** Before executing, the middleware takes
   `sentinel:idempotency:lock:{key}` with `SETNX` + 24 h TTL. Concurrent requests for
   the same key do not stack database work: latecomers poll (bounded, 10 s) for the
   winner's stored result and replay it. The lock is released in a `finally`, so the
   TTL is only a backstop for a crashed instance.
3. **Payload mismatch → `409 Conflict`.** The request payload is hashed
   (SHA-256, stored as `payments.request_hash`). The same key with a different body is
   a conflict, not a silent replay.
4. **PostgreSQL is the source of truth.** `payments.idempotency_key` carries a unique
   index. If Redis lost the entry (flush/eviction), the use case falls back to a lookup
   by key: same hash → replay the stored payment; different hash → `409`. The unique
   index is the final arbiter of insert races: the loser catches `DbUpdateException`,
   re-reads the winner's row, and replays or conflicts accordingly.

### Why 409 and not 422 for a payload mismatch

Both are defensible; the choice is documented here because the spec allowed either.
`409 Conflict` was chosen because the conflict is about *state that already exists*
(the key is bound to a previous, different representation), which is exactly what
RFC 9110 defines for 409. `422 Unprocessable Content` would signal "the semantics of
this payload are wrong", which is not the case — the payload is fine, it just is not
the payload this key was issued for.

## Trade-offs

- **Redis accelerates, PostgreSQL guarantees.** A full Redis flush degrades to the
  database replay path (still correct, slightly slower) instead of breaking
  idempotency. Trade-off: two code paths must stay consistent — the middleware and
  the use case share the same hash function and conflict semantics to keep them so.
- **Stored responses are whole bodies.** Replaying byte-identical responses is the
  cheapest way to guarantee "identical responses" under concurrency. Trade-off: memory
  in Redis proportional to response size × 24 h of keys; bounded by the TTL.
- **Bounded waiting, not blocking.** Latecomers to an in-flight key poll for up to
  10 s and then get `409` ("retry shortly") rather than queueing indefinitely.
  Trade-off: a pathological slow first request turns concurrent duplicates into
  conflicts instead of silent waits — visible, retryable, and rare.
- **24 h TTLs.** Long enough to cover realistic client retry windows; short enough to
  keep Redis bounded. Trade-off: a key reused after 24 h starts a new request cycle
  (the database still prevents a duplicate payment via the unique index).
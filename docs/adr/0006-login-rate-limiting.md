# ADR 0006 – Throttling Failed Logins (429)

| Field | Value |
|---|---|
| Status | Accepted (approved in the review of PR #133; design in Sprint 3; implemented in the Final sprint with OpenAPI v0.2.6, #141) |
| Date | 2026-12-13 |
| Decision owner (A) | Mürsel – Lead Software Architect |
| Consulted (C) | Mehmet (US-02 owner, DevOps), Mirac (QA) |
| Informed (I) | Emir, Melih, Sıla |
| Related work | US-02, [NFR-SEC-05, NFR-SEC-08](../sprint2/nfr.md), [ADR-0002](0002-authentication-with-jwt.md), [OpenAPI v0.2.3](../api/openapi.yaml) (`POST /auth/login`), NFR open point O3, issue #104 |

## Context

`POST /auth/login` (US-02) accepts any number of attempts. Passwords are stored as PBKDF2 hashes and the response for an unknown e-mail is identical to the one for a wrong password (NFR-SEC-05), but nothing stops a script from trying thousands of passwords for one account. NFR-SEC-08 asks that "repeated failed logins are throttled: the 6th attempt within 1 minute from the same IP gets 429 with problem details", and NFR open point O3 asks that the `429` response is first added to the contract.

## Decision

**Login attempts are limited per client IP with ASP.NET Core's built-in rate limiter: at most 5 requests per minute to `POST /auth/login`; the 6th gets `429 Too Many Requests` as RFC 9457 problem details with `code = TOO_MANY_REQUESTS` and a `Retry-After` header.**

1. **Built-in middleware, no new package.** `builder.Services.AddRateLimiter(...)` with a named policy `"login"`: `PartitionedRateLimiter` keyed by `HttpContext.Connection.RemoteIpAddress`, a fixed window of 1 minute, `PermitLimit = 5`, `QueueLimit = 0`. Only the login action has `[EnableRateLimiting("login")]`; no other endpoint is limited.
2. **Same error format as everything else.** `OnRejected` writes problem details through the existing `ProblemDetailsSetup` (`status = 429`, `code = TOO_MANY_REQUESTS`, `detail = "Too many login attempts. Try again in a minute."`) and sets `Retry-After: 60`.
3. **Configurable.** `RateLimiting:Login:PermitLimit` and `RateLimiting:Login:WindowSeconds` in configuration (defaults 5 and 60). The integration tests use a separate test with its own partition, so the other login tests are not throttled. Docker Compose reads the limit from `LOGIN_PERMIT_LIMIT` (default 5); the E2E job in CI sets it to 1000, because the tests log in often.
4. **Contract first (O3).** `429` and the `TOO_MANY_REQUESTS` code are added to `POST /auth/login` in OpenAPI before the code is merged; the Web App shows the message from `client.js`.
5. **Counted per IP, not per account.** Counting per account would let an attacker lock out a real user by sending wrong passwords for their e-mail.
6. **Every attempt counts, successful ones too.** The built-in limiter decides before the request reaches the controller, so it cannot know whether the password was right. This matches NFR-SEC-08, which counts *attempts* ("the 6th login attempt within 1 minute"). A real user logs in once and is never affected; only a client that logs in more than 5 times a minute from one IP is slowed down.
7. **Behind a reverse proxy** (not in Sprint 3/Final, the compose stack has no proxy) the forwarded-headers middleware must run first so the real client IP is used.

## Consequences

**Positive**

- Online password guessing becomes slow (5 tries per minute per IP) at no cost for normal users.
- No new library, no database table: the counters live in memory.
- Consistent with the existing error format and testable with one integration test (6 calls → 5 × 401, 1 × 429).

**Negative and accepted**

- Counters are in memory per API instance: they are lost on restart and not shared between instances. Fine for the single-instance deployment of ADR-0001.
- Many users behind one NAT (for example the campus network) share one IP; 5 attempts per minute is high enough for real users and is configurable.
- Successful logins also use up the limit (point 6). Counting only failures would need a custom limiter that runs after the password check (for example a per-IP counter incremented in `LoginService` on 401); this is left as an option if the simple limiter turns out to be too strict.
- Not implemented in Sprint 3: NFR-SEC-08 is *Could*, the contract change was open (O3), and the MVP stories had priority.

## Alternatives considered

**Lock the account after N wrong passwords.** Rejected: it lets anybody lock out any user whose e-mail they know (denial of service).

**CAPTCHA after failed attempts.** Rejected: needs an external service and changes the login screen; too heavy for the course project.

**Rate limiting in a reverse proxy (nginx).** Postponed: there is no proxy in the compose stack. It can replace the in-app limiter if a proxy is added.

**Distributed counters in Redis.** Rejected: adds a container for a single-instance API.

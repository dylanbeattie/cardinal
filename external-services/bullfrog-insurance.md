---
title: Bullfrog Insurance
parent: External Services
nav_order: 5
---

# Bullfrog Insurance

A simulated motor insurer: XML, a bearer token, and quotes that take a few seconds to work out, so a client sends
a request, then polls until the quote is ready.

The code is in `code/src/Cardinal.Simulators.Bullfrog`, and runs at `http://localhost:5239`. Its home page (`/`) is
the integration guide: requesting a quote, polling for the reply and binding a policy.

| | |
|---|---|
| Format | XML |
| Security | Bearer token: `bullfrog-demo-token` |
| Quotes | Asynchronous: `202 Accepted` with a `Location`, then poll until it isn't `PENDING` (3 seconds) |
| Engine size | cc: `1198` |
| Money | Pence: `16119` |
| Dates | `dd/MM/yyyy` |
| Errors | HTTP `200 OK`, with `Status="ERROR"` and a code (`E100`, `E101` and so on), one at a time |
| Simulated failures | Real status codes (`500`, `429`), with the same XML: `E500`, `E429` |
| Quotes last | 14 days |

| Endpoint | |
|---|---|
| `POST /quotes` | Request a quote |
| `GET /quotes/{reference}` | Poll for the reply: `PENDING`, `QUOTED`, `DECLINED` or `BOUND` |
| `POST /quotes/{reference}/bind` | Bind the policy, with the payment reference |

Bullfrog declines drivers under 21 and engines of 3,000cc or more. The quote delay is `Bullfrog:QuoteDelaySeconds`
in configuration.

{: .talk }

Bullfrog's errors come back as `200 OK`, but its failures don't. What does that do to a client's retry policy,
which looks at status codes? Which of Bullfrog's errors are worth retrying?

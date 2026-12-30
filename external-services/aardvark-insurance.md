---
title: Aardvark Insurance
parent: External Services
nav_order: 4
---

# Aardvark Insurance

A simulated motor insurer: JSON, HTTP Basic authentication, and a quote in the response to the request.

The code is in `code/src/Cardinal.Simulators.Aardvark`, and runs at `http://localhost:5238`. Its home page (`/`) is
the integration guide: requesting a quote, reading the reply and activating a policy.

| | |
|---|---|
| Format | JSON, camelCase, with `UPPER_CASE` codes |
| Security | HTTP Basic: `cardinal` / `aardvark-demo-password` |
| Quotes | Synchronous |
| Engine size | Litres: `1.2` |
| Money | Pounds: `207.52` |
| Dates | `yyyy-MM-dd` |
| Declines | `422 Unprocessable Entity` |
| Invalid requests | `400 Bad Request`, with a validation problem naming every field |
| Quotes last | 30 days |

| Endpoint | |
|---|---|
| `POST /api/v1/quotes` | Request a quote |
| `GET /api/v1/quotes/{quoteId}` | Read a quote again |
| `POST /api/v1/quotes/{quoteId}/activate` | Activate the policy, with the payment reference |

Aardvark declines drivers with a provisional licence and vehicles worth more than £75,000. It's a little dearer
than the others for young drivers, and cheaper for drivers over 70.

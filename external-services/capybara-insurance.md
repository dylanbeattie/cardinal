---
title: Capybara Insurance
parent: External Services
nav_order: 6
---

# Capybara Insurance

A simulated motor insurer: OAuth 2 client credentials, then snake_case JSON in a `{ "data", "errors" }` envelope.

The code is in `code/src/Cardinal.Simulators.Capybara`, and runs at `http://localhost:5240`. Its home page (`/`) is
the integration guide: getting a token, requesting a quotation and creating a policy.

| | |
|---|---|
| Format | JSON, snake_case, in an envelope |
| Security | OAuth 2 client credentials: client `cardinal`, secret `capybara-demo-secret`; tokens last an hour |
| Quotes | Synchronous |
| Engine size | cc: `1198` |
| Money | Minor units, with a currency: `{ "amount_minor": 21858, "currency": "GBP" }` |
| Dates | ISO 8601 dates and date-times |
| Licence history | Months, not years |
| Cover | Numbered levels: `1` comprehensive, `2` TPFT, `3` TPO |
| Invalid requests | `422 Unprocessable Entity`, with every error and its field |
| Quotes last | 30 days |

| Endpoint | |
|---|---|
| `POST /oauth/token` | Get an access token |
| `POST /v2/quotations` | Request a quotation |
| `GET /v2/quotations/{id}` | Read a quotation again |
| `POST /v2/quotations/{id}/policy` | Create the policy, with the payment reference |

Capybara doesn't offer third party only cover, and declines international licences and vehicles more than 20 years
old. Set `Capybara:TokenLifetimeSeconds` low to watch a client deal with expired tokens.

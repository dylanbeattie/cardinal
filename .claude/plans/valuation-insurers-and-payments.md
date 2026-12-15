# Vehicle Valuation, Three Insurers and the Payment Simulator

Five more simulated external services, in the same solution as the Vehicle Information Service, built the same
way: minimal APIs, the Cardinal Failure Simulator on every API endpoint, an HTML home page with the integration
docs, a `.http` file and a handbook page each.

## Shared Shape

- Each service has a `<Name>Service` static class with `Add<Name>(builder)` and `Map<Name>(app)`, so `Program.cs`
  is four lines and the tests can host the real service on a `TestServer`.
- Ports: valuation 5237, Aardvark 5238, Bullfrog 5239, Capybara 5240, payments 5241 (vehicle information is 5236).
- Demo credentials live in `appsettings.json`, and the home page says what they are: these are simulators.
- State (quotes, policies, tokens, payment sessions) is in memory, and lost on restart.

## Vehicle Valuation (`Cardinal.VehicleValuationService`)

`POST /v1/valuations` with make, model, year, fuel, engine size and mileage. Returns an estimate with a low-high
range. No real data: a made-up price when new (by make tier, engine size and fuel, with a stable per-model
variation), depreciation by age, an adjustment for mileage against the average, a floor, and a bump for classics.
The same input always gives the same value.

## Insurers

A shared library, `Cardinal.Insurers.Underwriting`, holds what the three have in common:

- `Proposal`: the normalised request (driver, licence, no-claims, vehicle, value, cover, start date).
- `Appetite`: each insurer's prices and decline rules. `Underwriter.Decide` turns a proposal into `Quoted` or
  `Declined`, deterministically (same proposal, same price).
- `QuoteBook`: quotes, expiry and policy activation (idempotent for the same payment reference).

Each insurer differs in everything the integration sees:

| | Aardvark | Bullfrog | Capybara |
|---|---|---|---|
| Format | JSON, camelCase, `SCREAMING_CASE` codes | XML | JSON, snake_case, `{ data, errors }` envelope |
| Security | HTTP Basic (username/password) | Static bearer token | OAuth 2 client credentials |
| Flow | Synchronous | Asynchronous: 202, then poll until ready | Synchronous |
| Engine size | Litres (1.6) | cc (1598) | cc (1598) |
| Money | Pounds (612.34) | Pence (61234) | Minor units in an object |
| Dates | `yyyy-MM-dd` | `dd/MM/yyyy` | ISO 8601 date-times |
| Errors | 400 validation problem; 422 for a decline | HTTP 200 with `Status="ERROR"` and an error code | 422 with an `errors` array |
| Declines | Provisional licences; cars over £75,000 | Drivers under 21; engines 3,000cc and over | International licences; cars over 20 years old; no TPO |

Activation takes the quote ID and the payment reference.

## Payment Simulator (`Cardinal.PaymentService`)

Stripe's flow, without its user experience: create a session (amount, description, success, cancel and callback
URLs) with an API key; send the customer to the session's payment page, which says plainly that it's a simulation,
"You are paying £X", with Confirm and Cancel buttons and no card fields; redirect back; a callback when paid; check
the status; refund (for 0205's compensating actions). Sessions expire.

## Verification

Tests on a `TestServer` for each service: the happy path, authentication, validation, declines, expiry, activation
retries, Bullfrog's pending-then-ready, Capybara's token flow, the payment flow and refunds. Build, run all tests,
run each service and call its `.http` examples.

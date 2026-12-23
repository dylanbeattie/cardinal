# 0102: The Naïve Implementation

## Context

Episode 0102 needs its code: a slick-looking MVC monolith that calls every external service synchronously, inside
its controllers. It works while every service works, and 0103 then breaks it. `SPEC.md` left several decisions
open; this plan records the answers from the interview, and how to build it.

## Decisions

| Topic | Decision |
|---|---|
| Blocking | No `async` in our app code: `HttpClient.Send()`, `SaveChanges()`, MailKit's blocking `Send()`, `Thread.Sleep()` while polling Bullfrog. No `.Result` |
| Structure | All logic in the controllers, with one private method per insurer. No adapter or client classes |
| State | One database row per quote request, with its GUID in the URL. No session or cookies |
| Failures | No `try`/`catch`. If any insurer fails, the customer gets the error page and loses every quote |
| Bad registration | A 400 from the vehicle service becomes a validation message on the form. Everything else throws |
| Duplicates | Get My Quotes is POST, save, redirect. Each POST adds another set of quotes and sends another email |
| Payment | Redirect only: check the session and activate the policy when the customer returns. No `callbackUrl` |
| Email | Sent in the request with MailKit, through a one-method `IMailSender`. Lists the quotes and links to the results |
| Mail catcher | Mailpit, run from the console (SMTP 1025, inbox 8025). Goes into Aspire in 0202 |
| Start date | New field on the cover page, defaulting to tomorrow, up to 60 days ahead |
| Car value | Editable, filled in with the estimate. No mileage is sent |
| HTTP mocks | `JustEat.HttpClientInterception` 6.0.0. Every `HttpClient` must come from `IHttpClientFactory` |
| `/elements` | Kept |
| Left to 0203 | Retrieve my Quotes by email address |

My assumptions: declines aren't failures, so they appear in the results with the insurer's reason (Aardvark sends
them as `422`). Prices are annual only, cheapest first.

## Code

In `01-introduction/0102-a-naive-implementation/code/`:

```
Cardinal.slnx, global.json, .editorconfig      copied from sketches/ (new paths in the .slnx)
src/Cardinal.WebApp/                           copied from sketches/Cardinal.WebApp, without bin, obj or .vs
tests/Cardinal.WebApp.Tests/
```

**Packages:** `Microsoft.EntityFrameworkCore.Sqlite` 11.0.1 and `MailKit` 5.2.0.

**Pages**

| Controller | URL | What the POST does |
|---|---|---|
| `HomeController` | `/` | Registration form: looks up the vehicle, creates the row |
| `QuoteController` | `/quote/{id}/vehicle` | Shows the vehicle; saves the email address, then gets the valuation |
| | `/quote/{id}/value` | Saves the confirmed or corrected value |
| | `/quote/{id}/driver` | Saves title, names, date of birth, licence type and years held (0 to 25+) |
| | `/quote/{id}/cover` | Saves cover, no-claims bonus and start date, then gets quotes from all three insurers in turn, saves them, sends the email, redirects |
| | `/quote/{id}/quotes` | Results, each with a Buy This Policy button |
| `PaymentController` | `/payment/{quoteId}/start` | Creates the payment session, redirects to `paymentUrl` |
| | `/payment/{quoteId}/complete` | (GET) Checks the stored session is `paid`, activates the policy, shows the policy number |
| | `/payment/{quoteId}/cancelled` | (GET) Back to the quotes |

**Data:** `CardinalDbContext` with `QuoteRequest` (vehicle, value, driver and cover in one flat table) and `Quote`
(insurer, its reference, premium, excess, decline reason, payment session, payment reference, policy number).

- In-memory SQLite, `Mode=Memory;Cache=Shared`, with one connection held open for the app's lifetime and
  `EnsureCreated()` at startup. One shared connection would break when a customer double-clicks. Data is lost on restart.
- Quotes are saved only after all three insurers reply, and the policy only after activation. So a failed
  activation leaves Cardinal with no record of the payment, which 0103 needs.

**Mappings to get right** (contracts are in `external-services/code/src/*/*Messages.cs`, `*Codes.cs` and `*.http`)

- Fuel: Petrol, Diesel and Electric map directly; `Hybrid Electric (Clean)` and `Electric Diesel` are hybrid;
  anything else is other. An electric car's `engineSize` is null: send 0 to the insurers.
- Year comes from `manufactureDate`. The service sends `engineSize` as a string.
- Aardvark: litres, pounds, Basic authentication. Bullfrog: cc, `dd/MM/yyyy`, premium in pence but car value in
  pounds; check `Status="ERROR"` on a `200 OK`. Capybara: a new token for each request, months, minor units,
  numbered cover levels.
- Bullfrog: poll first, then sleep a second while it's `PENDING`, with no limit.

**Configuration:** `appsettings.json` holds the six service URLs (5236–5241), the demo credentials and the SMTP host
and port.

**Style:** add form, table and button styles to `Styles/site.scss`, using the existing variables. Use semantic HTML,
tag helpers and the existing jQuery validation. Change the page title suffix to "Cardinal".

**CSRF:** test a cross-site POST against .NET 11's automatic protection, as the baseline review planned. Add
`AutoValidateAntiforgeryTokenAttribute` only if the POST gets through.

Result: the POST got through, so the filter is on for every form.

## Tests

xUnit v3 and Shouldly, as in `external-services/code/tests`, plus `Microsoft.AspNetCore.Mvc.Testing` 11.0.1 and
JustEat's library, which throws on any request that isn't registered. Each test has its own database and a
hand-written fake `IMailSender`.

- **Controller tests** call actions directly: vehicle lookup, bad registration, valuation, each insurer's request
  and reply, declines, Bullfrog pending then quoted, payment, activation.
- **HTTP tests** use `WebApplicationFactory`: the whole journey from registration to policy number, validation
  errors, one insurer returning 500 (error page, no quotes saved), two POSTs giving duplicate quotes, and payment
  succeeding but activation failing.

Nothing tests the MailKit sender itself, so check it by hand with Mailpit.

## Documents

- `.claude/plans/`: copy this plan to `0102-naive-implementation.md`, and move `SPEC.md` there as `0102-spec.md`, so
  it isn't in the download ZIP.
- **0102 `index.md`**: a tour of the finished app. Running It (the external services, Mailpit, the app), the journey,
  the main code using `{% example %}` with no `mark_lines` (every file is new), where the state lives, what a waiting
  request costs, Tests. `script.md` isn't touched.
- **`OVERVIEW.md`**: add the start date to step 6; move quotes by email from 0203 to 0102; add a note to 0202 to run
  Mailpit from the Aspire/container setup. Keep the existing uncommitted edits.
- **0103 `index.md` and `script.md`**: change only the underwriter line, to "An underwriter returns an error: the
  customer loses every quote, including the good ones".

## Verification

1. From `code/`: `dotnet build` with no warnings, `dotnet test`, and `dotnet format --verify-no-changes`.
2. Run all six services and the app, and complete the journey in a browser with `AB12CDE`, buying a policy from each
   insurer. Check phone and desktop widths.
3. Check the email in Mailpit. It isn't installed on this machine, so Dylan needs to install it or do this step.
4. Use the failure dashboards to check what 0103 needs: a slow lookup, one insurer failing, and a failed activation
   after payment.
5. `bundle exec jekyll build`, then check the 0102 page. Its ZIP and download links only appear once the code has been
   `git add`ed. Nothing gets staged or committed unless Dylan asks.

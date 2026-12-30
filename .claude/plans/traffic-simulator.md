# The Cardinal Traffic Simulator

## Context

Dylan wants to run dozens or hundreds of simulated customers against Cardinal with one command, and see how the system
behaves under load. Viewers should be able to use it too.

It's easy because every episode from 0101 to 0402 has the same pages, the same form fields and the same address,
`http://localhost:5042`. One client works with all of them, and Cardinal doesn't change.

Dylan's choices: it's for viewers too, so it goes in `external-services`; it has a live console table; and its users
behave like real people unless told otherwise.

## What It Looks Like

```powershell
cd external-services/code/src/Cardinal.TrafficSimulator
dotnet run                                          # 50 users, until Ctrl+C
dotnet run -- --users 200 --minutes 5
dotnet run -- --users 100 --pause 0 --buy 100       # as fast as possible, and everybody buys
```

| Setting | Default | |
|---|---|---|
| `Users` | 50 | Customers at any one time. When one finishes, a new one arrives |
| `RampUpSeconds` | 10 | How long until they've all arrived |
| `Minutes` | 0 | 0 means until Ctrl+C |
| `Pause` | 2 | Average seconds on each page, varied at random |
| `Buy` | 33 | Percentage of customers with a quote who go on to pay |
| `Cancel` | 10 | Percentage who change their mind on the payment page |
| `Leave` | 2 | Percentage who give up at each page |
| `Url` | `http://localhost:5042` | Local addresses only: it refuses to run against anything else |

While it runs, a table updates in place:

- **Each step** (home, finding the car, value, driver, cover, quotes, payment, policy): users there now, requests,
  errors, and typical (p50) and slow (p95) response times.
- **Waiting**: how long customers wait for the car, for the last quote, and for the policy. Pages can stay fast while the
  queues fill up, so this is the number that matters from 0202 onwards.
- **Results**: quotes received, declined and too late, for each insurer; policies, refunds, cancellations and customers
  who left; and the last few errors.

On Ctrl+C, or when time's up, it prints the same numbers as a summary.

## How It Works

A `Shopper` behaves like a browser. It looks at the page it's been given and decides what to do, rather than following a
fixed list of URLs. That's why one version works for every episode.

| It sees | It does |
|---|---|
| A form with fields | Fills in the ones it knows, keeps the hidden ones (antiforgery token, `RoundId`), and submits |
| `progress[data-status-url]` or `[data-state-url]` | Checks once a second, as our scripts do, then reloads the page |
| `#quotes[data-list-url]` | Connects to `/hubs/quotes` and asks for the list when told to, as `quotes.js` does, until there are no `.spinner`s left |
| "Buy This Policy" buttons | Chooses the cheapest, or leaves |
| The payment page | Confirms or cancels |
| "We can't find your car" | Clicks Try Again, up to three times |
| The same form again, an error page, or a page it doesn't know | Records an error, and leaves |

- Each shopper has its own cookies and connections, and is a new customer each time, with a random valid registration
  number and an `@example.com` email address. The emails go to Mailpit.
- Requests time out after 100 seconds, so that we see the slow ones instead of giving up on them.
- It opens a SignalR connection for each customer on the quotes page, because real browsers do.

## Files

(As built: `System.CommandLine` replaced `Microsoft.Extensions.Hosting` and `appsettings.json`, and the tests' stub site uses
a real port, because the simulator needs real cookies, redirects and web sockets.)

New project, `external-services/code/src/Cardinal.TrafficSimulator`, in the existing solution. One type per file, and it
follows that folder's `.editorconfig` and the `cardinal-csharp` skill.

- `Program.cs`: settings from the command line and `appsettings.json`, then start the shoppers and the table
- `TrafficSettings.cs`
- `Shopper.cs`: the table above
- `Browser.cs`: cookies, redirects, timing, submitting forms
- `Customer.cs`: random but valid answers
- `Statistics.cs` and `Dashboard.cs`

Packages: `Spectre.Console` (the table), `AngleSharp` (reading HTML and forms), `Microsoft.AspNetCore.SignalR.Client` and
`Microsoft.Extensions.Hosting`. It isn't a service, so it has no Dockerfile entry, no compose entry and no failure
dashboard.

Tests go in `tests/Cardinal.ExternalServices.Tests/Traffic/`:

- Every generated registration number is accepted by the real `RegistrationNumber.TryParse`.
- A shopper gets from the home page to a policy on a small stub site, using `TestHost` as the other tests do.
- A rejected form, a 500 and a lookup that never works each end the visit and are counted, without looping for ever.
- Percentiles, and refusing an address that isn't local.

Documentation:

- `external-services/traffic-simulator.md`, `nav_order: 8`: how to run it, what the numbers mean, and a `{: .talk }` on
  what to look for. It includes only results that I've measured.
- A line in `external-services/index.md`, and one in the External Services part of `.claude/CLAUDE.md`.
- A copy of this plan in `.claude/plans/traffic-simulator.md`.

No episode page or script changes.

## What I Expect It to Show

These are predictions to check, not claims for the page:

- **0102**: requests take as long as the external services do, so every customer's page is slow.
- **0203 to 0301**: Bullfrog takes 3 seconds a quote, and each quote service handles 10 messages at once, so about 3
  quotes a second at best. A hundred users will probably ask for more than that, so Bullfrog's queue grows and its quotes
  start missing the 30-second deadline, while the web pages stay fast.
- **0401 and 0402**: NServiceBus's default is one message at a time for each processor, so the limit depends on the
  computer.

The simulator, Cardinal and Docker all share one laptop. The page has to say that these numbers are for comparing one
episode with another, not for predicting production.

## Verification

1. Build and run all the external services' tests, with no warnings.
2. Run it with 5 users, `--buy 100`, against **0102, 0205 and 0402**. These cover the three versions of the quotes and
   payment pages. Every visit should end in a policy or a declined quote, with no errors.
3. Run 100 users for a few minutes against 0205 and 0402. Compare its totals with the database (quote rounds and
   policies), and its waiting times with the queues in RabbitMQ.
4. Turn on failures in the dashboards, and check that the errors and late quotes show up in the table.
5. Check that the simulator isn't the bottleneck: its own CPU use at 200 users, and that Ctrl+C prints the summary.
6. `bundle exec jekyll build`.

If a run finds a bug in Cardinal, I'll report it, not fix it as part of this. Nothing is committed or pushed until Dylan
asks.

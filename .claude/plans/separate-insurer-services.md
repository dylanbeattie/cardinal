# One Service for Each Insurer

## Context

From 0203 onwards, `Cardinal.QuoteService` runs three times, and a setting tells each copy which insurer it's for. That
needs a `switch` in `Program.cs`, a made-up application name in the AppHost so that each copy gets its own queue, and one
settings file with all three insurers' passwords in it.

Dylan wants three separate services, `Cardinal.Insurers.Aardvark`, `.Bullfrog` and `.Capybara`, with what they share in a
class library, `Cardinal.Insurers.Common`.

The simulated insurers in `external-services` already have those names. Dylan's decision: rename them to
`Cardinal.Simulators.Aardvark`, `.Bullfrog` and `.Capybara`.

It starts in 0203, and every later episode has a copy: **0203, 0204, 0205, 0301, 0401 and 0402**. Cardinal's behaviour
doesn't change.

## The New Projects

`Cardinal.QuoteService` goes. In each episode:

| Project | Contents |
|---|---|
| `Cardinal.Insurers.Common` (class library) | `IInsurer`, `InsurerQuote`, `QuoteRequestedHandler`, `PolicyPaidForHandler` (from 0205), and a new `InsurerExtensions` |
| `Cardinal.Insurers.Aardvark`, and the other two (workers) | `AardvarkInsurer`, `Program.cs`, `appsettings.json`, `launchSettings.json` |

Each `Program.cs` is the same, apart from the names:

```csharp
var builder = Host.CreateApplicationBuilder(args);
builder.AddInsurer<AardvarkInsurer>();
builder.Build().Run();
```

- `AddInsurer<T>()` has what `Cardinal.QuoteService/Program.cs` does now, without the `switch`: `HttpClient`, `Retry`,
  messaging, the handlers and the insurer. Later episodes add to it: the circuit breaker (0204), `PolicyPaidFor` (0205),
  telemetry (0301) and `AddEndpoint` (0401). Three programs need it from the start, so it passes the rule of three.
- **Classes become `AardvarkInsurer`** and so on. A class called `Aardvark` in a namespace called
  `Cardinal.Insurers.Aardvark` is awkward to refer to from other `Cardinal` code.
- **Each service has only its own insurer's address and password.** `Retry` and `CircuitBreaker` settings are in all
  three, so each insurer can be tuned separately. The setting names don't change.
- **Queues need no special setup.** `MessageConsumer` already names a queue after the program, so the `Insurer` and
  `DOTNET_APPLICATIONNAME` variables both go. In 0401 and 0402, the endpoint's name is
  `builder.Environment.ApplicationName`, which gives `Cardinal.Insurers.Aardvark`.
- The names in the Aspire dashboard stay the same, such as `aardvark-quotes`, so the traces on 0301's page are still right.

Files move with `git mv`, so their history is kept. In each episode, `Cardinal.slnx`, `AppHost.cs`, `Cardinal.Tests.csproj`
and `InsurerTests.cs` change to match. In 0401 and 0402, `EndpointTests` has to exclude the four new assemblies.

## The Pages

| Page | Change |
|---|---|
| 0203 | Most of Step 2. The commands create four projects. The interface, handler and `AddInsurer` go in `Common`, then Aardvark is a whole service, then the other two. "Three Copies, Three Queues" becomes "Three Programs, Three Queues" |
| 0204 | The circuit breaker is registered in `Common`, and its settings go in three files |
| 0205 | New paths. "Ten copies of six programs" becomes eight programs, and "six logs" becomes eight |
| 0301 | New paths, line numbers, and `AddTelemetry` for the insurers goes in `AddInsurer` |
| 0401 | The paragraph and example about naming the quote service's endpoint, plus the line counts |
| 0402 | `Cardinal.Insurers.Aardvark` in the ServicePulse steps, where to delete the circuit breaker, and the line counts |

0203 should say what this buys: each insurer can be stopped, changed and deployed separately, and knows only its own
password. It should also say what it costs. A new `{: .talk }`: if we change `Common`, how many services do we have to
deploy? In 0203, "adding a fourth insurer means writing one class" becomes a small project.

No "What We'll Cover" list or script changes, so the public board doesn't either.

## The Simulators

In `external-services/code`, rename the three projects, their folders and their namespaces. Update the solution, the
`Dockerfile` comment, `compose.yaml`, the tests, the three insurers' pages, `index.md`, `OVERVIEW.md` and `.claude/CLAUDE.md`.

Docker image names, ports, APIs, passwords and page addresses stay the same, so images that people have already built still
work. Old plans in `.claude/plans/` stay as they are.

## Also

- Update the `nservicebus` skill (endpoint names, line counts), and check `cardinal-csharp` for old names.
- Copy this plan to `.claude/plans/separate-insurer-services.md`.
- Ignored `bin` and `obj` folders will be left behind where projects have moved. Check that there's nothing else in them,
  then delete them.

## Order of Work

1. Rename the simulators, and run their tests.
2. Change 0203's code and get its tests passing. Then use a script to make the same change in the other five episodes, and
   fix by hand what's different in each.
3. Update the pages, with a script to recalculate `lines` and `mark_lines` where a file has only moved or shifted.

## Verification

1. Build and test all six episodes and the external services. There should be no new warnings, and the same number of tests
   in each as before (0301: 119, 0401: 111, 0402: 110).
2. Rebuild the three simulators' images with `docker compose build`, and check that they answer.
3. Run 0203, 0205, 0301, 0401 and 0402 under Aspire, one at a time, with the Traffic Simulator. All three insurers should
   answer every customer, and from 0205 every purchase should end in a policy, with no errors.
4. In RabbitMQ, check that each insurer has its own queue, named after its program.
5. In 0401, break Aardvark and check that its circuit opens while Bullfrog and Capybara carry on.
6. `bundle exec jekyll build`, the check for lines over 100 characters, and the check for highlighted lines.
7. Search for `QuoteService`, `DOTNET_APPLICATIONNAME` and old simulator names. Only old plans should have any left.

Nothing is committed or pushed until Dylan asks.

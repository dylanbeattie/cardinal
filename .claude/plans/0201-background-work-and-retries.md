# 0201: Background Work and Retries

Take the vehicle lookup out of the request, retry it, and give the customer a page to look at while they wait.
Starts from 0102's code (0103 has none).

## Code

- `QuoteRequest` is saved as soon as we have a registration number. The car's columns become nullable, and a
  `VehicleStatus` says where the lookup has got to: `LookingUp`, `Found`, `NotRecognised` or `Unavailable`.
- `Background/VehicleLookup.cs`: the message. `Channel<VehicleLookup>` is a singleton; unbounded, to keep it simple.
- `Background/VehicleLookupWorker.cs`: a `BackgroundService` that reads the channel, calls the service, saves the
  result. Three attempts. Timeouts double (5s, 10s, 20s), and so do the waits between attempts (1s, 2s), because a
  service that fails quickly would otherwise use up all three in milliseconds. A 400 is an answer, so isn't retried.
  Ten lookups at once, so one slow car doesn't hold up everybody else. Timings are in `appsettings.json`.
- `HomeController`: save, queue, redirect.
- `QuoteController.Vehicle`: one view for each status. New actions: `VehicleStatus` (JSON, for polling) and `Lookup`
  (try again, after a failure).
- `wwwroot/js/vehicle-lookup.js`: polls once a second, and reloads the page when there's an answer.
- Tests: the worker, the new pages, and the journey.

## Not Included

- Polly / `Microsoft.Extensions.Http.Resilience`: we're building this by hand to see how it works. Mention it.
- Jitter and `Retry-After`: discussion points.
- The valuation service: the exercise.
- Picking up unfinished lookups after a restart: shown as the problem that 0202's queues fix. The page demonstrates
  it with a database file, set on the command line, because the in-memory database would lose everything anyway.

## Page

Small steps, each of which builds and runs: save first; the channel; the worker; the controller; the waiting page;
failures; longer timeouts; waits; several at once; what we've lost; tests; exercise.

## Verification

Build and test the final code, build each stage of the walkthrough in a scratch copy, run the real app against the
real simulated services with failures switched on, and build the site.

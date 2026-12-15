---
title: Cardinal Failure Simulator
parent: External Services
nav_order: 1
---

# Cardinal Failure Simulator

Real external services are slow, fall over, rate-limit us and occasionally send back nonsense. Ours need to do the
same, on demand, so we can watch Cardinal cope (or not). Every simulated service uses one small library to do
that: the Cardinal Failure Simulator, in `code/src/Cardinal.FailureSimulator`.

## Failure Modes

| Failure | What the client sees |
|---|---|
| Delay | The response arrives, eventually: a random wait between the shortest and longest delay |
| Drop the connection | No response at all; the connection is closed |
| 500 Internal Server Error | A 500 with a problem details body |
| 429 Too Many Requests | A 429 with a `Retry-After` header |
| Garbage | The right status code and content type, but the body is cut off partway through, so it can't be parsed |

The four failure chances share one roll of the dice, so they add up: 10% disconnects and 20% server errors means
30% of requests fail. They can't total more than 100%. The delay has its own roll, so a request can be slow and
then fail as well.

{: .note }

Only endpoints we mark can fail. Health checks, OpenAPI documents and the dashboard itself always work.

## Using It in a Service

```csharp
builder.Services.AddFailureSimulation(builder.Configuration);

var app = builder.Build();
app.UseFailureSimulation();

app.MapGet("/vehicles/{registration}", GetVehicle).WithFailureSimulation();   // or a whole route group
app.MapFailureSimulationDashboard();                                         // the dashboard, at /failures
```

MVC controllers and actions use the `[SimulateFailures]` attribute instead of `.WithFailureSimulation()`.

A simulated 500 or 429 has a problem details JSON body. A service with its own error format registers its own
`IFailureResponses`, after `AddFailureSimulation`, so its failures look like its other errors. Bullfrog Insurance does
this, to send its failures as XML:

```csharp
builder.Services.AddFailureSimulation(builder.Configuration);
builder.Services.AddSingleton<IFailureResponses, BullfrogFailureResponses>();
```

The starting settings come from configuration. Invalid settings stop the service from starting:

```json
"FailureSimulation": {
  "DelayPercent": 20,
  "MinDelayMilliseconds": 500,
  "MaxDelayMilliseconds": 5000,
  "DisconnectPercent": 0,
  "ServerErrorPercent": 5,
  "RateLimitedPercent": 0,
  "RetryAfterSeconds": 10,
  "GarbagePercent": 0
}
```

Every setting defaults to never failing, so a service with no `FailureSimulation` section behaves perfectly.

## The Dashboard

Each service has its own dashboard at `/failures`, with a form for every setting. Changes apply from the next
request, and last until the service restarts. The same settings are available as JSON at `/failures/settings`
(`GET` to read them, `PUT` to change them), for scripts and tests.

{: .warning }

The dashboard has no authentication. These are simulated services for local demos: never expose one to the
internet.

## Forcing a Failure

To make one request fail in a particular way, whatever the settings, send an `X-Simulate-Failure` header with one
of `none`, `delay`, `disconnect`, `server-error`, `rate-limited` or `garbage`. That makes demos repeatable, and
lets Cardinal's own tests check how it handles each failure.

```powershell
curl -i -H "X-Simulate-Failure: rate-limited" http://localhost:5000/vehicles/AB12CDE
```

An unknown value gets a 400, listing the values it accepts.

{: .talk }

Forcing failures with a header is convenient, but a real service would never let a client do this. What would we
lose if Cardinal's tests relied only on the header, and never on the dice?

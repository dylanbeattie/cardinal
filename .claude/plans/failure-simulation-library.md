# Failure Simulation Library

## Context

Every simulated external service in the appendix (vehicle information, valuation, Aardvark, Bullfrog and Capybara
Insurance, payments) must be able to misbehave on purpose: slow responses, server errors, rate limiting, garbage
replies. How likely each failure is comes from configuration, and can be changed live from a dashboard page during
a demo. This library does that once, for every service. Decisions: each service hosts its own dashboard (no
central control panel); .NET 11.

## Where It Lives

```
appendix/failure-simulation/
  index.md                                  the appendix page: what it does and how to use it
  code/
    .editorconfig, global.json, FailureSimulation.slnx
    src/FailureSimulation/                  class library (Microsoft.AspNetCore.App framework reference)
    tests/FailureSimulation.Tests/          xUnit, TestServer
```

Services reference the library by relative project path (`../../failure-simulation/code/src/...`).

## Design

- **Failure modes**, each with its own probability (0–100%), checked in this order; at most one per request:
  - `Disconnect`: abort the connection with no response.
  - `ServerError`: 500 with a problem details body.
  - `RateLimited`: 429 with a `Retry-After` header.
  - `Garbage`: run the endpoint, then truncate its response body at a random point (keeps the real content type,
    so the client sees broken JSON or XML).
  - `Delay`: wait a random time between `MinDelay` and `MaxDelay`, then respond normally. Independent of the
    others, so a request can be slow *and* fail.
- **Settings** bind from the `FailureSimulation` configuration section. A singleton `FailureSettingsStore` holds the
  live settings: starts from configuration, changed by the dashboard, reset on restart.
- **Opt-in per endpoint**: `.WithFailureSimulation()` on minimal API endpoints (and `[SimulateFailures]` for MVC),
  so health checks, OpenAPI and the dashboard never fail.
- **Forcing a failure**: an `X-Simulate-Failure: server-error|rate-limited|garbage|disconnect|delay|none` request
  header overrides the dice, for repeatable demos and for Cardinal's own tests.
- **Dashboard**: `app.MapFailureSimulationDashboard()` maps `GET /failures` (an HTML page with a form for every
  setting), `POST /failures` (form post), and `GET/PUT /failures/settings` (JSON). No auth: these are local demo
  services; the page says so.
- **Testability**: randomness behind an injectable `IFailureDice` (default uses `Random.Shared`); delays use
  `TimeProvider`. Every injected failure is logged.
- **Wiring** in a service: `builder.Services.AddFailureSimulation(builder.Configuration)`, then
  `app.UseFailureSimulation()` and `app.MapFailureSimulationDashboard()`.

## Code Style

New `.editorconfig` following the existing service code: tabs, opening braces on the same line, file-scoped
namespaces, `var` where the type is obvious. One-statement `if` bodies on one line with no braces.

## Verification

- `dotnet build` and `dotnet test` in `appendix/failure-simulation/code`. Tests cover: each mode with the forced
  header; probabilities of 0 and 100; endpoints without the opt-in never fail; garbage truncates the real body;
  delay uses the time provider; settings validation (probabilities 0–100, min delay <= max delay); the dashboard
  JSON API round-trips; the form post updates the live settings.
- `bundle exec jekyll build` with the updated appendix page.
- Not done here: wiring it into VehicleInfoService (that service is rebuilt next).

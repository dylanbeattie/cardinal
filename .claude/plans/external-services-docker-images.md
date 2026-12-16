# Smallest Possible Docker Images for the External Services

## Context

The six external services (`external-services/code/src/`) need to run in the cloud (Azure, from Dylan's credits).
Step one is packaging each as the smallest possible Docker image. Hosting comes later (likely one App Service B1
Linux plan running the six containers, Always On, one instance each, because all their state is in memory).

Smallest possible means **Native AOT** on the **chiseled `runtime-deps`** base image: no .NET runtime in the image,
no shell, no package manager, non-root by default. Expect roughly 25–35 MB per image uncompressed, against ~120 MB
for framework-dependent on `aspnet:11.0-resolute-chiseled`. `InvariantGlobalization` is already on in every service, so
the plain chiseled image (not `-extra`) is enough.

What already fits AOT: the Failure Simulator (own `FailureJsonContext`, tested without host JSON metadata),
`VehicleWeightsJsonContext`, Bullfrog's `XElement` handling, minimal APIs, `AddOpenApi`. What doesn't yet: each
service's request/response types go through reflection-based JSON. AOT can't build without a source-generated
context for them.

Constraint: AOT can't cross-compile from Windows to Linux, so images are built inside Docker with the AOT SDK image.

## Changes

### 1. Make each service AOT-clean

For each of the six service projects (`Cardinal.VehicleInformationService`, `Cardinal.VehicleValuationService`,
`Cardinal.Insurers.Aardvark`/`Bullfrog`/`Capybara`, `Cardinal.PaymentService`):

- `.csproj`: `<PublishAot>true</PublishAot>`, `<OptimizationPreference>Size</OptimizationPreference>`,
  `<UseSystemResourceKeys>true</UseSystemResourceKeys>`. `PublishAot` also turns on the trim/AOT analysers at build
  time, so warnings show in `dotnet build`.
- `Cardinal.FailureSimulator.csproj`: `<IsAotCompatible>true</IsAotCompatible>` so the library is analysed too.
- Add a `<Service>JsonContext` (e.g. `AardvarkJsonContext.cs`) with `[JsonSerializable]` for every type the
  endpoints read or write, following `FailureJsonContext` and `VehicleWeightsJsonContext`. Register it in the
  service's existing `Add<Service>` method:
  `services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, AardvarkJsonContext.Default));`
  Keep existing options (Capybara's snake_case, Aardvark's `WhenWritingNull`) and check the tests prove they still
  apply.
- `Payment`'s `CallbackSender` uses `PostAsJsonAsync(url, paymentEvent)`: switch to the overload taking
  `PaymentJsonContext.Default.PaymentEvent`.
- `Program.cs`: switch `WebApplication.CreateBuilder` to `CreateSlimBuilder` (HTTPS is terminated by the host, and
  the tests already use the slim builder). Check no route uses a regex constraint, which slim leaves out.
- Fix every IL2xxx/IL3xxx warning that `dotnet publish -r linux-x64` reports; target is zero.

### 2. Tests catch missing JSON types

- `tests/Cardinal.ExternalServices.Tests.csproj`: `<JsonSerializerIsReflectionEnabledByDefault>false</JsonSerializerIsReflectionEnabledByDefault>`,
  so a type missing from a context fails a test instead of failing in the container. The tests themselves only use
  `JsonDocument` and strings, which don't need reflection. If something in the test project does, add a small
  test-side context instead.

### 3. One Dockerfile for all six

New files in `external-services/code/` (already excluded from the Jekyll build):

- `Dockerfile`, multi-stage, parameterised with `ARG PROJECT` (e.g. `Cardinal.Insurers.Aardvark`):
  - build stage `mcr.microsoft.com/dotnet/sdk:11.0-resolute-aot`: copy `global.json`, `.editorconfig`, the slnx and
    the needed `.csproj` files first and `dotnet restore -r linux-x64` (layer caching), then copy `src/`,
    `dotnet publish src/$PROJECT -c Release -r linux-x64 -o /app`.
  - final stage `mcr.microsoft.com/dotnet/runtime-deps:11.0-resolute-chiseled`: copy `/app`, `USER $APP_UID`,
    `ENTRYPOINT ["./service"]`. The build stage renames the native binary (`mv /app/$PROJECT /app/service`) so one
    Dockerfile has one entry point. Don't change `AssemblyName` instead: the failure dashboard shows
    `environment.ApplicationName`, which comes from it. Port 8080 (`ASPNETCORE_HTTP_PORTS`, set by the base image).
  - Strip `.dbg` symbol files from the final stage (`StripSymbols` is default; exclude `*.dbg` in the copy).
- `.dockerignore`: `**/bin`, `**/obj`, `.vs`, `tools/` (has a Python `.venv`), `tests/`.
- `compose.yaml`: six services built from the one Dockerfile with different `PROJECT` args, image names
  `cardinal-vehicle-information`, `cardinal-vehicle-valuation`, `cardinal-aardvark`, `cardinal-bullfrog`,
  `cardinal-capybara`, `cardinal-payments`, mapped to the same host ports as today (5236–5241 → 8080), so Cardinal
  episodes work unchanged against `docker compose up`.

### 4. Docs

- `external-services/index.md`: a `## Running Them in Docker` section: `docker compose up --build`, same addresses
  as the table, one line on why the images are AOT + chiseled (small, fast start, no shell to attack) and the
  trade-off (slower builds, source-generated JSON contexts to maintain).

## Verification

- `dotnet build` (zero AOT/trim warnings) and `dotnet test` in `external-services/code`.
- `docker compose build`, then `docker images` to record each image size (report them to Dylan).
- `docker compose up`, then for each service: home page loads, `/failures` loads and saves a change, `/openapi/v1.json`
  is served, and one real API call per service works (Aardvark quote with basic auth, Bullfrog XML quote, Capybara
  token + quotation, payment session create/pay, vehicle lookup, valuation). Exercises the JSON contexts under AOT,
  which the in-memory tests don't.
- `bundle exec jekyll build` after the docs change.
- Nothing is pushed to a registry or deployed.

## What Changed While Implementing

- .NET 11 images are on Ubuntu 26.04: `sdk:11.0-resolute-aot` and `runtime-deps:11.0-resolute-chiseled`.
- Tests: rather than turning reflection JSON off for the whole test project (two tests serialise with reflection on
  purpose), `ServiceHost` removes `DefaultJsonTypeInfoResolver` from each hosted service's JSON options, as
  `TestService` already does for the Failure Simulator.
- The Failure Simulator needed the request delegate and configuration binding generators turned on. The binding
  generator doesn't set `init` properties, so `FailureSettings` properties are now `set`.
- Capybara's `Results.Json(..., statusCode:)` calls take `CapybaraJsonContext` type info, and the context carries
  the same snake_case options as the host.
- Publish also drops `*.pdb`. Result: 30–35 MB unpacked, 13–16 MB compressed, ~16–23 MB memory each.

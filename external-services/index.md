---
title: External Services
nav_order: 99
has_children: true
body_class: draft
---

# External Services

Cardinal depends on several external services. We don't control real versions of any of them, so each one here is a small .NET application that simulates one. Every episode uses the same services; they aren't part of any episode's code: they all live here, in one solution, `code/Cardinal.ExternalServices.slnx`.

## In This Section

- The Cardinal Failure Simulator: making every service misbehave on purpose
- Vehicle information and vehicle valuation
- Three underwriters, Aardvark, Bullfrog and Capybara, each with its own message format and authentication
- A simulated payment provider
- The Traffic Simulator: lots of customers at once, to see what Cardinal does when it's busy

| Service | Project | Address |
|---|---|---|
| Vehicle Information | `Cardinal.VehicleInformationService` | `http://localhost:5236` |
| Vehicle Valuation | `Cardinal.VehicleValuationService` | `http://localhost:5237` |
| Aardvark Insurance | `Cardinal.Simulators.Aardvark` | `http://localhost:5238` |
| Bullfrog Insurance | `Cardinal.Simulators.Bullfrog` | `http://localhost:5239` |
| Capybara Insurance | `Cardinal.Simulators.Capybara` | `http://localhost:5240` |
| Payments | `Cardinal.PaymentService` | `http://localhost:5241` |

Each service's home page documents its API, and has a failure dashboard at `/failures`. The three insurers
have nothing in common but the Failure Simulator: each has its own code, its own way of pricing a policy, and its
own idea of what a quote is, as three companies would.

## Running Them in Docker

`code/compose.yaml` builds every service into its own Docker image and runs them all, on the same addresses as the
table above:

```powershell
cd external-services/code
docker compose up --build
```

It also runs [Mailpit](https://mailpit.axllent.org/), which catches the emails Cardinal sends. Cardinal sends them to port
1025, and we can read them at `http://localhost:8025`. Mailpit is a real mail testing tool, not one of our simulated
services, so it has no failure dashboard.

To build one image on its own, pass the project's name to the one `Dockerfile`:

```powershell
docker build --build-arg PROJECT=Cardinal.Simulators.Aardvark -t cardinal-aardvark .
```

Each image holds one native executable, compiled ahead of time with Native AOT, on Microsoft's chiseled
`runtime-deps` image: no .NET runtime, no shell, no package manager, and a non-root user. Each one is about 30 MB,
a 13–16 MB download, starts in a fraction of a second and uses around 20 MB of memory: cheap to host, and quick to
pull onto a laptop at the start of a workshop.

{: .talk }

Native AOT has a cost. Builds are slower, the build has to run on Linux (so it runs inside Docker), and nothing can
rely on reflection at runtime. Every message a service reads or writes as JSON has to be listed in a
source-generated `JsonSerializerContext`, such as `AardvarkJsonContext`; the tests run without reflection-based
JSON, so a missing type fails a test, not a container. Is that worth it for a service you'll deploy once? For
something that scales out, or starts on demand, it often is.

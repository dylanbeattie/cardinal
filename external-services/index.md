---
title: External Services
nav_order: 99
has_children: true
---

# External Services

Cardinal depends on several external services. We don't control real versions of any of them, so each one here is a small .NET application that simulates one. Every episode uses the same services; they aren't part of any episode's code: they all live here, in one solution, `code/Cardinal.ExternalServices.slnx`.

## In This Section

- The Cardinal Failure Simulator: making every service misbehave on purpose
- Vehicle information and vehicle valuation
- Three underwriters, Aardvark, Bullfrog and Capybara, each with its own message format and authentication
- A simulated payment provider

| Service | Project | Address |
|---|---|---|
| Vehicle Information | `Cardinal.VehicleInformationService` | `http://localhost:5236` |
| Vehicle Valuation | `Cardinal.VehicleValuationService` | `http://localhost:5237` |
| Aardvark Insurance | `Cardinal.Insurers.Aardvark` | `http://localhost:5238` |
| Bullfrog Insurance | `Cardinal.Insurers.Bullfrog` | `http://localhost:5239` |
| Capybara Insurance | `Cardinal.Insurers.Capybara` | `http://localhost:5240` |
| Payments | `Cardinal.PaymentService` | `http://localhost:5241` |

Each service's home page documents its API, and has a failure dashboard at `/failures`. The three insurers
have nothing in common but the Failure Simulator: each has its own code, its own way of pricing a policy, and its
own idea of what a quote is, as three companies would.

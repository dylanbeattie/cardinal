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

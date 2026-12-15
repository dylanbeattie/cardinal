---
title: "Appendix: External Services"
nav_order: 99
has_children: true
---

# Appendix: External Services

Cardinal depends on several external services: vehicle information, vehicle valuation, three insurance
underwriters and a payment provider. We don't control real versions of any of these, so each one here is a small
.NET application that simulates one. Every episode uses the same services; they aren't part of any episode's code.

Each service can be made to misbehave on purpose: slow responses, server errors, rate limiting and garbage
replies, so we can see how Cardinal copes.

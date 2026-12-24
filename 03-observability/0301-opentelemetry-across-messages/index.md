---
title: "0301: OpenTelemetry Across Messages"
summary: "We trace a quote request from the browser, through RabbitMQ, to every underwriter and back."
nav_order: 301
parent: "Chapter 3: Observability"
has_children: true
---

# 0301: OpenTelemetry Across Messages

We trace a quote request from the browser, through RabbitMQ, to every underwriter and back.

## What We'll Cover

- OpenTelemetry: traces, spans, metrics and logs
- The Aspire dashboard for local development
- Propagating trace context through message headers, by hand
- Infrastructure metrics: queue depth, retries, failures
- Business metrics: quotes per minute, response times per underwriter, conversion
- Revenue: running totals of payments and refunds
- Production telemetry with the Grafana stack

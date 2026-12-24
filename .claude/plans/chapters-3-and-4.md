# Chapters 3 and 4: Code and Walkthroughs

Three episodes: 0301, 0401 and 0402. Each has a full copy of the code, built on the previous one. Scripts are Dylan's, so
they don't change. NServiceBus code follows the `nservicebus` skill.

## Decisions (Dylan's)

- PostgreSQL replaces SQLite in 0401 (later moved to 0204: see `postgresql-in-0204.md`). A one-second delay when a controller sends a message is fine.
- 0401 starts from 0301's code, so the hand-written trace headers get deleted too.
- With NServiceBus, handlers don't catch the final failure. The web app stops waiting at a **deadline**: lookups and
  valuations fall back to the "enter it yourself" pages, and a policy that isn't activated in time is refunded.
- ServicePulse, not ServiceInsight.

## 0301: OpenTelemetry Across Messages

1. OpenTelemetry in every service, sent to the Aspire dashboard: traces, metrics and logs.
2. The trace stops at the first queue. Carry `traceparent` in the message, in the outbox and in RabbitMQ's headers, with a
   span for sending and one for handling.
3. Infrastructure metrics: queue depth (including dead letters), handling time, failures, retries.
4. Business metrics: rounds, response time by insurer, policies sold, payments and refunds.
5. Personal data in logs, and too many different values in tags.
6. Grafana (`grafana/otel-lgtm`), with a dashboard. Only the AppHost changes.

## 0401: Messaging With NServiceBus

1. PostgreSQL. It handles messages at the same time, which SQLite never did, so the aggregator has to lock its round.
2. Messages, shared endpoint configuration, then every service and handler.
3. The web app: outbox, transactional session, controllers.
4. No `Retry`, no circuit breaker, no `catch`. Deadlines are delayed messages.
5. The error queue. What got deleted, and what we lost.

`PurchaseSaga`, `QuoteAggregator` and their workers stay hand-written until 0402.

## 0402: NServiceBus Sagas and Operations

1. The quotes saga, and the purchase saga. Timeouts replace both workers and 0401's delayed messages.
2. The `Purchases` table is only for the pages.
3. ServiceControl and ServicePulse in the AppHost.
4. OpenTelemetry, licensing, and the comparison.

## What Changed Along the Way

- 0401 already replaces `QuoteDeadlineWorker` with a delayed message. Only the payment checks wait until 0402.
- 0402's `Purchases` table is only for the pages. `UpdatePurchaseHandler` writes it, and `LatePolicyHandler` spots a
  policy that arrives after the refund.
- ServicePulse is off by default, like Grafana, because it's five more containers.

## Checks

Tests pass in all three. Run each one with Aspire and the external services: a normal purchase, an insurer that's down, a
failed activation, a customer who closes the tab. The site builds. Every example's marks match the real differences.

---
title: "0202: Services and Message Queues"
summary: "We split Cardinal into services, run them with Aspire, and connect them with RabbitMQ using the raw .NET client."
nav_order: 202
parent: "Chapter 2: Roll Your Own"
has_children: true
---

# 0202: Services and Message Queues

We split Cardinal into services, run them with Aspire, and connect them with RabbitMQ using the raw .NET client.

## What We'll Cover

- Why move work out of the web app into separate services
- Aspire: running the web app, services, RabbitMQ and the simulated services together
- RabbitMQ basics: connections, channels, exchanges, queues and bindings
- Commands and events: telling something to happen vs saying something happened
- Competing consumers: scaling out by running more than one copy
- Message contracts, serialisation and versioning

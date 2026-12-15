---
title: "0401: Messaging with NServiceBus"
summary: "We rebuild Chapter 2's messaging with NServiceBus, and see how much hand-rolled code goes away."
nav_order: 401
parent: "Chapter 4: NServiceBus"
has_children: true
---

# 0401: Messaging with NServiceBus

We rebuild Chapter 2's messaging with NServiceBus, and see how much hand-rolled code goes away.

## What We'll Cover

- Disclosure: Particular sponsors this series, not its conclusions
- Endpoints, messages and handlers
- Commands, events, and publish/subscribe over RabbitMQ
- Recoverability: immediate and delayed retries, and the error queue
- The built-in outbox, and idempotency
- Side by side: the hand-rolled code vs the NServiceBus code

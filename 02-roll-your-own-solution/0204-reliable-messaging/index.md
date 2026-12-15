---
title: "0204: Reliable Messaging"
summary: "We stop losing and duplicating messages, and stop hammering services that are already down."
nav_order: 204
parent: "Chapter 2: Roll Your Own"
has_children: true
---

# 0204: Reliable Messaging

We stop losing and duplicating messages, and stop hammering services that are already down.

## What We'll Cover

- At-least-once delivery, and why it means duplicates
- The idempotent consumer: fixing duplicate quotes
- The transactional outbox: saving state and sending messages without losing either
- Poison messages and dead-letter queues
- The circuit breaker: backing off from an underwriter that's down
- Counting the cost: how much of our code is now plumbing, not insurance

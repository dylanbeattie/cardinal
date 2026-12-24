---
title: "0601: Brighter's Command Processor"
summary: "We rebuild Chapter 2's messaging with Brighter, which starts from commands and handlers rather than a service bus."
nav_order: 601
parent: "Chapter 6: Brighter"
has_children: true
body_class: draft
---

# 0601: Brighter's Command Processor

We rebuild Chapter 2's messaging with Brighter, which starts from commands and handlers rather than a service bus.

## What We'll Cover

- A command processor vs a service bus: a different starting point
- Commands, events and handlers, in process
- Pipelines: retries, timeouts and circuit breakers with Polly
- Sending and receiving over RabbitMQ
- The outbox and the inbox
- Darker, for the query side
- Side by side: the hand-rolled code vs the Brighter code

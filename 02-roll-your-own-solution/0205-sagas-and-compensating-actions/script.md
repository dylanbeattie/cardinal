---
title: Video Script
parent: "0205: Sagas and Compensating Actions"
grand_parent: "Chapter 2: Roll Your Own"
nav_order: 1
body_class: draft
---

# Video Script

Outline, to be written:

- Recap: 0204: Reliable Messaging
- The payment flow: create a session, redirect the customer, confirm the payment, activate the policy
- Why this can't be one transaction
- The saga, or process manager: state, messages and correlation
- Timeouts: the customer who never comes back from the payment page
- Compensating actions: refunding the customer when the underwriter won't activate the policy
- Persisting saga state, and handling concurrent messages for the same saga
- Coming up: 0301: OpenTelemetry Across Messages

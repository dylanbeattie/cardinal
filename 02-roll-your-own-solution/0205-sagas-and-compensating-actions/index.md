---
title: "0205: Sagas and Compensating Actions"
summary: "We build the payment workflow as a long-running process, including what to do when it goes wrong halfway through."
nav_order: 205
parent: "Chapter 2: Roll Your Own"
has_children: true
---

# 0205: Sagas and Compensating Actions

We build the payment workflow as a long-running process, including what to do when it goes wrong halfway through.

## What We'll Cover

- The payment flow: create a session, redirect the customer, confirm the payment, activate the policy
- Why this can't be one transaction
- The saga, or process manager: state, messages and correlation
- Timeouts: the customer who never comes back from the payment page
- Compensating actions: refunding the customer when the underwriter won't activate the policy
- Persisting saga state, and handling concurrent messages for the same saga

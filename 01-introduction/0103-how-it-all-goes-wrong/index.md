---
title: "0103: How It All Goes Wrong"
summary: "We turn up the failures on the simulated services, and watch the naïve implementation fall apart."
nav_order: 103
parent: "Chapter 1: Introduction"
has_children: true
body_class: draft
---

# 0103: How It All Goes Wrong

We turn up the failures on the simulated services, and watch the naïve implementation fall apart.

## What We'll Cover

- A tour of the simulated external services, and the failure dashboard
- A slow vehicle lookup: pages time out, and the customer starts again
- An underwriter returns an error: the customer loses every quote, including the good ones
- The customer clicks twice: duplicate quote requests and duplicate quotes
- Payment succeeds, policy activation fails: the customer is charged for nothing
- Naming the problems we'll fix in the rest of the series

### Walkthrough

Again, there are no code changes in this episode; it's all demonstrating patterns and features that are already implemented.

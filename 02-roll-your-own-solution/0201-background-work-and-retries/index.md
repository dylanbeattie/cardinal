---
title: "0201: Background Work and Retries"
summary: "We take the slow vehicle lookup out of the request, retry it with backoff, and keep the UI responsive while we wait."
nav_order: 201
parent: "Chapter 2: Roll Your Own"
has_children: true
---

# 0201: Background Work and Retries

We take the slow vehicle lookup out of the request, retry it with backoff, and keep the UI responsive while we wait.

## What We'll Cover

- Why the request thread is the wrong place to wait for a slow service
- Moving the vehicle lookup into a `BackgroundService`, fed by a `Channel`
- Retries with exponential backoff: timeouts at 5, 10 and 20 seconds
- A responsive front end: show progress while the lookup is still running
- What we've lost: work in memory disappears when the process restarts
- Exercise: apply the same patterns to the Vehicle Valuation Service

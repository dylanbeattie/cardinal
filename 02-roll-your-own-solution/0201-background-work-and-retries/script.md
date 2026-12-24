---
title: Video Script
parent: "0201: Background Work and Retries"
grand_parent: "Chapter 2: Roll Your Own"
nav_order: 1
body_class: draft
---

# Video Script

Outline, to be written:

- Recap: 0103: How It All Goes Wrong
- Why the request thread is the wrong place to wait for a slow service
- Moving the vehicle lookup into a `BackgroundService`, fed by a `Channel`
- Retries with exponential backoff: timeouts at 5, 10 and 20 seconds
- A responsive front end: show progress while the lookup is still running
- What we've lost: work in memory disappears when the process restarts
- Exercise: apply the same patterns to the Vehicle Valuation Service
- Coming up: 0202: Services and Message Queues

---
title: "0203: Publish/Subscribe and Scatter-Gather"
summary: "One quote request goes out to every underwriter; their replies are translated, gathered and pushed to the browser as they arrive."
nav_order: 203
parent: "Chapter 2: Roll Your Own"
has_children: true
---

# 0203: Publish/Subscribe and Scatter-Gather

One quote request goes out to every underwriter; their replies are translated, gathered and pushed to the browser as they arrive.

## What We'll Cover

- Publishing a quote request once, in Cardinal's own format
- One subscriber per underwriter: Aardvark, Bullfrog and Capybara
- Message translators: each underwriter's format, auth and status codes in, a normalised quote out
- The aggregator: gathering replies, and deciding when we've waited long enough
- Live updates with SignalR: each quote appears on screen as its subscriber receives it
- Emailing the quotes, with a link so the customer can retrieve them later
- Retrieve my Quotes: finding a customer's quotes by link or by email address

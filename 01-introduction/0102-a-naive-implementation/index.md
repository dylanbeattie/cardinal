---
title: "0102: A Naïve Implementation"
summary: "A synchronous monolith that works beautifully, right up until it doesn't."
nav_order: 102
parent: "Chapter 1: Introduction"
has_children: true
---

# 0102: A Naïve Implementation

A synchronous monolith that works beautifully, right up until it doesn't.

## What We'll Cover

- A tour of the Cardinal web app: ASP.NET MVC, semantic HTML, responsive CSS
- The user journey: vehicle lookup, valuation, driver details, cover, quotes, payment
- Every external call happens synchronously, inside a controller action
- The happy path: with every service online, it all works
- Where the state lives, and what happens to a request while it waits


---
title: Home
layout: home
nav_order: 0
body_class: draft
---

# Cardinal: A Distributed Systems Tutorial Series

This is the online handbook that accompanies [Dylan Beattie](https://dylanbeattie.net/)'s video tutorial series about building distributed systems in .NET. The series is based around "Cardinal", a fictional application for comparing motor insurance quotes.

<img src="images/image-20261224103552894.png" style="display: block; margin-inline: auto !important; margin-block: 2em; max-width: 480px;">

The series starts with a simple implementation that goes wrong in all kinds of entertaining ways, giving us a chance to see first-hand how code that "works on my machine" can fail when you introduce external dependencies. In part 2, we'll add our own implementations of various architectural patterns, so you get to see how these patterns actually work under the hood - but also to see how much code we need to add to our application if we're implementing these patterns ourselves. Then we're going to implement the same patterns using three of the most popular frameworks in the .NET ecosystem - NServiceBus, MassTransit, and Brighter Command. We'll compare and contrast the technical details of each framework, but we'll also talk about support, licensing, maintenance, and all the other considerations that might inform your decision about whether one of these frameworks is the best solution for your particular scenario.

Every episode will have a before-and-after snapshot of the application code, a step-by-step walkthrough explaining the code changes and what they accomplish, and a transcript of the accompanying video.

## Contents

{% assign listed = site.pages | where_exp: "page", "page.summary" | sort: "nav_order" %}
{% for page in listed %}

- [{{ page.title }}]({{ page.url | relative_url }}): {{ page.summary }}
{% endfor %}

---
title: Home
layout: home
nav_order: 0
---

# Cardinal

Cardinal is a price comparison website for motor insurance. Over this series we build it three ways: a naïve
implementation that goes wrong in every way it can, a hand-rolled set of distributed systems patterns that make
it resilient, and then the same patterns using NServiceBus, MassTransit and Brighter.

Each episode has a page here with the code changes, the video script, and the complete code as it is at the end
of the episode. The external services Cardinal depends on are described in the [External Services](external-services/) section.

## Contents

{% assign listed = site.pages | where_exp: "page", "page.summary" | sort: "nav_order" %}
{% for page in listed %}
- [{{ page.title }}]({{ page.url | relative_url }}): {{ page.summary }}
{% endfor %}

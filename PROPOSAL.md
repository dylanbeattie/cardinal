# Proposal: Dylan Beattie / Distributed Systems Video Series

## Overview

Particular Software would like to fund the production of a video series demonstrating some common scenarios in distributed systems design, and contrasting implementations of those scenarios showcasing a “roll your own” approach, and a number of popular frameworks including their own NServiceBus.

The series will be aimed at developers and systems architects working with Microsoft .NET, who want to gain a better understanding of some common distributed systems scenarios, the challenges of developing bespoke solutions to those scenarios, and the relative strengths of a number of .NET messaging frameworks designed to support these kinds of solutions. Although Particular will be funding the development of the series, the intention is for an independent third party (me) to work through the various scenarios, discuss the merits of the different approaches, and allow the viewers to reach their own conclusions about what patterns and platforms are suitable for their own requirements.

## Proposal

I’m proposing to create a video series that does exactly this. I’ll aim for 15 episodes, around 15-20 minutes per episode, with new episodes published on YouTube each week starting in January 2027.

Specific episodes and structure will be determined during the first phase of the project, and will probably change during production in response to viewer feedback and community engagement, but I’m thinking in terms of a number of distinct “chapters”:

1. Introduction: explain the scenario, and demonstrate a naïve implementation (fully synchronous monolith, web pages timing out waiting for remote API calls, no decoupling, data going missing or getting duplicated. Basically, demonstrate everything going wrong)
2. Moving to microservices: move logic into standalone services, introduce Aspire, demonstrate communication and orchestration patterns. This will be the “hand-rolled” implementation, probably using the .NET RabbitMQ client and building our own logic for routing, subscriptions, and so on.
3. Observability: instrumenting a distributed application with OpenTelemetry; how to capture business vs infrastructure metrics.
4. NServiceBus: Replace the hand-rolled implementation with NServiceBus, showing how the framework abstracts away infrastructure concerns so that the code reflects business logic rather than implementation details.
5. MassTransit: implement the same patterns and abstractions using MassTransit
6. Brighter: an implementation using Brighter (or another solution that is published under an unrestricted licence with no commercial licensing option)

This isn’t just a technical comparison; I’ll also talk about the different licensing and support models, user adoption, business continuity, support, and implications for non-functional considerations like maintenance and recruitment.

## Scenario: Motor Insurance Quote Comparison

I’m proposing to use customers shopping for vehicle insurance as the example scenario, adapted from the “Loan Broker” example presented in Gregor Hohpe’s “Enterprise Integration Patterns” book. It’s a real-world scenario with the right amount of complexity for this kind of video series.

·     A customer-facing website where a customer can shop for motor insurance quotes

·     An enrichment service which retrieves vehicle details based on the vehicle’s registration plate; this will use the same data formats and endpoint structures as the UK Government’s DVLA/DVSA API endpoints.

·     A quote comparison service which retrieves motor insurance quotes from multiple underwriters via APIs (simulated via containerised services and/or cloud services), demonstrating integration with unreliable third parties, and patterns for transforming requests and responses to comply with third-party data formats.

·     A payment workflow allowing demonstration of sagas and compensating actions (e.g. a customer pays for a policy but then the underwriter API returns an error code when we try to activate the policy.)

·     A live web UI using SignalR and WebSockets to demonstrate integrating asynchronous backend services with real-time customer-facing notifications and updates.

·     Backend monitoring and telemetry using OpenTelemetry, with Aspire as the local development dashboard and an established provider such as the Grafana stack for production telemetry.

## Delivery and Logistics

For this kind of project, it makes sense to write all the code before recording any video, so the overall timeline breaks down something like this:

Nov 2026:         Create implementations

Dec 2026:          Technical code review. 
 Video planning: scripts, structure; diagrams, animations and supporting material; begin recording episodes.

Jan 2027:          Begin publishing weekly episodes on YouTube, with supporting code and material available online

Feb – Apr 2027:   New episodes released on YouTube each week.

Note: I will be running an in-person workshop at NDC London at the end of January 2027, which will use the same scenario and incorporate a lot of the same material as this series; subsequent episodes may be revised following feedback from this workshop.

### Technical Review

I’m keen to ensure that every participating vendor solution is portrayed in the best possible light, and that platform implementations demonstrate “best practice” and idiomatic applications of those platforms.

Platform maintainers will be invited to review the implementations based on their respective platforms, and to offer technical feedback and constructive criticism at the earliest opportunity. This may not always be possible within the constraints of a weekly video publishing schedule; in exceptional cases I will include a clarification or correction in a later episode to address any issues which only became apparent following publication.

## Distribution

·     I will create a dedicated website to share the videos, source code and supporting materials

·     Source will be made available via a public GitHub repository

·     Videos will be published on my YouTube channel ([youtube.com/@DylanBeattie](mailto:youtube.com/@DylanBeattie)). Videos will be public and will be monetised using standard YouTube monetisation options. Ursatile Ltd will retain all revenue from YouTube distribution.

·     Other supporting materials will be available for download from the series website.

### Acknowledgement and Disclosure

YouTube’s terms and conditions require that any “branded content, sponsorships, endorsements or other commercial relationships” be marked as “paid promotion”.

Alongside the mandatory disclosure, each video will acknowledge Particular Software’s support, but will also make it clear that that support is sponsorship, not editorial control, and that the series is not an advertisement for NServiceBus.

Additionally, the discussion of NServiceBus within the series itself will be accompanied by appropriate disclosure; something along the lines of:

"Now, as you'll know if you've been following along with the series, Particular Software, the folks who create NServiceBus, have very generously covered the cost of putting this all together - but let's be clear; that means they’ve sponsored it, not that they have editorial control. I'm going to walk you through implementing some of these patterns using various frameworks and libraries, including NServiceBus. I'll point out features and capabilities of each of those frameworks that make them particularly suited to specific scenarios, but the idea is to give you a chance to compare those implementations yourself. If at the end of the process you decide NServiceBus is the best solution for you, then that'll be because you liked what you saw, not because I told you to - and if at the end you decide the best approach for your particular situation is to use MassTransit, or Brighter, or to roll your own solution, then that's fine too."

Platform vendors, including Particular, will be given the opportunity to review source code for technical correctness, and to correct factual statements about their own solutions and their representation in the series, but I am free to express my own opinions and draw my own conclusions.

## Considerations

### Indexing and Cross-Referencing

I will provide a way to jump to the sections of the series that deal with specific patterns, keywords, protocols, etc: if somebody wants to learn about how to implement the saga pattern, they shouldn’t have to watch five hours of video to find the relevant section.

### The “Executive Summary”

Alongside the deep-dive coding examples will be an executive summary of the entire series – something that developers and engineers can bring to their managers which summarises the comparative advantages of each approach.

### Other Libraries and Frameworks

This engagement is deliberately restricted to four implementations – “roll your own”, one non-commercial solution (provisionally Brighter), and NServiceBus and MassTransit as contrasting frameworks available under commercial licences.

There may be scope in future to expand the series to cover additional frameworks such as ServiceStack or Marten/Wolverine, but this is unlikely unless somebody else offers to sponsor the production of those episodes, or if YouTube generates enough revenue to justify it.

I understand from Udi Dahan that the maintainers of Marten/Wolverine may take an interest in this project, so I will make reasonable efforts to engage with them and the maintainers of any other relevant frameworks, and offer them the opportunity to collaborate, subject to establishing a mutually beneficial basis for such collaboration.

### Cloud Platforms and Vendor Dependencies

I’ll pay particular attention to how each proposed implementation works with various cloud hosting providers and platform dependencies. I’ll talk about how each implementation would work with Amazon Web Services and Microsoft Azure, being the dominant cloud platforms in the .NET ecosystem, and discuss infrastructure dependencies like database providers; if an implementation requires a commercial database engine like Microsoft SQL Server, I’ll contrast this with those that can run on open source solutions like PostgreSQL or MySQL.

I’ll also cover the local development scenarios for each approach, and whether the various infrastructure services are available as Docker images or Aspire integrations to facilitate local/offline development.

## Use of Language Models and AI Coding Tools

I use AI tools (primarily Claude Code) to write and review code, but any AI-generated code will be fully reviewed by a human (me!) before it’s published or incorporated into the series anywhere.

I use AI tools as a research aid and to identify useful resources and references, but all video scripts, diagrams, animations and visualisations will be produced by hand. I believe if you expect a human audience to engage with your content, that content should be created by humans.

## Copyright and Licensing

·     Ursatile Ltd. will own the copyright on program code, supporting materials and video recordings

·     All source code used in the series will be published under the MIT licence

·     Videos and supporting materials will be published under a Creative Commons BY-NC-SA licence (https://creativecommons.org/licenses/by-nc-sa/4.0/)

o  The material can be reused, modified and adapted for non-commercial purposes only

o  Credit must be given to the creator

o  Adaptations and derivative works must be shared under the same terms

I will grant Particular Software a perpetual, worldwide, irrevocable licence to incorporate material from this series into their own training and marketing material.

Any stock photography, illustrations, artwork, or other third-party resources will be acquired under an appropriate licence that permits distribution under the terms and licences outlined above.

**Please get in touch if you require any further details on any of the above.**

**Kind regards,
**                                

**Dylan Beattie
 Director, Ursatile Ltd**
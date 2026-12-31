This is the handbook, course notes, video scripts and code samples for a video series I am preparing in collaboration with Particular Software.

The aim is 20 video episodes, 15-20 minutes each, in seven chapters.

## The User Journey:

The user journey we'll demonstrate here is based on a customer shopping for motor insurance in the UK.

The system we are building is called Cardinal. When I refer to Cardinal, that is the codebase we will develop and modify over the course of the workshop.

It's an ASP.NET MVC web application (.NET 11)

1. Enter your car details (registration)
2. The system retrieves vehicle details from an external service (VehicleInformationService)
3. "We've got your details" - shows the car year, make, model, engine size, fuel type, body type, and transmission
   1. Capture the user email address
4. Car Value
   1. The system retrieves an estimated value from an external service (VehicleValuationService)
   2. The user confirms the estimated value of the car
5. Customer Details
   1. Title, first name, last name
   2. Date of birth
   3. Type of driving license (Full UK, Provisional UK, Full International, Full EU, Full European, Full UK (automatic only))
   4. How long have you held this license? (< 1 year, 1-2 years, 2-3 years, 3-4 years, 4, 5, 6, 7, 8, all the way to 25+ years)
6. What type of cover?
   1. Comprehensive, TPFT, TPO
   2. No-claims bonus
   3. Start date (from today to 60 days ahead; tomorrow by default)
7. Get My Quotes
   1. Details are shared with external insurers (underwriters)
   2. Each underwriter uses a different message format, different request/response syntax - this demonstrates creating adapters for different message formats per-provider, and normalising responses
   3. The user sees a list of quotes
   4. The user receives the list of quotes by email
8. Buy This Policy
   1. We use an external payment provider (simulate something akin to Stripe here) - the comparison website will confirm the policy price, redirect the customer to the payment flow on the payment provider's site, and if the payment is successful, will then inform the underwriter that the policy has been purchased.
      1. The simulated payment provider will NOT replicate a real payment journey. It will very explicitly be a simulation that says "YOU ARE PAYING X AMOUNT", with a button to "Confirm payment", which will initiate the redirect flow + callback.
      2. The simulated payment provider WILL replicate the payment flow between dependent systems (Cardinal > provider: create a payment session with a specific payment amount; returns a session ID and payment URL. Cardinal: "pay now" > sends user to the payment URL; redirects back to Cardinal on success. Cardinal: uses the session ID to confirm payment status.)
   2. Cardinal then uses the provider API to notify them that the policy has been purchased
   3. The user receives a confirmation of their policy by email

Separate Scenarios:

* Retrieve my Quotes
  * When the user's quote request is submitted, we email them a link
  * They can retrieve their quotes at any time by clicking that link
  * They can also retrieve quotes by entering their email address at the start of the process (Get a New Quote vs Retrieve my Quotes)

## Dependencies and External Services

We will create standalone .NET applications that simulate the various external services required for the workshop. These will be available locally as Docker images so they can be run using Aspire, and will be deployed to the cloud (deployment TBC)

1. VehicleInformationService: an HTTP API which takes a vehicle registration number and returns details of that vehicle, based on the data formats provided by the UK DVSA. 
2. VehicleValuationService: provides an estimated market value of a vehicle
3. Three different insurance underwriters
   1. Each one exposes an HTTP API that demonstrates a different message format (e.g. XML vs JSON), different conventions around e.g. how engine size is represented in a quote request, a different set of status codes in their response formats.
   2. The idea here is to demonstrate patterns for integrating with different third-party services which use incompatible technical formats to deliver the same business result (vehicle details in; insurance quote out)
   3. Each underwriter must include integration docs explaining how to send requests, how to get replies, and how to activate a policy
   4. Each underwriter should use a different style of API security (username/password vs Bearer token vs OAuth)
4. The simulated payment service
   1. Models the same workflow as Stripe, but does NOT SIMULATE THE USER EXPERIENCE - it is very obviously fake. (I do not want to risk anybody accidentally putting real payment card information into a fake payment form

All of these external services should be able to simulate various failure conditions

* Deliberately slowing down responses (delay a response by a random amount)
* Failures (500 internal server error, rate limit exceeded, etc.)
* Garbage responses
* The likelihood of various failure modes will be controlled by configuration and can be modified from a dashboard page, so we can go in and mess around with them during the demonstration sections

# The Structure

Course materials will be presented as a web-based handbook using Jekyll, with this folder structure:

```
- index.md (home page: lists every episode)
- 01-introduction/
  - index.md (contents page for chapter 1)
  - 0101-welcome-and-scenario/
    - index.md (the episode handbook, with code samples shown using the example plugin)
    - script.md (the autocue script for the accompanying video, published as a child page of the episode)
    - code/ (the complete code as it is at the end of this episode, when the episode has code)
  - 0102-a-naive-implementation/
    - index.md, script.md, 
    - code/
      - Cardinal.slnx
      - src/
        - Cardinal.WebApp/
          - Cardinal.WebApp.csproj
      - tests/
        - Cardinal.WebApp.Tests/
          - Cardinal.WebApp.Tests.csproj      
- 02-roll-your-own-solution/
  - index.md (contents page for chapter 2)
  - 0201-title-tbc/
    - index.md, script.md, code/
- external-services/
  - index.md (summary page)
  - failure-simulator.md (the Cardinal Failure Simulator)
  - vehicle-information-service.md, <service-name>.md (one page per external service)
  - code/
    - Cardinal.ExternalServices.slnx
    - src/Cardinal.FailureSimulator/, src/Cardinal.VehicleInformationService/, src/Cardinal.Simulators.Aardvark/ ...
    - tests/Cardinal.ExternalServices.Tests/ (one test project for everything)
```

The external services live once, in the External Services section, and are shared by every episode. They are never copied into an
episode's `code/` folder.

## The Course

Each episode's page (`index.md`) and script outline (`script.md`) lists what it covers in more detail.

### Chapter 1: Introduction: How To Do It Wrong

- 0101: Welcome and Scenario
- 0102: A Naïve Implementation. A slick-looking monolith; everything synchronous, inside the controllers, including
  sending the quotes and the policy confirmation by email.
- 0103: How It All Goes Wrong. A tour of the simulated services and failure dashboard; timeouts, lost quotes,
  duplicate quotes, a customer charged for a policy that's never activated.

### Chapter 2: Roll Your Own

Hand-rolled versions of each pattern, to show what's going on under the hood, and as the baseline for comparing
the frameworks.

- 0201: Background Work and Retries. Vehicle lookup in a `BackgroundService` and `Channel`; retries with
  exponential backoff (5s, 10s, 20s); responsive UI. Exercise: the same for the valuation service.
- 0202: Services and Message Queues. Split into services; Aspire; RabbitMQ with the raw .NET client; commands vs
  events; competing consumers. From here on, Aspire runs Mailpit and the external services too.
- 0203: Publish/Subscribe and Scatter-Gather. One subscriber per underwriter (Aardvark, Bullfrog, Capybara);
  message translators; aggregator; live updates with SignalR; Retrieve my Quotes.
- 0204: Reliable Messaging. PostgreSQL replaces SQLite; transactional outbox, idempotent consumer, dead-letter
  queues, circuit breaker.
- 0205: Sagas and Compensating Actions. The payment workflow; timeouts; refunds when activation fails.

### Chapter 3: Observability

- 0301: OpenTelemetry Across Messages. Trace context through message headers; business vs infrastructure
  metrics; Aspire dashboard locally, Grafana in production.

### Chapter 4: NServiceBus

We move one conversation at a time, and our own messaging runs alongside NServiceBus until 0404.

- 0401: A First NServiceBus Endpoint. Starts from 0301. Emails; endpoints, recoverability, the error queue; a bridge
  from our own outbox.
- 0402: Events and the Outbox. Looking up a car; publish/subscribe, the last try, the outbox, the transactional session.
- 0403: Scatter-Gather with NServiceBus. Quotes; delayed messages, the rule of three, circuit breaker or rate limiting.
- 0404: Deleting the Plumbing. Purchases; the hand-rolled code goes, and we count what's left.
- 0405: NServiceBus Sagas. The quotes and the purchase as sagas; deadlines instead of failure messages.
- 0406: NServiceBus in Production. ServicePulse, retrying safely, rate limiting for email, licensing.

### Chapter 5: MassTransit

- 0501: Messaging with MassTransit
- 0502: MassTransit State Machines

### Chapter 6: Brighter

- 0601: Brighter's Command Processor
- 0602: Long-Running Workflows with Brighter. To check with the Brighter maintainers: what Brighter offers for
  long-running workflows.

### Chapter 7: Wrapping Up

- 0701: Choosing an Approach. The four approaches side by side, and the non-technical considerations: hiring,
  licence changes, support, business continuity, total cost of ownership.

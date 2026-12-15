This is the handbook, course notes, video scripts and code samples for a video series I am preparing in collaboration with Particular Software.

The aim is 15 video episodes, 15-20 minutes each.

Six chapters, with each chapter containing a number of episodes.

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
- 01-introduction/
  - index.md (contents page for chapter 1)
  -  0101-welcome-and-scenario/
    - index.md (the module handbook with code samples using the example plugin to show snippets inline)
    -  script.md (the autocue script for the accompanying video)
    -  code/ (all code files below here)
  - 0102-a-naive-implementation
    - index.md (the module handbook with code samples using the example plugin to show snippets inline)
    -  script.md (the autocue script for the accompanying video)
    -  code/ (all code files below here)
- 02-roll-your-own-solution
  - index.md (contents page for chapter 2)
  -  0201-title-tbc/
    - index.md (the module handbook with code samples using the example plugin to show snippets inline)
    -  script.md (the autocue script for the accompanying video)
    -  code/ (all code files below here)
  -  0202-title-tbc/
    - index.md (the module handbook with code samples using the example plugin to show snippets inline)
    -  script.md (the autocue script for the accompanying video)
    -  code/ (all code files below here)
```



## The Course

### Chapter 1: Introduction: How To Do It Wrong

1. Introduce the scenario
2. Demonstrate a naïve implementation that fails in various ways (timeouts, data going missing, quotes being duplicated, etc.).
   1. This should look good - semantic HTML, CSS, responsive design; it looks really slick (albeit very minimalist) 
3. It's a monolithic app where everything happens inside the controllers. Everything is synchronous; any time-outs from remote services 
4. Talk through the various external services, how they work and how they've been implemented for the purpose of this workshop.

### Chapter 2: Roll Your Own Microservices

We start introducing some resiliency patterns as we work through the user journey.

The idea here is to demonstrate a hand-rolled implementation of these patterns, which will show exactly what's going on under the hood, but will also provide a basis for comparison when we show them side-by-side with implementations using NServiceBus, MassTransit and Brighter in the next section.

* VehicleInformationService - what if it's slow to reply?

  * Demonstrate in-process resiliency - move the request/response into a BackgroundWorker, set up a cross-channel queue
  * Implement a retry pattern - timeouts at 5s, 10s, 20s, with exponential backoff
  * Front-end - use rich UI patterns (loading spinners?) to create a responsive UI even when the backend service is slow to respond.

* VehicleValuationService - as an attendee exercise; apply the same resiliency patterns that we used above.

* Retrieving Quotes

  * Publish/subscribe. A new quote request gets published to a bus in a standard format. We create a dedicated subscriber service for each underwriter, which handles translating the request format, communicating with the remote API, and publishes the result to a bus so the main web application can subscribe to it

* 

  


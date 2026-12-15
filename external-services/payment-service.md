---
title: Payment Service
parent: External Services
nav_order: 7
---

# Payment Service

A simulated payment provider, with the same flow as a hosted checkout such as Stripe's, and none of its user
experience. The customer's page says "THIS IS A SIMULATION" and "You are paying £X", with Confirm and Cancel
buttons. There's nowhere to type card details, so nobody can mistake it for a real payment page.

The code is in `code/src/Cardinal.PaymentService`, and runs at `http://localhost:5241`. Its home page (`/`)
documents the API.

## The Flow

1. Cardinal creates a session, `POST /v1/sessions`, with the amount in pence, a description, and the URLs to send
   the customer back to. The API key, `cardinal-payments-demo-key`, goes in a bearer token.
2. Cardinal sends the customer to the session's `paymentUrl`.
3. The customer confirms or cancels, and comes back to the success or cancel URL, with `?session_id=` added.
4. Cardinal checks the session, `GET /v1/sessions/{id}`. When it's `paid`, it has a `paymentReference`, which
   Cardinal gives the insurer when it activates the policy.
5. If the session has a `callbackUrl`, that's told when it's paid: once, with no retries.

A session nobody pays expires after 30 minutes. `POST /v1/sessions/{id}/refund` refunds a paid session, for when
the insurer won't activate the policy.

{: .talk }

Why check the session's status when the customer has come back to the success URL? Anyone can visit that URL.
And why not rely on the callback? It's sent once, and Cardinal might be down when it arrives.

Only the API can be made to fail. The customer's payment page always works: the simulation is of the provider's
API, not the customer's experience.

---
title: Traffic Simulator
parent: External Services
nav_order: 8
---

# Traffic Simulator

Lots of simulated customers, all shopping for car insurance at once, so that we can see what happens to Cardinal when
it's busy. It isn't a service: it's a console application that visits Cardinal's website, as a customer's browser would.

It works with every episode, because it doesn't have a list of URLs to visit. It looks at each page, and decides what to
do: fill in the form, wait for the car, watch the quotes arrive, buy the cheapest, and pay for it.

The code is in `code/src/Cardinal.TrafficSimulator`.

## Running It

Start Cardinal and the external services, from any episode. Then, in another terminal:

```powershell
cd external-services/code/src/Cardinal.TrafficSimulator
dotnet run
```

That's 50 customers, until we press Ctrl+C. When one of them finishes, another one arrives, so there are always 50.
Options go after a `--`:

```powershell
dotnet run -- --users 250 --minutes 2
dotnet run -- --users 20 --pause 0 --buy 100
```

| Option | Default | What it's for |
|---|---|---|
| `--users` | 50 | How many customers are on the site at once |
| `--ramp-up` | 10 | How many seconds it takes for them all to arrive |
| `--minutes` | 0 | How long to run for. 0 means until we press Ctrl+C |
| `--pause` | 2 | How many seconds they spend on each page, on average |
| `--buy` | 33 | The percentage of customers with a quote who buy it |
| `--cancel` | 10 | The percentage of buyers who change their mind on the payment page |
| `--leave` | 2 | The percentage who leave at each page |
| `--url` | `http://localhost:5042` | Where Cardinal is |

Every customer has a random name, car and email address. The emails all go to `example.com`, and we can read them in
Mailpit.

{: .warning }

A lot of simulated customers looks exactly like an attack, so `--url` only accepts addresses on our own computer.

## What It Shows

The tables change while it's running, and Ctrl+C prints them again for the whole run. "Typical" is the median: half of
them were faster. "Slow" is the 95th percentile: one in twenty was slower than that.

- **Page** is about individual requests: how many there have been from each page, how many failed, and how long they took.
  It includes the requests that the page's scripts make.
- **Waiting for** is about customers. It's the time from clicking a button until the car, all of the quotes, or the policy
  is on the page, however many requests that takes.
- **Insurer** counts the answers from each one, and how many didn't arrive before our deadline.
- **Visits ended with** is what happened to each customer in the end. Nobody waits for more than two minutes.

## Try It

Run it against 0102, then 0205, then 0406. These results are all from the same computer. "Pages" is how long the slowest
kind of page typically took.

| Episode | Customers | Pages | All the quotes: typical | Slow | Bullfrog's quotes that were too late |
|---|---|---|---|---|---|
| 0102 | 100 | 3.1s | 3.1s | 5.9s | None: there's no deadline |
| 0205 | 100 | 0.01s | 15.4s | 20.9s | None |
| 0205 | 250 | 0.01s | 30.9s | 32.5s | 190 out of 298 |
| 0406 | 100 | 0.02s | 4.1s | 6.2s | None |
| 0406 | 250 | 0.02s | 7.1s | 16.9s | None |

In 0205, every page is fast, nothing fails, and the web app, the database and the message broker have hardly anything to
do. But the customers are waiting for half a minute, and most of them never see a price from Bullfrog. Open RabbitMQ's
management page while it's running, and look for the queue with hundreds of messages in it.

Bullfrog takes three seconds to work out a price, and `MessageConsumer` handles ten messages at once. That's about three
quotes a second, however fast everything else is. When customers ask for more than that, the queue grows.

{: .talk }

NServiceBus isn't what makes 0406 faster. By default, it handles as many messages at once as the computer has processors,
and this one has 32. Our own `MessageConsumer` always handles ten. Change `MESSAGES_AT_ONCE`, and 0205 will be faster too.
So why not set it to a thousand? What would a real insurer do if we sent it a thousand requests at the same time?

{: .talk }

Once a quote's too late, nobody wants it. But its message is still in the queue, and we still spend three seconds of
Bullfrog's time on it, while a customer who's still waiting is behind it. What could we do about that?

Then make things worse. While it's running, open an insurer's failure dashboard, such as `http://localhost:5238/failures`,
and set the chance of a server error to 30%. Which episodes' customers notice?

{: .note }

The simulated customers, Cardinal and all the external services are sharing one computer. That's fine for comparing one
episode with another, but it doesn't tell us how many customers a real system could cope with.

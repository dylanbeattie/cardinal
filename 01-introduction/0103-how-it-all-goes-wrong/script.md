---
title: Video Script
parent: "0103: How It All Goes Wrong"
grand_parent: "Chapter 1: Introduction"
nav_order: 1
body_class: draft
---

# Video Script

## Recap

Hello folks - how's it going?

In the last episode of this series about building Cardinal - a price comparison system for motor insurance - we looked at the "happy path" scenario. I typed in a registration number, Cardinal found my car, worked out what it was worth, got me three prices, took my simulated money, and gave me a policy number. Everything worked, first time.

And then we drew a diagram of what had actually happened, and we counted fifteen or sixteen separate conversations with other people's computers, one after another, and I said that every one of them has to work or our customer's going to be looking at the sad cardinal.

So let's do some arithmetic. Say every one of those services is pretty good. Not perfect, but ninety-nine percent of the time, you ask it a question and you get an answer. Ninety-nine percent sounds great, right? I actually got ninety-nine percent in one of my A-level maths exams... somewhere out there, there's a timeline where I'm a pure mathematician instead of teaching you folks how to build distributed systems. Thing is, to sell a customer an insurance policy, we need sixteen successful network calls in a row. And if I remember my A-level maths correctly, probability is multiplicative, so the effective reliability of our system is .99 times .99 times .99, sixteen times over - or .99 to the power of 16, if you're into the whole exponentiation thing - and that comes out at eighty-five percent.

[VISUAL: 0.99 × 0.99 × 0.99 ... = 0.85]

That means if a hundred customers try to buy insurance, fifteen of them will end up with an error message - and nobody did anything wrong. There's no bugs in the code, the customers are entering the right data, all our external systems are 99% reliable... and yet our hit rate on taking actual money from customers who are trying to pay us is a whopping eighty-five percent. That's not even one nine.

In this episode, we're going to see what that actually looks like... because if you think the worst possible outcome is that somebody has to reload the page and try again? Oh, sweet summer child... we have such *wonderful* things to show you.

## Simulating Failures

[VISUAL: terminal, `external-services/code`]

OK, we're going to fire up the code, same as last time: docker compose up in one window, to spin up all of our simulated external services, and Cardinal in the other.

```powershell
docker compose up
```

```powershell
dotnet run --project src/Cardinal.WebApp
```

And I promised I'd tell you what the failures page does. So here's the vehicle information service, localhost 5236, slash failures.

[VISUAL: the failure dashboard, at http://localhost:5236/failures]

This is a control panel for creating chaos. At the top, we've got delays: what's the chance that a request is going to be slow, and how slow? Then underneath, there's all the ways it can fail. We can drop the connection, so you ask a question and the other end just hangs up on you. We can send back a 500, internal server error. We can send a 429, too many requests, which is the server saying "whoa, slow down, come back in ten seconds."

And then there's my favourite, which is garbage. Garbage says "200 OK! Here's your data!" and then stops halfway through a sentence. So the status code's fine, the content type's fine, but the JSON or the XML that comes back from it just sort of randomly stops...

They're all percentages, so if I put twenty in here, that's one request in every five, at random, which is a lot more like real life. But random's no good for a demo, so today we're mostly going to be using a hundred.

All six of our simulated services have one of these pages, and they're all separate. Bullfrog can be having a terrible day while Aardvark's absolutely fine. Which, again, is a lot more like real life.

Right. Let's break something.

## When Slow Is Worse Than Broken

We'll start gently. I'm going to tell the vehicle information service to be slow: chance of a delay, a hundred percent. Shortest delay, four thousand milliseconds; longest delay, four thousand milliseconds. Save.

[VISUAL: set DelayPercent 100, MinDelayMilliseconds 4000, MaxDelayMilliseconds 4000. Then switch to Cardinal.]

And here's our customer. AB12CDE, Find My Car...

[VISUAL: don't cut this. Leave the wait in.]

...and I want you to notice what you can see right now. Nothing. The page hasn't changed. The button's still there. There's a tiny little spinner up in the browser tab, and that's it. Is it working? Has it crashed? Did I actually click the button?

And there's the car. Four and a bit seconds. So it did work, but I'd bet a fair few people didn't stick around to find out.

Let's turn it up. Shortest delay, eight seconds. Longest delay, ten seconds.

[VISUAL: set MinDelayMilliseconds 8000, MaxDelayMilliseconds 10000]

Find My Car...

[VISUAL: five seconds of waiting, then the sad cardinal]

And there he is. "Sorry, something went wrong." Let's have a look at the error details.

[VISUAL: error details open, zoomed in on the exception message]

`The request was cancelled due to the configured HttpClient.Timeout of five seconds elapsing.`

 So that one's us. We decided that five seconds is as long as we're prepared to wait, and when it wasn't back in five seconds, we gave up.

If you leave that timeout line out, by the way, `HttpClient`'s default is a hundred seconds. A minute and forty, staring at a page that isn't doing anything.

Here's the problem, though - the vehicle information service isn't down. If we'd waited another three or four seconds, it would've told us all about that SEAT Ibiza. We asked a question, we got bored, and we walked off while they were still looking it up.

And when something's switched off, you find out right away. Connection refused, bang, done, you can go and do something else. When something's *slow*, you can't tell. Is it going to answer in one more second? Is it never going to answer? From where we're sitting, those look exactly the same. There's no way to know, so you have to pick a number, and whatever number you pick is going to be wrong for somebody.

On one hand, we can always increase our own timeouts. If we're not getting responses reliably with ten seconds, make it fifteen. Still not getting replies? Twenty seconds. Twenty-five... except at some point, the customer's browser is going to get bored of waiting for *us*, and the page is going to time out... so what does our customer do? Well, they do what everybody does. They hit refresh. And that sends *another* request to a service that's already struggling. Now imagine there's a thousand people doing that at the same time. The service is slow because it's busy, so everybody hits refresh, so it gets busier, so it gets slower.

And what do we know about this customer? Well... nothing. We don't hit the database until we've got the response from the lookup, and we never got the response. A customer came to our website, they wanted to give us money, and we've got no record that they were ever here.

[VISUAL: the sequence diagram from 0102. The first two request lines, with no response, and nothing on the database line]

OK. Let's put that back to zero, and break something else.

[VISUAL: set DelayPercent to 0 and save]

### If One System's Down, Everything's Down

This time, I want to break one of the insurers. Now, there's three of them, and if one's having a bad day, we've still got the other two, right? Two quotes isn't as good as three quotes, but it's still a choice. The customer can still buy a policy. We still make a sale.

So let's fill in the form. SEAT Ibiza, email address, that's what it's worth, there's my name, my date of birth...

[VISUAL: speed up the form filling. Stop on the cover page.]

And now before I click the button, I'm going to go over to Capybara, localhost 5240, slash failures, and set 500 Internal Server Error to a hundred percent. Capybara's having a bad day. Aardvark and Bullfrog are both absolutely fine.

[VISUAL: http://localhost:5240/failures, set ServerErrorPercent to 100 and save]

Get My Quotes.

[VISUAL: three seconds of waiting, then the sad cardinal]

Oh dear.

So we waited three seconds, and we got nothing. And you know what those three seconds were? That was Bullfrog working out our price. It worked! Aardvark gave us a price straight away. Bullfrog thought about it for three seconds and *it* gave us a price. And then we asked Capybara, Capybara said "500", and we threw the whole lot in the trash.

Here's the code.

{% example ../0102-a-naive-implementation/code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="160-167" %}

Remember I asked you to keep something in mind, last time? That we don't save the quotes until all three insurers have replied? This is why. Aardvark's quote is here, in memory. Bullfrog's quote is here, in memory. Then the call to Capybara throws an exception, we never get as far as the database, and two perfectly good quotes vanish into thin air.

And it's worse than that, because I can go to the quotes page for this customer. I'll just change "cover" to "quotes" in the address bar...

[VISUAL: edit the URL from /quote/{id}/cover to /quote/{id}/quotes. The page has an empty table.]

"Your quotes. We've emailed these to you too." No, we haven't! There's nothing in the table, there's nothing in Mailpit, and our website's looking the customer in the eye and telling them to check their inbox. It's not lying on purpose. It's just that whoever wrote that page never imagined you could get here without any quotes.

[VISUAL: Mailpit, with no new message]

But over at Aardvark, they think it went brilliantly. They gave us a price, they've got a record of it, and as far as they're concerned, they're waiting to hear back. So now there's two companies who believe that something happened, and one company, us, who's got no idea.

And so the customer tries again, and we go back to Aardvark, and back to Bullfrog, wait another three seconds, and get as far as Capybara. Which is still broken. We can do this all day.

One insurer out of three is having a problem, and we can't sell *any* insurance. Adding a third insurer was supposed to give our customers more choice, and what it's actually done is given us one more thing that can take the entire site down. If the boss comes in tomorrow and says "great news, we've signed up seven more!"... with this design, that's not great news.

[VISUAL: set ServerErrorPercent back to 0 on Capybara and save]

## Click. Click Click.

This next one's a bit different, because nothing's broken. Everything's switched back on, all the insurers are healthy, everybody's having a lovely day. The unreliable component this time is the human being.

You remember what the page looks like while we're waiting for quotes? It doesn't look like anything. There's a button, and you click it, and nothing happens for three seconds. And what do people do when they click a button and nothing happens?

[VISUAL: the cover page. Click Get My Quotes, wait about a second, click it again.]

Get My Quotes... hmm. Did that work? Get My Quotes.

[VISUAL: the quotes page, with six rows]

[CHECK: rehearse this in your browser. I tested it with two overlapping requests rather than real clicks. You should get two of every insurer.]

And look at that! Six quotes. Two from Aardvark, two from Bullfrog, two from Capybara, and they're exactly the same prices. And over in Mailpit...

[VISUAL: Mailpit, with two copies of the quotes email]

...two emails.

So what happened? When I clicked the button the second time, the browser gave up on the first request and sent a new one. But nobody told Cardinal. That first request was already running, on our server, and it carried right on, asking for quotes, for a web page that nobody was ever going to see. And then the second one turned up and did it all again.

Look at it from Cardinal's point of view. Two requests arrived. They're both valid. They've both got the right details in them. Is that one person who clicked twice? Is it one person who changed their mind, went back, and really did want a new set of quotes? It doesn't know. Nobody ever taught it to ask the question.

Now, I know what some of you are thinking - just disable the button when you click it. And yes, we should, it's one line of JavaScript, and it'll fix this particular way of making it happen. But it won't fix somebody pressing refresh. Or a dodgy mobile signal where the request gets through and the response doesn't, so the user tries again. And in the next episode, *we're* going to start sending things twice, on purpose, because that's what a retry is. So duplicates aren't a user interface problem. They're a fact of life, and somewhere in this system, something's got to be able to say "hang on, haven't I already done this one?"

For quotes, it's a bit embarrassing. It looks untidy, and if any of these insurers charged us per quote, it'd cost us money... messy, maybe expensive, but not catastrophic.

But now let's walk through something which could have far more serious consequences.

I've got a fresh set of quotes here, and I'm going to buy the cheapest one, which is Bullfrog.

[CHECK: the prices depend on the driver, so break whichever insurer you pick. Aardvark is 5238, Bullfrog 5239, Capybara 5240.]

Buy This Policy. And here we are on the payment page. This is a simulation, no real money, all that good stuff.

[VISUAL: the payment page. Leave it open, and switch to http://localhost:5239/failures]

And while our customer's here, digging around in their bag trying to find their credit card, something happens over at Bullfrog. Maybe they're deploying a new version. Maybe somebody tripped over a cable... we're going to simulate that incident. 500, internal server error, probability one hundred percent, save. Bullfrog's down until further notice... meanwhile, our customer's found their card, they confirm payment:

[VISUAL: the sad cardinal]

"Sorry, something went wrong. We're having a few problems at the moment. Please try again later."

[VISUAL: hold on this for a couple of seconds]

Put yourself in their shoes for a second. You've just put your card details in. You clicked confirm. And now there's a picture of a sad bird. Have you paid? Are you insured? Can you drive your car tomorrow?

Well, *we* can find out. If I go back to that payment page...

[VISUAL: open the payment page's URL again, from the browser history. "This payment session is paid."]

"This payment session is paid." So yes, you've paid. Are you insured? No. The payment provider's done its job, they've got the money, everything's fine as far as they're concerned. Bullfrog's never heard of you. They got a request, they fell over. And Cardinal, the one system in the middle that's supposed to know about both of those things... what does Cardinal know?

{% example ../0102-a-naive-implementation/code/src/Cardinal.WebApp/Controllers/PaymentController.cs lines="80-87" %}

We asked the payment provider "have they paid?", they said yes, and they gave us a payment reference. And we put it here, on the quote. In memory. Then we call Bullfrog, Bullfrog goes bang, and we never get to SaveChanges. There is nothing in our database that says this person has paid us.

So let's see what happens when they follow our advice and try again. They've still got the email with their quotes in it, and there's a link in there, so they click on that...

[VISUAL: Mailpit, click the link in the quotes email. The quotes page, with Buy This Policy next to Bullfrog.]

...and there's their quote, and there's a button that says "Buy This Policy". As if nothing had ever happened.

And let's say Bullfrog's back up again by now.

[VISUAL: set ServerErrorPercent back to 0 on Bullfrog and save]

Buy This Policy. Confirm payment.

[VISUAL: the "You're insured!" page]

"You're insured!" Hooray! They've got a policy, they've got a policy number, they've got a nice confirmation email that says how much they paid.

They paid twice.

[VISUAL: the two payment pages side by side, both "paid", with the total underneath. CHECK: use the prices on screen.]

There's the first payment, and there's the second one. And that confirmation page only knows about the second, because when they clicked "Buy This Policy" again, we got a new payment session, and we saved its ID over the top of the old one. That ID was the only thing we had that connected this customer to their first payment, and now it's gone. If they ring up and say "hey, you've charged me twice", we'd look them up on our system and tell them, in all honesty, that they're wrong.

I should be fair here: there is a way out of this. If the customer had pressed refresh on the error page, instead of starting again, and Bullfrog had recovered by then, it would've worked. We'd have checked the payment, activated the policy, and everything would've been fine. But that means our disaster recovery plan is "hope the customer presses F5". And think about what we tell people about payment pages! "Do not press refresh. Do not click the back button." We've spent thirty years teaching people *not* to do the one thing that would've saved us.

Now, if all of this was happening inside one database, we'd know exactly what to do. You put it all in a transaction: take the payment, activate the policy, and if anything goes wrong, roll the whole thing back, and it's like it never happened. But the money's in one company's system, and the policy's in another company's system, and there's no transaction that covers both of them. You can't roll back somebody else's database. The best you can do is notice that it's gone wrong, and then go and do something about it. Try the insurer again. And if that doesn't work, give them their money back.

And our payment provider can do refunds! It's right there in the API. Cardinal just never calls it, because it doesn't know there's anything to refund.

### Introducing Patterns

So that's four customers. One who left before we knew they existed. One who had two good quotes, which we lost. One who got everything twice, and one who paid twice.

The good news is: these aren't new problems. Every one of them is a problem that has happened countless thousands of times over the decades, and there are some very smart people out there who've spent decades working on this stuff, finding ways to solve these kinds of problems, and then sharing those solutions. Sometimes those solutions are code - libraries, modules and frameworks. But more often, they're what we call patterns: a description of  for solving a particular kind of problem, regardless of what language, platform or technology you're working with.

If you've never come across patterns before, this might be a slightly odd idea: how can software have a blueprint? The term originates from architecture - construction architecture, buildings and bridges and skyscrapers. For example, you need to connect two floors of a building but you don't have enough space for a regular staircase. What about a spiral staircase? A spiral staircase is a great example of a pattern: the exact size of the staircase, the materials it's made from, those are all determined by the project where it's being used - but a spiral staircase is an established solution that will probably solve your problem; you've just got to figure out how to incorporate it into your project. Software patterns are the same, and one of the most useful things about patterns is that they have names; once we all know what those names mean, we can talk about polling consumers and normalisers and message brokers instead of having to talk about methods and classes.

Patterns are also incredibly useful if you're using AI-assisted coding tools: it's much easier to tell Claude or Copilot to add an identity map to a data access layer, or to wrap a message publisher in an outbox, than to write dozens of lines of Markdown describing exactly what you want.

So, let's look at some patterns we'll be able to use to solve the problems we've identified with Cardinal.

[VISUAL: each problem appears next to its pattern and episode number, as it's mentioned]

Our slow vehicle lookup: that's work happening in the wrong place. The customer's stuck waiting for something that could be going on in the background, and when it fails, we only try once. So that's background work and retries, and we'll do that in the very next episode.

Losing the good quotes because of one bad one: we want to ask everybody at the same time, collect the answers as they come in, and show the customer what we've got. This is a pattern called scatter-gather - it's one of the many patterns we'll meet in this course that you'll find documented in Gregor Hohpe and Bobby Woolf's book "Enterprise Integration Patterns"

For that, we're going to need messages, and queues, and a bit of publish and subscribe.

The double click: we need to be able to get the same request twice and only do the work once. The word for that is *idempotent*, which sounds a lot more frightening than it is. The button at a pedestrian crossing is idempotent. You can press it once or you can stand there and press it forty times; you're only going to get one green man.

Finally, there's the payment. That one's going to introduce a couple of new ideas. First, we need to make sure that when something important happens, we write it down before we do anything else. And then we need something to keep track of the whole process, from start to finish, that knows what's supposed to happen next, and what to do if it doesn't. That's called a saga, and undoing the payment is called a compensating action.

You'll notice that what all four of these had in common was the *shape* of the thing. One request comes in, we do everything there and then, while the customer waits, and if any part of it goes wrong, we lose the lot. We can't make Bullfrog more reliable. We can't make the internet more reliable. We can't stop people clicking on buttons. All of that's somebody else's department. What we can do is build something that expects it.

## Coming Up

If you want to have a go at breaking it yourself, please do. We only did delays and server errors today, so try the garbage setting on Bullfrog, and see what happens when half an XML document turns up. Or set everything to one percent, all six services, and see how many times you can buy insurance before you meet the sad cardinal. By my arithmetic, it's about one go in seven or eight.

And in the next episode, we start fixing it. We're going to take that slow vehicle lookup, get it out of the way of the customer, and teach it to try again when it doesn't work the first time. And it's going to be so much better... and then we're going to restart the server, and find out what we forgot.

See you in part 4.

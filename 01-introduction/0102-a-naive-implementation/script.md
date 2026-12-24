---
title: Video Script
parent: "0102: A Naïve Implementation"
grand_parent: "Chapter 1: Introduction"
nav_order: 1
body_class: draft
---

# Video Script

## Recap

Hello folks - welcome back. How's everybody doing out there?

We're learning about building distributed systems with .NET, and in the last episode of this series, I told you all about the thing we're going to build: a price comparison site for car insurance, which we're going to call Cardinal. Why Cardinal? Because it's a good name. It's got "car" in it, so there's the motor connection; the northern cardinal is a very distinctive bird, so that gives us some inspiration for colours and branding - and, well, as a keen Scrabble player who grew up with MS-DOS, I just have a thing for eight-letter words.

The tricky part with a tutorial series like this is finding a scenario that's got just enough complexity. Too simple and the patterns just don't make sense - you wouldn't learn anything by adding a message bus to a todo list, 'cos todo lists are simple apps that just don't need that complexity. On the other hand, if we used a real insurance broker, we'd have dozens of screens and hundreds of different business rules and scenarios to cover, along with all the legacy quirks and integration headaches, and it'd be really hard to tell which bits were actually important.

So our scenario here is based on what it's actually like shopping for car insurance; it covers the most common messaging and integration patterns, and gives us enough complexity that we can see things going wrong, but it uses a much simpler data model than you'd find on a real price comparison system.

You give us your registration number, we look up your car, ask you a few questions, get prices from a bunch of different insurers, and then you pick one, pay for it, and you're insured.

Now, I'm very much of the opinion that there's no point showing a solution to somebody who's never seen the problem. When I was a computer science undergraduate, many years ago, I took a course in relational databases - and I remember every detail of that course, because the year before that, I'd spent a bunch of time using Microsoft Access to build databases, despite having no real clue how databases worked... so when the lecturer showed us primary keys and normalised tables, I was like "Ah! I get it! That would totally have solved my problem!"

So... before we start looking at any solutions, let's look at the problem.

## The Fallacies of Distributed Computing

There's a famous list called the "fallacies of distributed computing" - a list of eight things that people believe about networked computer systems, and of course everybody says they don't really believe them, but if you look at the amount of software in the world that appears to be built on the assumption these things are true, it's clear that there's a lot of folks out there who still believe in things like 100% reliability, zero latency, infinite bandwidth.

The list comes from Sun Microsystems, back in the 1990s. Bill Joy and his team at Sun Microsystems came up with the first four, L. Peter Deutsch took it up to seven, and James Gosling - the Java guy - added number eight. The fallacies are: one - the network is reliable. two - latency is zero. three - bandwidth is infinite. four - the network is secure. five - topology doesn't change. Six - there is one administrator. Seven - transport cost is zero. And eight - the network is homogeneous, which is a fancy way of saying that every connected system is using the same network protocols and the same data formats.

[VISUAL: the eight fallacies, appearing one at a time]

Show that list to any experienced developer and ask if they believe it, they'll say no. Actually, first they'll ask what homogeneous means, THEN they'll say no. Problem is, when it's just you, writing code on your laptop, those things *are* all true - or so close to true that you won't notice the difference. Latency basically is zero when you're pinging localhost. The network is secure - because you're the only one with access to your machine. There is one administrator - it's you. That's why they're the fallacies of distributed computing: if the computing isn't distributed, they don't happen.

But then when you deploy your code, and it's out there on the internet serving thousands of real customers, those things aren't true any more. The network will fail. Latency quickly adds up. You'll run out of bandwidth. You'll get nasty people trying to inject malicious traffic into your systems. Services move, IP addresses change - and as for "there is one administrator"?  That's the one that says if something breaks, there's somebody you can go and talk to, and they'll fix it. But when you're building on top of other companies' systems, there's a different administrator for every single one of them - if you're lucky. It's more likely that the "administrator" is you calling customer support and trying to get through to somebody in helpdesk who might be able to raise a ticket that if you're very very lucky might eventually get looked at by somebody who knows what XML is. They've all got their own release schedule, and their own idea of what counts as an emergency, and none of them has ever heard of you.

And as for the network being homogeneous? Folks, we can't even get Google Docs and Gmail to agree on how to format bullet points... once you start integrating with real-world systems, you'll find out that everybody has their own ideas about protocols, data structures, formats, timeouts... even something as simple as a free text field - how big is it? Does it support Unicode? UTF-8 or UTF-16?

So, the first version of Cardinal we're going to look at here is a beautiful case study in code that works on my machine. There are no deliberate bugs here; if those eight fallacies weren't fallacies, this would work just fine, we'd ship it to production and we'd be done. So let's take a look.

## Works On My Machine!

[VISUAL: terminal, in this episode's `code` folder]

I've got the code for this episode checked out from GitHub, I'm in the code folder, and we're going to run the web app.

```powershell
dotnet run --project src/Cardinal.WebApp
```

That starts up on localhost port 5042, and here we go: "Compare car insurance. Three insurers, one form." Nice.

There's no database to install, by the way; this is all running off SQLite, running in memory, so every time we start the app we get a nice clean database, and every time we stop it, everything's gone - which would be a terrible way to run an insurance company, but it's great for a demo.

Let's get a quote. It wants a registration number, so I'll put in AB12CDE, and click Find My Car...

[VISUAL: the browser spins for a few seconds, then the error page with the sad cardinal]

...and we wait... and, "Sorry, something went wrong." Oh. And there's our friend, the sad cardinal. We'll be seeing him a lot during this course... I use Claude Code a lot when I'm writing these kind of tutorials; it's pretty good at writing code, but it's *really* good at moving topics between chapters, summarising changes between two versions of a codebase, and at some point during the development of this series Claude started using "seeing the sad cardinal" as a euphemism for just about any system error. So that's fun.

But the important part is down here - there's a little link at the bottom here that says "Show error details", and if I click on that, we get the whole exception. I should say, you'd never do this on a real site - a stack trace is basically a free map of your application for anybody who wants to try breaking into it - but this is a tutorial, and I want us to be able to see what's going on.

[VISUAL: error details open, zoomed in on the exception message]

[CHECK: the exact exception on your machine. It should be "actively refused" on Windows, but the vehicle lookup has a five-second timeout, so if the connection is slow to fail you'll see a timeout instead, and the next paragraph needs changing.]

"No connection could be made because the target machine actively refused it. Localhost, 5236." So what's on localhost port 5236? Right now, nothing. That's where the vehicle information service is supposed to be. Cardinal doesn't know anything about cars. It takes your registration number, it calls somebody else's API and says "hey, what's this?" - and there's nobody there to answer.

And look at what that did to our customer. They haven't seen a price, they haven't seen a form, we don't have their email address. We don't even know they were here. All they know is that they typed in their registration number and our website fell over. They don't know, or care, that it's a problem with an external service - in fact, the whole reason our system exists is so that our customers don't have to deal with those external services. It's our name at the top of the page, and that means it's our problem.

## Simulating External Services

The whole point of this system is that there are a bunch of other companies out there on the internet that provide useful data and useful services. One of them is a company that'll provide vehicle details - we give them a vehicle registration, they'll tell us all about that car. One of them will give us an estimated value. There are the insurance underwriters themselves - the companies that actually provide the insurance. And then there's services which provide generic capabilities, like being able to send an email.

Take away all of those external dependencies, and our Cardinal website doesn't do anything except show error messages - so to get any kind of work done here, we're going to need to connect to *something*. But we also don't want to be burning through our API quotas - or worse, setting up real insurance policies and sending real emails. Instead, we're going to use local simulated versions of those external services, which provide just enough behaviour and data for us to build and test our app.

[VISUAL: the External Services page in the handbook]

If you look in the handbook that goes with this series, there's a section called External Services, and that's got a page for each one: what it does, what the API looks like, how you log in. The code's all in the same GitHub repository, in the external-services folder. Now, in real life, these would all belong to different companies, and you wouldn't get to see the code, or fix it, or restart it. So here's the rule for the rest of the series: we can read it, we can run it, but as far as Cardinal's concerned, these are somebody else's systems, and if we don't like how they work... tough.

Let's meet them.

First up, the vehicle information service. You give it a UK registration number, it tells you what kind of car it is. The data format's based on the real MOT history API, from the UK Driver and Vehicle Standards Agency, the DVSA. MOT, if you're not from the UK, is the annual safety check that every car has to pass once it's three years old - and MOT stands for Ministry of Transport, despite the fact the UK hasn't had a Ministry of Transport since 1970. Yeah. Naming things is hard.

So, the API format is real, but the cars aren't; they're fake, but they're deterministic, and they're statistically probable. Give it any valid registration number, and it'll invent a car - but it'll invent the *same* car every time, so if you're following along at home and you type in the same registration as me, you'll get the same car as me, and it'll probably be something fairly common like a Ford Focus.

Then there's the vehicle valuation service, which tells us what that car's worth - also completely made up, so please don't sell your car based on anything you see in this video.

And then there's the insurers. There's three of them: Aardvark, Bullfrog, and Capybara. They all do exactly the same job. Tell us about the driver and the car, and we'll tell you how much the insurance costs... but that's where the similarities end.

[VISUAL: the three insurers side by side: format, security, engine size, dates]

Aardvark is a nice straightforward JSON API, with a username and password, and it wants to know the size of your engine in litres. Bullfrog speaks XML, uses a bearer token, wants engine size in cubic centimetres, and dates the British way round, with the day first. And Bullfrog doesn't give you a price. Bullfrog gives you a reference number, and says "yeah, we're working on it, ask me again in a bit."

And Capybara's back to JSON, except now it's all in snake case, you need to go and get an OAuth token before it'll even talk to you, all the prices are in pence, and it doesn't want to know how many *years* you've had your driving licence, it wants to know how many months.

And if you're looking at that and thinking "oh, come on, that's ridiculous, nobody would design it like that"... well, no. Nobody did. That's three different companies, with three different teams, who've never met each other. If you've ever done any kind of integration work, this is just what Tuesday looks like.

Story time. A few years back, I was staying in a ski lodge in Hafjell, in Norway; one of the resort staff came round with fresh towels and firewood, and I had to pay for it. Most people in Norway use a thing called VIPPS to pay for stuff online... but foreigners can't get VIPPS, so I tried to pay using my VISA card.

It was about a thousand Norwegian kroner - that's about a hundred pounds, give or take. I scan the QR code, I type in my credit card number... now, in Norway, a thousand kroner looks like this: kr 1000,00 - they use a comma as a decimal separator. They send that number to Visa... except they don't specify a currency and they don't specify how its formatted. My Visa card is British. So Visa's payment system sees 1000,00, removes the comma because in the UK that's just how we separate blocks of zeros, assume the price is in pounds because nobody specified a currency, and I get asked to approve a payment of one hundred thousand pounds, sterling, for eight bath towels and a bag full of logs.

I said no.

Moral of the story: when you're sending data between two systems, never, ever, ever, EVER make any assumptions about strings, numbers, dates, times, currencies, codes... even something as apparently standardised as an ISO country code works great until you discover that in YAML, SE is the string SE and DK is the string DK and NO is false, because in YAML "yes" and "no" are Boolean values, they're case-insensitive, and they don't need to be quoted.

So we're going to spending a fair bit of time looking at how to translate and validate data formats when we talk to these external systems.

Number six is the payment provider. If you've ever used something like Stripe, it's the same idea. We don't want to go anywhere near anybody's credit card number, so we say "hey, we need this customer to pay you this much money", they give us back a URL, we redirect our customer to that URL, they pay, they get bounced back to us - and, maybe most important, we can then ping the payment provider and say "hey, did this customer *really* pay?"

And finally, email. For that, we're using something called Mailpit, and Mailpit's the only one of these I didn't build: it's a real open source tool, and it's brilliant. It pretends to be a mail server. You send it an email, it goes "yep, got it" - but it doesn't actually deliver it; it stores it in memory, and gives us a neat web interface we can use to look at it.

## Run All The Things!

OK, so that's seven more things we need to run, and I don't want to open seven terminal windows, so we're going to run them all in Docker. You'll need Docker Desktop, or Rancher Desktop, which is what I'm using here. I'll leave Cardinal running, open up another terminal, cd into external-services, code, and then it's `docker compose up --build`:

```powershell
cd external-services/code
docker compose up --build
```

There's a file in this folder called `compose.yaml`, and that's the list of everything we want to run and which port it goes on. "Build" says "build the images from the source code first"; the first time you run this it might take a few minutes, 'cos it's got to download the .NET SDK and compile six different services.

[VISUAL: time-lapse of the build, then all seven containers starting]

And there we go. Six services and a mail server. Let's check they're really there: if I open up localhost 5236... that's the vehicle information service, and there's the documentation for how to use it. They've all got a page like this. They've also all got a page called "failures", and I'm not going to tell you what that does yet, but if you've been paying attention, you can probably guess.

And this is Mailpit, on localhost port 8025. No messages. Let's see if we can fix that.

## The Happy Path

Back to Cardinal. I haven't restarted it, I haven't changed anything. Same registration number, AB12CDE. Find My Car...

[VISUAL: the "We've got your details" page]

And it's a car! It's a 2012 SEAT Ibiza, in black, with an 1198cc petrol engine. So this is the happy path, the journey where everything works, and the customer does exactly what we hoped they'd do. Let's walk it all the way to the end.

It wants my email address, so it can send me my quotes. [DYLAN: pick an email address you're happy to have on screen. Mailpit catches everything, so it doesn't have to be real.] Click Continue - and that's just called the valuation service, and it reckons my car's worth... that much. [CHECK: say the value on screen.] If I thought that was wrong I could change it, but that seems fair enough for an old Ibiza. Continue.

Now it wants to know about me. Title, name, date of birth, what kind of licence I've got, how long I've had it. I'll fill that in...

[VISUAL: speed up the form filling]

...and then what kind of cover would I like? Comprehensive, please. How many years no-claims bonus - that's how long it's been since I last crashed into something. And when do I want it to start? It's defaulted to tomorrow, and tomorrow's fine.

OK. Here's the big one. Watch the browser when I click this button. Get My Quotes...

[VISUAL: don't cut this. Leave the wait in, at normal speed.]

one mississippi, two mississippi, three mississippi...

And there they are! Three quotes, cheapest one first. [CHECK: read out the three insurers and prices. Use a driver over 21, and all three should give you a price.] Neat.

You noticed the pause, though, right? About three seconds. Hold that thought, we're going to come back to it.

Now, let's buy one. I'll go for the cheapest, 'cos that's what everybody does. "Buy This Policy", and look at the address bar: we've left Cardinal. This is the payment provider's site. And this is where I'd put in my credit card number, except it says "THIS IS A SIMULATION" in great big letters, and there's nowhere to type a card number even if I wanted to. That's on purpose. I really don't want anybody watching this to end up typing real card details into my fake payment page. So: confirm payment...

[VISUAL: the "You're insured!" page]

"You're insured!" There's my policy number, there's how much I paid, there's my payment reference. Amazing. I've paid simulated money for a fictitious policy for a non-existent car... let's just check I got my policy confirmation email:

[VISUAL: Mailpit, with two messages in the inbox]

Two emails. This one's my quotes: here's all three prices, and there's a link in here that takes me right back to the page where I can buy one. And this one's the confirmation: "Your car insurance policy", with the policy number, what I paid, and "Thank you for using Cardinal."

And that's it. From a registration number to an insurance policy in a couple of minutes, and every single bit of it worked.

Looks good, right? Ship it?

Oh no... not so fast.

## Diagram Time

So let's look at what actually happened there.

[VISUAL: the sequence diagram, empty: the customer's browser on the left, then Cardinal, the database, vehicle information, valuation, Aardvark, Bullfrog, Capybara, payments, and mail]

This is a sequence diagram. Everybody who's involved gets a line, time goes down the page, and every arrow is somebody asking somebody else for something. On the left here, that's our customer, with their browser. Next to them, that's Cardinal. Then there's our database, and then over here is everybody else.

Solid lines are requests, dashed lines are responses. And the thing to watch for is the gap between them, because any time there's a solid line going out and the dashed line hasn't come back yet, somebody's waiting.

[VISUAL: request line, browser to Cardinal: the registration number]

So, first request. The customer types in their registration number, clicks Find My Car, and their browser sends that to Cardinal.

[VISUAL: request line, Cardinal to vehicle information]

Cardinal can't answer that on its own, so before it can reply, it sends a request of its own, over to the vehicle information service: "hey, what's AB12CDE?" In the code, that's this line here - `Client.send`. We call send, and the thread that's handling this request stops, right there, and nothing on the next line can happen until the other end replies. We call that a *blocking* call. This is the line that blew up when we ran Cardinal on its own. And look at the diagram: we've got two solid lines and no dashed ones. Cardinal's waiting for the vehicle service, and the customer's waiting for Cardinal.

[VISUAL: response line, vehicle information to Cardinal; then Cardinal to the database; then the response back to the browser]

This time, we get a response. "It's a SEAT Ibiza." Cardinal saves that to the database, and that's the first time we've recorded anything at all about this customer. And only then does the browser get its response: here's your car, what's your email address?

[VISUAL: browser to Cardinal: the email address; Cardinal to valuation and back; Cardinal to the database; response to the browser]

Next one's the same pattern. The email address comes in, Cardinal sends the details of the car to the valuation service, waits, gets a number back, saves it, and responds to the customer.

[VISUAL: the value, driver and cover pages: browser to Cardinal, Cardinal to the database, and back]

Then we've got the car's value and the driver's details. Those are nice short ones: we get the request from the customer's browser, we save the data, we send the response. There's no external services involved, so there's a lot less to go wrong.

Then you click "Get My Quotes."

[VISUAL: request line, browser to Cardinal: Get My Quotes. It stays open until the end of this section.]

Here's the request from the browser. Keep an eye on that one, 'cos it's going to be a while before it gets an answer.

[VISUAL: Cardinal to the database: save the customer's answers]

First, we save the customer's answers. Good.

[VISUAL: request and response, Cardinal to Aardvark]

Then we send a request to Aardvark, with everything we know about the driver and the car, and we wait, and the response comes back with a price in it. One down.

[VISUAL: request and response, Cardinal to Bullfrog: a reference number, but no price]

Next, Bullfrog. Same information, but this time in XML, and the response comes back pretty quickly - but there's no price in it. It's just a reference number. So we send another request: "is it ready yet?"

[VISUAL: a request and a "PENDING" response, repeated, once a second. The last response has the price.]

"Pending." Wait one second. Is it ready *now*? "Pending." Wait another second. How about now?

[VISUAL: the polling loop in `GetBullfrogQuote`]

And that's exactly what the code does. There's a while-true loop in here, and at the bottom of it is `Thread.Sleep`, one second. We've paid good money for a server, and we're telling it to have a little sleep.

So *that's* where our three seconds went. Bullfrog takes about three seconds to work out a price, so everybody waits three seconds. And look at Capybara, over here: there's no lines going to it at all. We haven't even asked yet. Capybara could've had a price ready ages ago, but it's third in the queue.

[VISUAL: two requests and two responses, Cardinal to Capybara: the token, then the price]

And when we do finally get there, it's two requests: one to get a token, and then another one to get the price.

[VISUAL: Cardinal to the database: save the quotes. Then highlight the gap between this line and the one that saved the customer's answers.]

*Now* we save the quotes. And look at the database line on the diagram, because there's something important here. We saved the customer's answers up here, before we asked anybody for a price. We save the quotes all the way down *here*, after all three insurers have replied. And in between? We've got a price from Aardvark, and then we've got a price from Bullfrog, and the only place they exist is in memory, inside that one web request. They haven't been recorded anywhere.

[VISUAL: request and response, Cardinal to mail; then, at last, the response to the browser]

So we've got all three, they're saved, and we're done, so we can show the customer their... no. Not yet. First, we've got to send the email. Cardinal connects to the mail server, hands over the message, waits for the mail server to say "yep, got it", disconnects, and only *then* do we get this dashed line, all the way back to the browser. That's every single thing that happened while I was sat here counting mississippis.

[VISUAL: browser to Cardinal: Buy This Policy; Cardinal to payments and back; Cardinal to the database; response to the browser]

Then we get to paying for it. The customer clicks "Buy This Policy", we send a request to the payment provider, and the response has a session ID and a URL in it. We save the session ID, and we send the customer off to that URL.

[VISUAL: browser to payments and back. Nothing touches Cardinal's line.]

And for this next bit, Cardinal's not involved at all. The customer's on somebody else's website, and we're hoping they come back.

[VISUAL: browser to Cardinal; then request and response, Cardinal to payments: "paid"]

When they do come back, that's another request, and Cardinal's first question is for the payment provider: "did they really pay?" - 'cos that's just a URL, anybody could type it in. The response says yes, they did.

[VISUAL: request and response, Cardinal to the insurer; then Cardinal to the database]

So we send a request to the insurer: "they've paid, please activate the policy." The response has a policy number in it, and we save that.

[VISUAL: request and response, Cardinal to mail; then the response to the browser]

Then we send another email. And *then* the customer gets the page that says "You're insured."

[VISUAL: highlight the "paid" response, then the line where we save to the database]

Now, take a look at the order here... the customer has paid at *this* point. We've taken their money - but we don't actually make a note of that in our own system until *this* point. and in between those, there's a request to an external API.

What could possibly go wrong?

## It All Adds Up

[VISUAL: the complete diagram, zoomed out, with a counter for the calls]

So let's count them up. One call for the vehicle, one for the valuation. One to Aardvark. Bullfrog's one to ask, and then about four more to say "is it ready yet?" Two for Capybara. That's ten, and we've sent an email, so eleven. Create a payment session, twelve. Check the payment, thirteen. Activate the policy, fourteen - or fifteen if you picked Capybara, 'cos they want another token. And another email. Call it fifteen or sixteen conversations with other people's computers, to sell one insurance policy. And every one of those has to work, first time, in exactly the right order, or our customer's going to be seeing the sad cardinal again.

Now, I know some of you are watching this and yelling "async!" at the screen. "Dylan, it's 2027, why aren't you using async and await?" And that's a fair point. If this was a real project, we absolutely should be. But think about what it would change. Async means that while we're waiting for a response, the thread can go and handle somebody else's request. Which is great for the server, 'cos it can handle a lot more people at once. But our customer? They're still sat there. It's still three seconds. Bullfrog still has to answer before we ask Capybara, and if one of those calls goes wrong, you still lose the lot. Async makes much better use of the server. It doesn't change the *shape* of this diagram.

And it's the shape that's the problem. Our customer is at one end of a very long chain of other people's systems, and they're waiting on every single link in that chain.

If you want to explore this in more detail, the handbook page for this episode goes through all of the code, controller by controller, including all three insurers in their full glory. Download it, run it, try a few different cars. See if you can persuade one of the insurers to turn you down - it's not difficult.

That's Cardinal on a really good day. Everybody's online, everybody answers right away, nobody clicks a button twice, nobody closes their browser at the wrong moment... I've been building web applications for a long time, and some days really are like that; that's how these kinds of naïve, optimistic solutions end up in production and sometimes run there quite happily for a really long time before anything goes wrong.

But eventually, something's going to fall over. You remember I said every one of those services has a page called "failures"? In the next episode, we're going to sprinkle a little bit of chaos into our system. We're going to make things slow. We're going to make things break. We're going to lose some perfectly good quotes, and we're going to take somebody's money and not give them any insurance. And we'll do all of that without changing a single line of Cardinal's code.

See you in part 3.

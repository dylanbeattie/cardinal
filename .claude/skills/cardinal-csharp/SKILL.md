---
name: cardinal-csharp
description: Dylan's patterns and conventions for C# in the Cardinal episodes - settings classes, calling external services, retries, mapping replies, extension classes, queues, background workers, one type per file, and naming. Use whenever writing, changing or reviewing C# code in any episode's code folder, or porting a change from one episode to another.
---

# C# in Cardinal

These are patterns Dylan introduced by refactoring the code by hand. Use them for new code, and when changing code that
does the same job. Formatting is in each code folder's `.editorconfig`, and the general rules are in
`.claude/CLAUDE.md`. For NServiceBus, use the `nservicebus` skill as well.

The best example is `VehicleLookupWorker` in 0201, with the classes it uses. If this file and Dylan's latest code
disagree, follow the code, and update this file.

Don't rewrite code that nobody asked about just to make it match. Several older settings, such as
`VehicleValuation:Url`, are still read by key.

## Settings

- Bind each configuration section to a class called `SomethingSettings`, not `SomethingOptions`. In a web app, it goes
  in the `Configuration` folder. In a small service, it goes next to `Program.cs`.
- Inject the class itself, never `IOptions<>`, and never read a setting by its key.
- The injected instance is always called `settings`.
- The section's name is a constant, `SECTION_NAME`.
- Durations are numbers in the JSON, with the unit in the name. A read-only property turns each one into a `TimeSpan`,
  and other code uses that.

```csharp
/// <summary>Settings from the "VehicleInformation" configuration section.</summary>
public class VehicleInformationSettings {
	public const string SECTION_NAME = "VehicleInformation";

	public required string Url { get; set; }

	public double TimeoutSeconds { get; set; }

	public TimeSpan Timeout => TimeSpan.FromSeconds(TimeoutSeconds);
}
```

```csharp
builder.Services.AddSingleton(
	builder.Configuration.GetRequiredSection(VehicleInformationSettings.SECTION_NAME)
		.Get<VehicleInformationSettings>()!
);
```

The binder doesn't enforce `required`: a missing section stops the app from starting, but a missing `Url` doesn't.

## Calling an External Service

Keep these jobs in separate methods:

| Job | Example | What it does |
|---|---|---|
| Ask once | `ActuallyLookupVehicleAsync` | Makes one request, and returns the answer. Throws an exception if there isn't one |
| Keep trying | `LookupVehicleAsync` | Timeouts, retries, waiting and logging. Returns a failed status when it gives up |
| Save it | `LookupAsync` | Loads the entity, applies the result, and saves, all in one place |
| Copy the reply | `UpdateFromVehicleReply` | Turns the service's names and values into ours |

- **`DoSomething` and `ActuallyDoSomething`.** A method called `ActuallyDoSomething` is the *actual* API call, HTTP call
  or whatever it is. It has no error handling, retries, logging or circuit breakers: if something goes wrong, it throws
  an exception. `DoSomething` wraps it in all of those. So `LookupVehicleAsync` calls `ActuallyLookupVehicleAsync`.
- Never put a `try`, a loop or a fallback in an `Actually...` method. Put it in the method that calls it.
- The name still fits when something else does the wrapping: `Retry` and `CircuitBreaker` in chapters 2 and 3, and
  NServiceBus in chapter 4.
- Chapter 1 has no retries, so there's nothing to wrap, and its method is just `GetVehicle`.
- The methods that ask **return** what they found. They don't change the entity they were given.
- When there's more than one way to have no answer, return a status and the reply as a tuple:
  `Task<(VehicleLookupStatus, VehicleReply?)>`. The caller takes it apart: `var (status, reply) = await ...`.
- "That isn't a valid registration number" is an answer, with a status of its own. It isn't an exception, and we don't
  try again.
- When there's only one way to have no answer, returning null is enough, as `GetVehicle` does in chapter 1.
- Name the service's response `reply`, and its type `SomethingReply`.

## Extension Classes

- Code that converts between a service's types and ours goes in an extension block, in a static class called
  `SomethingExtensions` after the type it extends, such as `Data/QuoteRequestExtensions.cs`. The entity doesn't know
  about any external service.
- `UpdateFromVehicleReply` changes an object that already exists, so the same method works whether the entity is new or
  came from the database: `var quoteRequest = new QuoteRequest(); quoteRequest.UpdateFromVehicleReply(reply);`.
- For that to work, an entity that's filled in a step at a time has no `required` properties. They're nullable, or a
  string that starts empty, from the first episode that uses it.
- When a handler takes several messages, register them all with one extension method, in a file next to the handler:
  `VehicleHandlerExtensions.AddVehicleMessageHandlers()`.

## Queues and Workers

- Wrap a `Channel<T>` in a small class named after what it's for, such as `VehicleLookupQueue`, with `Enqueue` and
  `Dequeue`. Other code never sees the channel. It's bounded, and it's registered as a singleton.
- A `BackgroundService` handles one message at a time. The demo assumes that the external service is one big program,
  so when one request is delayed, the others are too. Don't add parallelism to a worker unless Dylan asks.

## Files, Flow and Names

- One type per file, including small records and types that only tests use. For example, each `...Reply` record has its
  own file in `Models`. Some older files, such as the message files, still hold several: ask before splitting them.
- Return early, instead of putting the main path inside an `if`:

  ```csharp
  if (quoteRequest.VehicleLookupStatus != VehicleLookupStatus.Failed)
  	return RedirectToAction(nameof(Vehicle), new { id });
  ```

- A `QuoteRequest` is always called `quoteRequest`, never `request`, so that nobody confuses it with an HTTP request.
  That includes parameters, lambdas and views.
- When two other things could both be called `request`, say which, such as `lookupRequest`.
- "Lookup" is always one word in code, so never `LookUp`: `LookupVehicle`, `LookupAsync`, `VehicleLookupQueue`. In
  prose and log messages, the verb is still "look up".
- When we override a method or implement an interface, the parameters have the same names as in the base class or the
  interface, so that our code matches what an IDE generates. That includes our own interfaces, private classes and test
  fakes. A `BackgroundService` always has `ExecuteAsync(CancellationToken stoppingToken)`, and an `IMessageHandler<T>`
  has `HandleAsync(T message, CancellationToken cancel)`. In a handler, the
  lambda that we give to `Retry` calls its own token `token`. The compiler's CA1725 rule finds mistakes, but only in
  public types unless `api_surface` is `all`.
- In test names, write `Does_not`, not `Doesnt`.
- Remove `using` directives that nothing uses.

## Using a Pattern in Other Episodes

A pattern can go into an earlier episode only if everything it needs is already there. `VehicleLookupStatus` first
appears in 0201, so chapter 1 can't return it. Use the closest thing that fits the episode, and keep the same method
and file names where you can. If a later episode
needs a looser version of a class, use the looser version from the beginning, so readers don't write something and then
rewrite it.

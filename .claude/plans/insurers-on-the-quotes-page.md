# List every insurer on the quotes page from the start

The quotes page only shows insurers that have answered. It should list all of them at once, each with a spinner, which
is replaced by a quote, a refusal, an error, or "didn't answer in time".

- The web app only knows how many insurers there are. `Quotes:InsurersAsked` (3) becomes `Quotes:Insurers`, a list of
  names, and `QuoteRound.InsurersAsked` becomes a list too. Each round keeps its own copy, so an old round still makes
  sense if the settings change.
- `_QuoteList.cshtml` draws one row for each insurer in the round. Rows stay in the same order while we're waiting, so
  nothing moves under the customer's mouse. When the round is complete, the cheapest goes first, as before.
- The spinner is CSS, at the end of `site.scss`. It replaces the progress bar.
- No change to SignalR, `quotes.js`, the messages or the aggregator's rules. A late quote still replaces the timeout.
- In 0401 and 0402, the page's "N of our insurers didn't answer" line goes, because each row says so. The email keeps it.

Applies to 0203, 0204, 0205, 0301, 0401 and 0402. Tests: the quotes page in each state, in `JourneyTests`.

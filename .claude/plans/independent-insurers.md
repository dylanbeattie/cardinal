# Independent Insurers

## Context

Aardvark, Bullfrog and Capybara simulate three unrelated companies. They shared a pricing library,
`Cardinal.Insurers.Underwriting`, so each one translated its own request back into a common proposal. That
doesn't fit the workshop: Cardinal translates one request into three formats because the three companies have
nothing in common, and the code behind them shouldn't either. The only shared code is the Failure Simulator.

## Changes

- Delete `Cardinal.Insurers.Underwriting`, and remove it from the solution and every project reference.
- Each insurer gets its own model, pricing and quote storage, in its own terms and units:
  - Aardvark: `AardvarkRisk` (its codes, engine size in litres), `AardvarkRating` (pounds, multiplied
    rating factors), `AardvarkQuoteStore`.
  - Bullfrog: `BullfrogRisk` (its short codes), `BullfrogRater` (whole pence, additive risk points),
    `BullfrogLedger`.
  - Capybara: `CapybaraRisk` (licence held in months, values in minor units), `CapybaraPricing` (minor units,
    compounded loadings), `QuotationStore`.
- Keep every API, decline code, excess and validity rule as it is, so clients and the API tests don't change.
  Bullfrog's D01 (under 21) already covers drivers under 17, so Bullfrog loses `TOO_YOUNG`. Capybara's
  becomes `too_young`, like its other codes.
- Keep the rules from before: deterministic prices, comprehensive > TPFT > TPO, even at the minimum premium.
- Replace `UnderwriterTests` with one pricing test class per insurer.
- Update the handbook (`index.md` says the insurers share pricing), the home pages, and the sample premiums.

## Verification

Build; run all tests; recompute the sample premiums and update the docs; `bundle exec jekyll build`.

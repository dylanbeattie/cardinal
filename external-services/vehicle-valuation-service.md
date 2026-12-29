---
title: Vehicle Valuation Service
parent: External Services
nav_order: 3
---

# Vehicle Valuation Service

Takes a vehicle's make, model, year, fuel, engine size and mileage, and returns its estimated market value, with a
low-to-high range.

```
POST /v1/valuations
```

The code is in `code/src/Cardinal.VehicleValuationService`, and runs at `http://localhost:5237`. Its home page
(`/`) documents the API and how to make it fail; the failure dashboard is at `/failures`.

## Every Value Is Made Up

There's no real price data. The service makes up a price when new from the make's rough place in the market, the
engine size and the fuel, depreciates it by age, and adjusts it for mileage against an average of 7,500 miles a
year. Nothing is worth less than £500, and cars over 30 years old are classics.

- The same vehicle, with the same mileage, always gets the same value on the same day.
- The make, model, year and engine size are the ones the Vehicle Information Service returns, so Cardinal can pass
  them straight on. Mileage is optional.
- Electric cars and hybrids are worth a little more. Any fuel with "hybrid" in its name is a hybrid.
- Any make and model gets a value: there's no "not found". A missing or out-of-range field gets a
  `400 Bad Request` with a validation problem.

## Sample Valuation

| Vehicle                                       | Mileage | Value  | Range           |
| --------------------------------------------- | ------- | ------ | --------------- |
| `AB12CDE`: 2012 SEAT Ibiza, 1198cc petrol     | 85,000  | £2,125 | £1,875–£2,325   |

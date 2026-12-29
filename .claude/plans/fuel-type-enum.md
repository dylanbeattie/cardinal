# Make FuelType an enum

Three insurers each `switch` on fuel type strings such as `"Hybrid Electric (Clean)"`. A typo compiles, and sends the
wrong fuel to the insurer. `FuelType` becomes an enum: `Petrol`, `Diesel`, `Hybrid`, `Electric` and `Other`.

- `VehicleReply` keeps the string, because that's the Vehicle Information Service's format. We translate it once, where
  we read the reply: `HomeController` (0101, 0102), `VehicleLookupWorker` (0201), `LookUpVehicleHandler` (0202 on).
  Anything we don't recognise is `Other`, so a new fuel type at the supplier can't break a lookup.
- The enum starts in `Cardinal.WebApp/Data` and moves to `Cardinal.Messages` in 0202, when a message needs it.
- It has a `JsonStringEnumConverter` from the start, because we send it to the Vehicle Valuation Service. That service
  looks for `Electric`, or anything containing "hybrid", so most values don't change. "Electric Diesel" cars become
  `Hybrid`, so they're now valued as hybrids.
- The customer now sees "Hybrid" instead of "Hybrid Electric (Clean)", and "Other" for LPG and other rare fuels.
- Tests: the insurers' tests use the enum, and a new test covers the translation.
- Pages: 0102, 0201, 0202, 0203 and 0401 excerpts and prose, and the line counts in 0401, 0402 and the NServiceBus skill.

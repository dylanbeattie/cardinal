---
title: Vehicle Information Service
parent: External Services
nav_order: 2
---

# Vehicle Information Service

Takes a UK registration number and returns the vehicle's details and MOT history, in the same format as the
DVSA's MOT history API.

```
GET /v1/trade/vehicles/registration/{registration}
```

The code is in `code/src/Cardinal.VehicleInformationService`. Its home page (`/`) explains how to call the API and
how to make it fail; the failure dashboard is at `/failures`.

## Every Vehicle Is Made Up

The service holds no real vehicles. It checks that a registration is in a real UK format, then generates a vehicle
for it. The same registration always gives the same vehicle, on every machine, every time.

- The registration is normalised first: spaces removed and letters upper case, so `ab12 cde` is `AB12CDE`.
- A registration that isn't in any UK format gets a `400 Bad Request` with problem details saying why.
- A registration in a real format that no vehicle can have gets a `404 Not Found`, also with a reason. Its date is in
  the future, or was never used, or its first two letters aren't a real area code.
- Any other plate gets a vehicle. It's plausible, not verified.

The registration is validated against these formats:

| Format   | Example   | Years     | Year from the plate                                       |
| -------- | --------- | --------- | --------------------------------------------------------- |
| Current  | `AB12CDE` | 2001 on   | `12` is March 2012; `62` is September 2012                 |
| Prefix   | `M123ABC` | 1983–2001 | The first letter: `M` is August 1994 to July 1995          |
| Suffix   | `ABC123T` | 1963–1983 | The last letter: `T` is August 1978 to July 1979           |
| Dateless | `ABC1`    | any       | None, so the year is picked at random                      |

In the current format, the first two letters say where the car was registered. No area starts with `I`, `J`, `Q`, `T`,
`U` or `Z`, or has `I`, `Q` or `Z` second. Real personalised plates can start with `J`, `T` or `U`, but this service
doesn't know about those.

## Realistic, Not Real

The vehicles look real because they're drawn from the distributions in the real DVSA MOT data for 3.3 million
cars: which makes and models were registered in each year, their fuel types and engine sizes, colours, miles
driven per year, how often MOT tests fail at each age, and the defects they record.

- These distributions are in `Data/vehicle-weights.json`. They're counts only: any combination seen fewer than
  ten times is left out, and nothing in the file identifies a vehicle.
- The script that builds them is in `code/tools/vehicle-data`. The source data isn't in the repository.
- Only cars are included: no motorbikes, vans, pickups or lorries.
- `bodyType` and `transmission` aren't in the DVSA data. They're guessed from the model name, fuel and year.
- MOT history starts on the third anniversary of registration, with a retest after every failure. It starts
  no earlier than 2005, like the real records.

{: .talk }

Why generate vehicles instead of shipping a sample of real ones? A deterministic generator gives every
registration a vehicle, with no personal data to look after, and tests can rely on a known plate.

## Sample Plates

| Registration | Vehicle                                       |
| ------------ | --------------------------------------------- |
| `AB12CDE`    | 2012 SEAT Ibiza, 1198cc petrol, black          |
| `LK68XYZ`    | 2018 Honda HR-V, 1498cc petrol, grey           |
| `YD21ABC`    | 2021 Mercedes-Benz A, 1332cc petrol, grey      |
| `M123ABC`    | 1995 Volkswagen Polo, 1043cc petrol, blue      |
| `ABC123T`    | 1979 Vauxhall Carlton, 1998cc petrol, green    |
| `NOT-A-PLATE`| `400 Bad Request`                              |
| `AB49CDE`    | `404 Not Found`: not issued until March 2049   |
| `TB12CDE`    | `404 Not Found`: no area starts with `T`       |

{: .warning }

A change to the generator or to `vehicle-weights.json` changes the vehicle every plate gives. A test pins
`AB12CDE`, so a change like that is never made by accident: update this table when you make one on purpose.

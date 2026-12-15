"""
Builds the Vehicle Information Service's weight tables from the extract made by extract.py.

    python analyse.py <work folder> <output json>

The output holds only aggregate counts. Every combination it contains was seen at least MINIMUM times
in the real data, so no entry can point at an individual vehicle. It holds no registrations, test
numbers or free-text defects.
"""

import json
import os
import sys
from datetime import date

import duckdb

# cars.py sits next to this script (python -I leaves the script's folder off the path).
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cars import car_filter_sql  # noqa: E402

MINIMUM = 10
FIRST_YEAR = 1950

work, output = sys.argv[1], sys.argv[2]
con = duckdb.connect()
con.execute(f"create view vehicles as select * from '{work}/vehicles/*.parquet' where {car_filter_sql()}")
con.execute(f"""
	create view tests as
	select t.* from '{work}/tests/*.parquet' t semi join vehicles v using (vehicle)
""")


def rows(sql):
	result = con.execute(sql)
	names = [d[0] for d in result.description]
	return [dict(zip(names, row)) for row in result.fetchall()]


# How many vehicles of each make and model were registered in each year.
models = {}
for row in rows(f"""
	select make, model, year(registered) as year, count(*) as n
	from vehicles
	where make is not null and model is not null and year(registered) >= {FIRST_YEAR}
	group by all having count(*) >= {MINIMUM}
	order by make, model, year
"""):
	model = models.setdefault((row["make"], row["model"]), {"make": row["make"], "model": row["model"], "years": {}, "variants": []})
	model["years"][row["year"]] = row["n"]

# The fuel and engine size combinations for each model, and the years each was registered in
# (5th to 95th percentile, so a few odd records don't stretch the range).
for row in rows(f"""
	select make, model, fuel, engine_cc,
		count(*) as n,
		quantile_disc(year(registered), 0.05) as year_from,
		quantile_disc(year(registered), 0.95) as year_to
	from vehicles
	where make is not null and model is not null and fuel is not null and year(registered) >= {FIRST_YEAR}
		-- 43% of records have no engine size; only electric vehicles genuinely have none.
		and (engine_cc > 0 or fuel = 'Electric')
	group by all having count(*) >= {MINIMUM}
	order by make, model, n desc
"""):
	model = models.get((row["make"], row["model"]))
	if model is None:
		continue
	model["variants"].append({
		"fuel": row["fuel"], "engineCc": row["engine_cc"], "n": row["n"],
		"yearFrom": row["year_from"], "yearTo": row["year_to"]
	})

# Colours change with fashion, so they're weighted by registration year.
colours = {}
for row in rows(f"""
	select year(registered) as year, colour, count(*) as n
	from vehicles where colour is not null and year(registered) >= {FIRST_YEAR}
	group by all having count(*) >= {MINIMUM}
	order by year, n desc
"""):
	colours.setdefault(row["year"], {})[row["colour"]] = row["n"]

secondary_colours = {r["secondary_colour"]: r["n"] for r in rows(f"""
	select secondary_colour, count(*) as n from vehicles where secondary_colour is not null
	group by all having count(*) >= {MINIMUM} order by n desc
""")}

# Distributions are kept as the 0th to 99th percentiles, in steps of 1%. The maximum is left out on
# purpose: a few broken records (a car "manufactured" 100 years before it was registered) would
# otherwise stretch the top of every range.
PERCENTILES = [p / 100 for p in range(100)]

def quantiles_sql(expression, prefix = "p"):
	return ", ".join(f"quantile_cont({expression}, {p}) as {prefix}{i}" for i, p in enumerate(PERCENTILES))

# Days between manufacture and first registration, and between registration and first use (which
# differ for imported vehicles), as percentiles.
def percentiles(expression, where):
	return [round(x) for x in con.execute(f"select {quantiles_sql(expression)} from vehicles where {where}").fetchone()]

manufacture_to_registration = percentiles("registered - manufactured", "manufactured <= registered")
registration_to_first_use = percentiles("first_used - registered", "first_used >= registered")
first_used_missing = con.execute("select avg(case when first_used is null then 1 else 0 end) from vehicles").fetchone()[0]
engine_missing = con.execute("select avg(case when engine_cc is null then 1 else 0 end) from vehicles").fetchone()[0]

# MOT history: how a vehicle's annual mileage varies, by fuel, as percentiles of miles per year.
mileage = {}
for row in rows(f"""
	with readings as (
		select vehicle, max(odometer) as miles, max(completed) as last_test, any_value(first_used) as first_used
		from tests where odometer_result = 'READ' and odometer_unit = 'MI' and odometer > 0
		group by vehicle
	), rates as (
		select r.vehicle, v.fuel, r.miles / ((date_diff('day', coalesce(r.first_used, v.registered), r.last_test::date)) / 365.25) as per_year
		from readings r join vehicles v using (vehicle)
		where date_diff('day', coalesce(r.first_used, v.registered), r.last_test::date) > 365 * 3
	)
	select fuel, count(*) as n, {quantiles_sql("per_year")}
	from rates where per_year between 100 and 100000
	group by fuel having count(*) >= {MINIMUM}
"""):
	mileage[row["fuel"]] = [round(row[f"p{i}"]) for i in range(len(PERCENTILES))]

# How often a test fails, by the vehicle's age in years at the time.
fail_rates = {r["age"]: {"tests": r["n"], "failRate": round(r["fail_rate"], 4)} for r in rows(f"""
	select date_diff('year', v.registered, t.completed::date) as age, count(*) as n,
		avg(case when t.result = 'FAILED' then 1 else 0 end) as fail_rate
	from tests t join vehicles v using (vehicle)
	where t.result in ('PASSED', 'FAILED') and date_diff('year', v.registered, t.completed::date) between 3 and 60
	group by all having count(*) >= {MINIMUM}
	order by age
""")}

# How many defects of each kind a test has, by result.
defect_counts = {}
for row in rows(f"""
	-- A test with no defects list at all has null counts: that's no defects.
	select result, coalesce(advisories, 0) as advisories, coalesce(minors, 0) as minors,
		coalesce(majors, 0) as majors, coalesce(dangerous, 0) as dangerous, count(*) as n
	from tests where result in ('PASSED', 'FAILED')
	group by all having count(*) >= {MINIMUM}
	order by result, n desc
"""):
	defect_counts.setdefault(row["result"], []).append({k: row[k] for k in ("advisories", "minors", "majors", "dangerous", "n")})

odometer_results = {r["odometer_result"]: r["n"] for r in rows(f"""
	select odometer_result, count(*) as n from tests where odometer_result is not null
	group by all having count(*) >= {MINIMUM}
""")}

# Standard defect texts. Tester-entered free text ('USER ENTERED') is left out completely: it could
# say anything. A text must be common to be kept.
DEFECT_MINIMUM = 1000
defects = {}
for row in rows(f"""
	select type, dangerous, text, sum(n)::bigint as n
	from '{work}/defect-texts/*.parquet'
	where type in ('ADVISORY', 'MINOR', 'MAJOR', 'DANGEROUS', 'FAIL', 'PRS')
	group by all having sum(n) >= {DEFECT_MINIMUM}
	order by type, n desc
"""):
	defects.setdefault(row["type"], []).append({"text": row["text"], "dangerous": row["dangerous"], "n": row["n"]})

result = {
	"source": "Derived from the DVSA bulk MOT history data (light vehicles), 9 November 2026. Aggregate counts only.",
	"generated": date.today().isoformat(),
	"minimumCount": MINIMUM,
	"models": [m for m in models.values() if m["variants"]],
	"colours": colours,
	"secondaryColours": secondary_colours,
	"daysFromManufactureToRegistration": manufacture_to_registration,
	"daysFromRegistrationToFirstUse": registration_to_first_use,
	"firstUsedDateMissing": round(first_used_missing, 4),
	"engineSizeMissing": round(engine_missing, 4),
	"annualMileagePercentiles": mileage,
	"motFailRateByAge": fail_rates,
	"defectCounts": defect_counts,
	"odometerResults": odometer_results,
	"defects": defects
}

with open(output, "w", encoding="utf-8", newline="\n") as f:
	json.dump(result, f, ensure_ascii=False, separators=(",", ":"))
print(f"{len(result['models'])} models, {sum(len(m['variants']) for m in result['models'])} variants, "
	f"{sum(len(d) for d in defects.values())} defect texts -> {output}")

"""
Extracts the fields we need from the DVSA bulk MOT history data into Parquet, for fast analysis.

    python extract.py <folder of bulk-light-vehicle_*.json files> <work folder>

The work folder must be outside the repository: the extract is still derived row by row from real vehicles.
Registrations are never written out. Each vehicle gets a salted hash instead, so duplicates can be found
but the hash can't be matched against a known registration without the salt, which is random per run and
deleted when the run finishes. MOT test numbers and registration-at-test are dropped; defect texts are
counted, not kept per vehicle.

Each source file is read once, and written as its own batch of Parquet files, so memory stays bounded
and a run that's stopped picks up where it left off. Delete the work folder to start again from scratch.
"""

import glob
import os
import secrets
import sys
import time

import duckdb

source, work = sys.argv[1], sys.argv[2]
files = sorted(glob.glob(os.path.join(source, "*.json")))
if not files:
	sys.exit(f"No .json files in {source}")

for folder in ("vehicles", "tests", "defect-texts", "spill"):
	os.makedirs(os.path.join(work, folder), exist_ok=True)

# The salt must be the same for every batch in a run, so the same vehicle in two files still matches.
# It's kept in the work folder (outside the repo) until the run is complete, then deleted.
salt_file = os.path.join(work, "salt")
if not os.path.exists(salt_file):
	with open(salt_file, "w") as f:
		f.write(secrets.token_hex(16))
with open(salt_file) as f:
	salt = f.read().strip()

con = duckdb.connect()
con.execute("set memory_limit = '48GB'")
con.execute("set threads = 16")
con.execute("set preserve_insertion_order = false")
spill = os.path.join(work, "spill").replace("\\", "/")
con.execute(f"set temp_directory = '{spill}'")

COLUMNS = """{
	registration: 'varchar', firstUsedDate: 'varchar', registrationDate: 'varchar',
	manufactureDate: 'varchar', primaryColour: 'varchar', secondaryColour: 'varchar',
	engineSize: 'varchar', model: 'varchar', make: 'varchar', fuelType: 'varchar',
	modification: 'varchar',
	motTests: 'struct(completedDate varchar, testResult varchar, odometerValue varchar,
		odometerUnit varchar, odometerResultType varchar,
		defects struct(dangerous boolean, text varchar, type varchar)[])[]'
}"""

for number, path in enumerate(files, 1):
	name = os.path.splitext(os.path.basename(path))[0]
	outputs = [os.path.join(work, folder, f"{name}.parquet").replace("\\", "/") for folder in ("vehicles", "tests", "defect-texts")]
	if all(os.path.exists(o) for o in outputs):
		print(f"[{number}/{len(files)}] {name}: already done", flush=True)
		continue

	started = time.time()
	vehicles, tests, defect_texts = outputs

	# Read the file once, replacing the registration with its hash straight away.
	con.execute(f"""
		create or replace temp table batch as
		select
			md5('{salt}' || upper(replace(registration, ' ', ''))) as vehicle,
			* exclude (registration)
		from read_json('{path.replace(chr(92), "/")}', format = 'newline_delimited',
			maximum_object_size = 67108864, columns = {COLUMNS})
	""")

	con.execute(f"""
		copy (
			select
				vehicle,
				upper(trim(make)) as make, upper(trim(model)) as model, fuelType as fuel,
				try_cast(engineSize as integer) as engine_cc, primaryColour as colour, secondaryColour as secondary_colour,
				try_cast(firstUsedDate as date) as first_used, try_cast(registrationDate as date) as registered,
				try_cast(manufactureDate as date) as manufactured, modification,
				len(motTests) as test_count
			from batch
		) to '{vehicles}.tmp' (format parquet)
	""")

	con.execute(f"""
		copy (
			select
				vehicle,
				try_cast(firstUsedDate as date) as first_used,
				try_cast(t.completedDate as timestamp) as completed, t.testResult as result,
				try_cast(t.odometerValue as bigint) as odometer, t.odometerUnit as odometer_unit,
				t.odometerResultType as odometer_result,
				len(list_filter(t.defects, lambda d: d.type = 'ADVISORY')) as advisories,
				len(list_filter(t.defects, lambda d: d.type = 'MINOR')) as minors,
				len(list_filter(t.defects, lambda d: d.type in ('MAJOR', 'FAIL', 'PRS'))) as majors,
				len(list_filter(t.defects, lambda d: d.dangerous)) as dangerous,
				len(t.defects) as defects
			from batch, unnest(motTests) as m(t)
		) to '{tests}.tmp' (format parquet)
	""")

	con.execute(f"""
		copy (
			select d.type, d.dangerous, d.text, count(*) as n
			from batch, unnest(motTests) as m(t), unnest(t.defects) as x(d)
			group by all
		) to '{defect_texts}.tmp' (format parquet)
	""")

	con.execute("drop table batch")
	# Only mark the batch done once all three of its files are complete.
	for output in outputs:
		os.replace(output + ".tmp", output)
	print(f"[{number}/{len(files)}] {name}: {time.time() - started:.0f}s", flush=True)

os.remove(salt_file)
print("Done. The salt has been deleted, so the hashes can't be linked back to registrations.")

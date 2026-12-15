"""
Which records are cars. The DVSA "light vehicle" data also has motorbikes, mopeds, vans, pickups,
lorries, buses, tractors and plant, and nothing that says which is which, so:

- the make must be on an allow-list of car makes (anything else, from Yamaha to JCB, is out);
- the model must be known, and its engine (if it has one) at least 600cc, which drops mopeds and
  most small motorbikes;
- motorbike models from makes that also build cars (Honda, BMW, Suzuki, Triumph) are dropped by name;
- vans and pickups are dropped by model name.
"""

CAR_MAKES = [
	"ABARTH", "AC (ELECTRIC)", "ALFA ROMEO", "ALPINE", "ASTON MARTIN", "AUDI", "AUSTIN", "AUSTIN HEALEY",
	"AUSTIN MORRIS", "AUSTIN-MORRIS", "BENTLEY", "BMW", "BRISTOL", "BUICK", "BYD", "CADILLAC", "CATERHAM",
	"CHEVROLET", "CHRYSLER", "CHRYSLER-JEEP", "CITROEN", "COLT", "CUPRA", "DACIA", "DAEWOO", "DAIHATSU",
	"DAIMLER", "DATSUN", "DS", "FERRARI", "FIAT", "FORD", "FSO CARS", "GENESIS", "HILLMAN", "HONDA",
	"HUMBER", "HYUNDAI", "INEOS", "INFINITI", "JAECOO", "JAGUAR", "JEEP", "JENSEN", "KGM", "KIA", "LADA",
	"LAMBORGHINI", "LANCIA", "LAND ROVER", "LEAPMOTOR", "LEXUS", "LEYLAND CARS", "LOTUS", "MASERATI",
	"MAZDA", "MCLAREN", "MERCEDES", "MERCEDES-BENZ", "MG", "MINI", "MITSUBISHI", "MORGAN", "MORRIS", "NISSAN",
	"OMODA", "OPEL", "PERODUA", "PEUGEOT", "POLESTAR", "POLSKI-FIAT", "PORSCHE", "PROTON", "RELIANT",
	"RENAULT", "RILEY", "ROLLS ROYCE", "ROVER", "SAAB", "SEAT", "SIMCA", "SINGER", "SKODA", "SMART",
	"SMART (MCC)", "SSANGYONG", "SUBARU", "SUNBEAM", "SUZUKI", "TALBOT", "TATA", "TESLA", "TOYOTA",
	"TRIUMPH", "TVR", "VANDEN PLAS", "VAUXHALL", "VOLKSWAGEN", "VOLVO", "WARTBURG", "WESTFIELD", "WOLSELEY",
	"ZASTAVA",
]

# Regular expressions on the model name, for makes that build motorbikes as well as cars.
MOTORBIKES = {
	"HONDA": r"^(SLR|FX|FIREBLADE|ADV|CB|CBR|CBF|CBX|VFR|VTR|VT|CRF|CR |NC|NS|NSC|NSS|NT|CG|C ?\d|GL|GLR|ST|XL|XR|XLV|SH|PCX|ANF|FES|FJS|WW|SA|ND|NE|NX|CN|SFX|SXR|VF|VTX|MSX|FMX|X-ADV|FORZA|DEAUVILLE|TRANSALP|AFRICA TWIN|HORNET|INNOVA|VISION|LEAD|SKY|DYLAN|PANTHEON|SILVER WING)",
	"BMW": r"^(R ?\d|K ?\d|F ?\d|G ?\d|S ?1000|C ?\d|HP\d|R SERIES|K SERIES|F SERIES|G SERIES|S SERIES|C SERIES|R NINE)",
	"SUZUKI": r"^(RF|SFV|XF|GS|GSX|GSF|GN|GZ|SV|DL|VS|VL|VZ|VX|RM|RMZ|RV|AN|AY|UH|UX|DR|TS|RG|GT|TR|FR|FX|FZ|AP|AH|CS|ADDRESS|BURGMAN|BANDIT|HAYABUSA|INTRUDER|MARAUDER|V-STROM|KATANA)",
	"TRIUMPH": r"^(S$|T ?\d|BONNEVILLE|TIGER|DAYTONA|SPRINT|SPEED|TRIDENT|THUNDERBIRD|STREET|TROPHY|ROCKET|SCRAMBLER|THRUXTON|AMERICA|LEGEND|ADVENTURER|TT600|EXPLORER|TRIDENT|T1\d\d|T5\d\d|SPEEDMASTER|TRAMPER|TR25|TR6R|T100|T120|T140|T150|T160)",
}

# Vans, pickups and other commercial vehicles, by the start of the model name.
COMMERCIAL = r"^(TRANSIT|COURIER|RANGER|ESCORT VAN|FIESTA VAN|P100|SPRINTER|VITO|CITAN|VARIO|\d{3} ?D\b|VIVARO|MOVANO|COMBO|ASTRAVAN|CORSAVAN|MIDI|RASCAL|BRAVA VAN|ARENA|TRANSPORTER|CRAFTER|CADDY|LT\b|AMAROK|TARO|PARTNER|BOXER|EXPERT|BIPPER|J5|J9|TRAFIC|KANGOO|MASTER|EXTRA|EXPRESS|RELAY|DISPATCH|NEMO|C ?15|C25|C35|DUCATO|DOBLO|SCUDO|FIORINO|TALENTO|NV\d|CABSTAR|PRIMASTAR|INTERSTAR|VANETTE|NAVARA|D21|URVAN|E-NV|HI-?ACE|HILUX|PROACE|DYNA|LITEACE|TOWNACE|CARRY|SUPER ?CARRY|TX SUPER|ACTY|SK410|L200|L300|L400|CANTER|SHOGUN SPORT|D-MAX|RODEO|PICK ?UP|PICKUP|HD\d|H-?1|H100|PORTER|PREGIO|K2500|BONGO|E2000|E1800|DAILY|DEFENDER 110 (HARD TOP|PICK)|FREIGHT|SHERPA|DAF|LDV|CONVOY|MAXUS)"


def car_filter_sql():
	makes = ", ".join(f"'{make}'" for make in CAR_MAKES)
	conditions = [
		f"make in ({makes})",
		"model is not null and trim(model) <> '' and model <> 'UNKNOWN'",
		# Electric cars have no engine size (or 0); most old records have none at all.
		"(engine_cc is null or engine_cc >= 600 or fuel = 'Electric')",
		*(f"not (make = '{make}' and regexp_matches(model, '{pattern}'))" for make, pattern in MOTORBIKES.items()),
		f"not regexp_matches(model, '{COMMERCIAL}')",
	]
	# A record with no make or model gives NULL, not false: count it as not a car.
	return "coalesce(" + "\n\t\tand ".join(f"({condition})" for condition in conditions) + ", false)"

using System.Globalization;
using System.Xml.Linq;
using Cardinal.Messages;

namespace Cardinal.Insurers.Bullfrog;

static class QuoteRequestExtensions {

	extension(CarDetails car) {
		public XElement ToBullfrogXml() => new XElement("Vehicle",
			new XElement("RegNo", car.Registration),
			new XElement("Make", car.Make),
			new XElement("Model", car.Model),
			new XElement("Year", car.YearOfManufacture),
			new XElement("CC", car.EngineSizeInCc ?? 0),
			new XElement("Fuel", car.FuelType switch {
				FuelType.Petrol => "P",
				FuelType.Diesel => "D",
				FuelType.Electric => "E",
				FuelType.Hybrid => "H",
				_ => "O"
			}),
			new XElement("Value", car.Value)
		);
	}

	extension(DriverDetails driver) {
		public XElement[] ToBullfrogXmlElements() => [
			new("Title", driver.Title),
			new("Forename", driver.FirstName),
			new("Surname", driver.LastName),
			new(
				"DateOfBirth",
				driver.DateOfBirth.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
			),
			new("LicenceCode", driver.LicenceType switch {
				LicenceType.FullUk => "F",
				LicenceType.FullUkAutomatic => "A",
				LicenceType.ProvisionalUk => "P",
				LicenceType.FullEu => "E",
				LicenceType.FullEuropean => "X",
				_ => "I"
			}),
			new("LicenceYears", driver.LicenceYears)
		];
	}

	extension(QuoteRequested message) {
		public XElement ToBullfrogXml() {
			var proposerXmlElement = new XElement("Proposer",
				message.Driver.ToBullfrogXmlElements(),
				new XElement("NCD", message.Cover.NoClaimsYears)
			);
			var vehicleXmlElement = message.Car.ToBullfrogXml();
			var coverXmlElement = new XElement("Cover",
				new XAttribute("Code", message.Cover.CoverType switch {
					CoverType.Comprehensive => "C",
					CoverType.ThirdPartyFireAndTheft => "TPFT",
					_ => "TPO"
				}),
				new XAttribute(
					"StartDate",
					message.Cover.StartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
				)
			);
			var xml = new XElement("QuoteRequest",
				proposerXmlElement,
				vehicleXmlElement,
				coverXmlElement
			);
			return xml;
		}
	}
}

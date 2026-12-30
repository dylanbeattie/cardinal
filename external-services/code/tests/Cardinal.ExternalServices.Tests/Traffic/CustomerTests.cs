using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Cardinal.TrafficSimulator;
using Cardinal.VehicleInformationService.Registrations;

namespace Cardinal.ExternalServices.Tests.Traffic;

public class CustomerTests {
	private static IHtmlFormElement ParseForm(string fields)
		=> new HtmlParser().ParseDocument($"<form>{fields}</form>").Forms[0];

	[Fact]
	public void Every_registration_number_is_one_that_the_vehicle_service_accepts() {
		var random = new Random(1);
		for (var i = 0; i < 1000; i++) {
			var registration = new Customer(random).Registration;
			RegistrationNumber.TryParse(registration, ServiceHost.Today, out _, out var problem)
				.ShouldBeTrue(problem?.Detail);
		}
	}

	[Fact]
	public void Hidden_fields_keep_their_values() {
		var form = ParseForm("""<input type="hidden" name="RoundId" value="123" />""");
		new Customer(new(1)).FillIn(form, new(1))["RoundId"].ShouldBe("123");
	}

	[Theory]
	[InlineData("7500", "7500")]
	[InlineData("", null)]
	public void The_suggested_value_is_fine_if_there_is_one(string suggested, string? expected) {
		var form = ParseForm($"""<input name="Value" value="{suggested}" />""");
		var value = new Customer(new(1)).FillIn(form, new(1))["Value"];
		if (expected is null) Int32.Parse(value).ShouldBeGreaterThan(0);
		else value.ShouldBe(expected);
	}

	[Fact]
	public void Nobody_chooses_the_empty_option() {
		var form = ParseForm("""
			<select name="Title"><option value="">Choose</option><option>Dr</option></select>
			""");
		for (var seed = 0; seed < 50; seed++)
			new Customer(new(seed)).FillIn(form, new(seed))["Title"].ShouldBe("Dr");
	}

	[Fact]
	public void Nobody_could_drive_before_they_were_17() {
		var form = ParseForm("""<input name="DateOfBirth" /><input name="LicenceYears" />""");
		for (var seed = 0; seed < 1000; seed++) {
			var answers = new Customer(new(seed)).FillIn(form, new(seed));
			var birthday = DateTime.Parse(answers["DateOfBirth"]);
			var licensed = DateTime.Today.AddYears(-Int32.Parse(answers["LicenceYears"]));
			licensed.ShouldBeGreaterThanOrEqualTo(birthday.AddYears(17));
		}
	}
}
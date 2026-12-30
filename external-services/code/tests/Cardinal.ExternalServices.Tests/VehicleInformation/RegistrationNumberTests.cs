using Cardinal.VehicleInformationService.Registrations;

namespace Cardinal.ExternalServices.Tests.VehicleInformation;

public class RegistrationNumberTests {
	private static readonly DateOnly today = new(2026, 12, 15);

	private static RegistrationNumber ParseRegistration(string input) {
		RegistrationNumber.TryParse(input, today, out var registration, out var problem).ShouldBeTrue(problem?.Detail);
		return registration;
	}

	private static RegistrationProblem Problem(string input) {
		RegistrationNumber.TryParse(input, today, out _, out var problem).ShouldBeFalse();
		return problem;
	}

	[Theory]
	[InlineData("AB12CDE", "AB12 CDE", RegistrationFormat.Current)]
	[InlineData("ab12 cde", "AB12 CDE", RegistrationFormat.Current)]
	[InlineData(" A B 1 2 C D E ", "AB12 CDE", RegistrationFormat.Current)]
	[InlineData("A123BCD", "A123 BCD", RegistrationFormat.Prefix)]
	[InlineData("P7ABC", "P7 ABC", RegistrationFormat.Prefix)]
	[InlineData("ABC123D", "ABC 123D", RegistrationFormat.Suffix)]
	[InlineData("XYZ9K", "XYZ 9K", RegistrationFormat.Suffix)]
	[InlineData("ABC1234", "ABC 1234", RegistrationFormat.Dateless)]
	[InlineData("1234AB", "1234 AB", RegistrationFormat.Dateless)]
	[InlineData("A1", "A 1", RegistrationFormat.Dateless)]
	public void Plausible_plates_are_normalised(string input, string display, RegistrationFormat format) {
		var registration = ParseRegistration(input);
		registration.Display.ShouldBe(display);
		registration.Value.ShouldBe(display.Replace(" ", ""));
		registration.Format.ShouldBe(format);
	}

	[Theory]
	[InlineData("AB02CDE", "2002-03-01", "2002-08-31")]
	[InlineData("AB51CDE", "2001-09-01", "2002-02-28")]
	[InlineData("AB12CDE", "2012-03-01", "2012-08-31")]
	[InlineData("AB62CDE", "2012-09-01", "2013-02-28")]
	[InlineData("AB76CDE", "2026-09-01", "2027-02-28")]
	public void The_age_identifier_gives_the_issue_period(string input, string from, string to) {
		(ParseRegistration(input).IssuePeriod).ShouldBe((DateOnly.Parse(from), DateOnly.Parse(to)));
	}

	[Theory]
	[InlineData("A123BCD", "1983-08-01", "1984-07-31")]
	[InlineData("S123BCD", "1998-08-01", "1999-02-28")]
	[InlineData("T123BCD", "1999-03-01", "1999-08-31")]
	[InlineData("Y123BCD", "2001-03-01", "2001-08-31")]
	[InlineData("ABC123A", "1963-01-01", "1963-12-31")]
	[InlineData("ABC123E", "1967-01-01", "1967-07-31")]
	[InlineData("ABC123F", "1967-08-01", "1968-07-31")]
	[InlineData("ABC123Y", "1982-08-01", "1983-07-31")]
	public void The_year_letter_gives_the_issue_period(string input, string from, string to) {
		(ParseRegistration(input).IssuePeriod).ShouldBe((DateOnly.Parse(from), DateOnly.Parse(to)));
	}

	[Fact]
	public void Dateless_plates_have_no_issue_period() {
		(ParseRegistration("ABC1234").IssuePeriod).ShouldBeNull();
	}

	[Theory]
	[InlineData("", "required")]
	[InlineData("   ", "required")]
	[InlineData("AB12CDEF", "at most seven")]
	[InlineData("AB1-CDE", "only letters and digits")]
	[InlineData("ABCD", "isn't in any UK registration number format")]
	[InlineData("12345", "isn't in any UK registration number format")]
	[InlineData("AB12CDI", "isn't in any UK registration number format")] // I is never a random letter
	[InlineData("AB12QDE", "isn't in any UK registration number format")] // and nor is Q
	public void Plates_in_no_uk_format_are_invalid(string input, string reason) {
		var problem = Problem(input);
		problem.IsValidFormat.ShouldBeFalse();
		problem.Detail.ShouldContain(reason);
	}

	[Theory]
	[InlineData("AB27CDE", "won't be issued until March 2027")]
	[InlineData("AB77CDE", "won't be issued until September 2027")]
	[InlineData("AB01CDE", "never issued")]
	[InlineData("AB50CDE", "never issued")]
	[InlineData("AB00CDE", "never issued")]
	[InlineData("I123ABC", "I was never a year letter")]
	[InlineData("ABC123I", "I was never a year letter")]
	[InlineData("ABC123Z", "Z was never a year letter")]
	[InlineData("IB12CDE", "no area with the code IB")]
	[InlineData("JB12CDE", "no area with the code JB")]
	[InlineData("QB12CDE", "no area with the code QB")]
	[InlineData("TB12CDE", "no area with the code TB")]
	[InlineData("UB12CDE", "no area with the code UB")]
	[InlineData("ZB12CDE", "no area with the code ZB")]
	[InlineData("AI12CDE", "no area with the code AI")]
	[InlineData("AQ12CDE", "no area with the code AQ")]
	[InlineData("AZ12CDE", "no area with the code AZ")]
	public void Plates_that_were_never_issued_have_a_valid_format(string input, string reason) {
		var problem = Problem(input);
		problem.IsValidFormat.ShouldBeTrue();
		problem.Detail.ShouldContain(reason);
	}
}

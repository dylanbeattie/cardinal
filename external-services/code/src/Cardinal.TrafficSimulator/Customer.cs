using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace Cardinal.TrafficSimulator;

/// <summary>Somebody who doesn't exist, and their answers to our questions.</summary>
public class Customer {
	// The letters that can be anywhere in a current registration number.
	private const string LETTERS = "ABCDEFGHJKLMNOPRSTUVWXY";

	// The letters that an area code can start with.
	private const string AREAS = "ABCDEFGHKLMNOPRSVWXY";

	private static readonly string[] firstNames = [
		"Alex", "Bola", "Charlie", "Devi", "Elena", "Finn", "Grace", "Hassan", "Isla", "Jo"
	];

	private static readonly string[] lastNames = [
		"Archer", "Begum", "Clarke", "Davies", "Evans", "Fox", "Green", "Hughes", "Khan", "Smith"
	];

	private readonly Dictionary<string, string> answers;

	public string Registration => answers["Registration"];

	public Customer(Random random) {
		var firstName = random.GetItems(firstNames, 1)[0];
		var lastName = random.GetItems(lastNames, 1)[0];
		var age = random.Next(18, 80);
		var birthday = DateTime.Today.AddYears(-age).AddDays(-random.Next(1, 365));
		var number = random.Next(100_000_000);
		answers = new() {
			["Registration"] = MakeRegistration(random),
			["EmailAddress"] = $"{firstName}.{lastName}.{number}@example.com".ToLowerInvariant(),
			["Value"] = $"{random.Next(5, 300) * 100}",
			["FirstName"] = firstName,
			["LastName"] = lastName,
			["DateOfBirth"] = $"{birthday:yyyy-MM-dd}",
			// Nobody can drive before they're 17, and the form stops at 25 years.
			["LicenceYears"] = $"{random.Next(Math.Min(25, age - 17) + 1)}",
			["StartDate"] = $"{DateTime.Today.AddDays(random.Next(1, 30)):yyyy-MM-dd}"
		};
	}

	/// <summary>
	/// Fills in a form. Anything we don't recognise keeps the value it already has, which is how we
	/// send back the antiforgery token.
	/// </summary>
	public Dictionary<string, string> FillIn(IHtmlFormElement form, Random random) {
		var values = new Dictionary<string, string>();
		foreach (var input in form.QuerySelectorAll<IHtmlInputElement>("input[name]")) {
			var name = input.Name!;
			var suggested = name == "Value" && input.Value != "";
			values[name] = suggested ? input.Value : answers.GetValueOrDefault(name, input.Value);
		}
		foreach (var select in form.QuerySelectorAll<IHtmlSelectElement>("select[name]")) {
			values[select.Name!] = answers.GetValueOrDefault(select.Name!) ?? Choose(select, random);
		}
		return values;
	}

	private static string Choose(IHtmlSelectElement select, Random random) {
		var choices = select.Options
			.Select(option => option.Value)
			.Where(value => value != "")
			.ToArray();
		// Most people have a full UK licence, which is first. Insurers turn down some of the others.
		if (select.Name == "LicenceType" && random.Next(100) < 90) return choices[0];
		return random.GetItems(choices, 1)[0];
	}

	private static string MakeRegistration(Random random) {
		var area = random.GetString(AREAS, 1) + random.GetString(LETTERS, 1);
		// 60 means September 2010, and 74 means September 2024.
		var age = random.Next(60, 75);
		return $"{area}{age}{random.GetString(LETTERS, 3)}";
	}
}
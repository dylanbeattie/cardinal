using AngleSharp.Html.Dom;

namespace Cardinal.TrafficSimulator;

/// <summary>A page that a customer is looking at.</summary>
public class Page(Uri url, IHtmlDocument document) {
	public Uri Url => url;

	public IHtmlDocument Document => document;

	public string Heading => document.QuerySelector("h1")?.TextContent.Trim() ?? "";

	/// <summary>
	/// The step this page belongs to, from what's on it. Null means that we don't know this page.
	/// </summary>
	public Step? Step => this switch {
		_ when Has("[name=Registration]") => TrafficSimulator.Step.Home,
		_ when Has("[data-status-url$='/status'], form[action$='/lookup' i]")
			=> TrafficSimulator.Step.FindingCar,
		_ when Has("[data-status-url$='/valuation'], [name=Value]") => TrafficSimulator.Step.Value,
		_ when Has("[name=DateOfBirth]") => TrafficSimulator.Step.Driver,
		_ when Has("[name=CoverType]") => TrafficSimulator.Step.Cover,
		_ when Has("[name=EmailAddress]") => TrafficSimulator.Step.Car,
		_ when Has("table.quotes") => TrafficSimulator.Step.Quotes,
		_ when Has("button[name=action][value=confirm]") => TrafficSimulator.Step.Payment,
		_ when Has("[data-state-url]") => TrafficSimulator.Step.Policy,
		_ when Heading is "You're insured!" or "You're not insured" or "You haven't paid"
			=> TrafficSimulator.Step.Policy,
		_ => null
	};

	public IHtmlFormElement? FindForm(string selector)
		=> document.QuerySelector(selector)?.Closest("form") as IHtmlFormElement;

	/// <summary>What the page says is wrong with the form we sent.</summary>
	public string ValidationErrors => String.Join(
		" ",
		document.QuerySelectorAll(".field-validation-error").Select(error => error.TextContent.Trim())
	);

	private bool Has(string selector) => document.QuerySelector(selector) is not null;
}
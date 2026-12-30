using System.Globalization;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace Cardinal.TrafficSimulator;

/// <summary>One insurer's row in the table of quotes. There's a form if we can buy it.</summary>
public record QuoteRow(string Insurer, QuoteResult Result, decimal? Price, IHtmlFormElement? Form) {
	public static List<QuoteRow> ReadAll(IParentNode page)
		=> page.QuerySelectorAll("table.quotes tbody tr").Select(Read).ToList();

	private static QuoteRow Read(IElement row) {
		var insurer = row.QuerySelector("th")!.TextContent.Trim();
		var form = row.QuerySelector<IHtmlFormElement>("form");
		var price = row.QuerySelector("strong")?.TextContent.Trim().TrimStart('£');
		if (price is not null) return new(
			insurer,
			QuoteResult.Quoted,
			Decimal.Parse(price, CultureInfo.InvariantCulture),
			form
		);
		var result = row.TextContent switch {
			var text when text.Contains("No quote") => QuoteResult.Declined,
			var text when text.Contains("in time") => QuoteResult.TooLate,
			_ => QuoteResult.Failed
		};
		return new(insurer, result, null, null);
	}
}
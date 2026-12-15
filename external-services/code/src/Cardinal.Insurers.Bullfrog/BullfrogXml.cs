using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Cardinal.Insurers.Bullfrog;

/// <summary>Reading and writing Bullfrog's XML.</summary>
public static class BullfrogXml {
	public const string CONTENT_TYPE = "application/xml";

	/// <summary>Reads the request body as XML, or returns null if it isn't XML.</summary>
	public static async Task<XElement?> ReadAsync(HttpRequest request) {
		try {
			var settings = new XmlReaderSettings { Async = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
			using var reader = XmlReader.Create(request.Body, settings);
			var document = await XDocument.LoadAsync(reader, LoadOptions.None, request.HttpContext.RequestAborted);
			return document.Root;
		} catch (XmlException) {
			return null;
		}
	}

	public static IResult Xml(XElement element, int statusCode = StatusCodes.Status200OK, string? location = null)
		=> new XmlResult(new XDocument(new XDeclaration("1.0", "utf-8", null), element), statusCode, location);

	public static IResult Error(string code, string message, int statusCode = StatusCodes.Status200OK)
		=> Xml(new XElement("Response", new XAttribute("Status", "ERROR"), new XElement("Error", new XAttribute("Code", code), message)), statusCode);

	public static string Date(DateOnly date) => date.ToString(BullfrogCodes.DATE_FORMAT, CultureInfo.InvariantCulture);

	public static long Pence(decimal pounds) => (long) Math.Round(pounds * 100);

	private sealed class XmlResult(XDocument document, int statusCode, string? location) : IResult {
		public async Task ExecuteAsync(HttpContext context) {
			context.Response.StatusCode = statusCode;
			context.Response.ContentType = $"{CONTENT_TYPE}; charset=utf-8";
			if (location is not null) context.Response.Headers.Location = location;
			// No byte order mark: it's not needed in UTF-8, and it trips up clients that don't expect it.
			var settings = new XmlWriterSettings { Async = true, Indent = true, Encoding = new UTF8Encoding(false) };
			await using var writer = XmlWriter.Create(context.Response.Body, settings);
			await document.SaveAsync(writer, context.RequestAborted);
		}
	}
}

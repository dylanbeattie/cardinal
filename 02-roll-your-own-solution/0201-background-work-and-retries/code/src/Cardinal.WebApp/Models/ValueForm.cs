using System.ComponentModel.DataAnnotations;
using Cardinal.WebApp.Data;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Cardinal.WebApp.Models;

public class ValueForm {
	[Display(Name = "Your car's value, in pounds")]
	[Required(ErrorMessage = "Enter your car's value.")]
	[Range(1, 1_000_000, ErrorMessage = "Enter a value from £1 to £1,000,000.")]
	public int? Value { get; set; }

	/// <summary>The car to show on the page. Never read from the form.</summary>
	[BindNever]
	public QuoteRequest? Vehicle { get; set; }
}
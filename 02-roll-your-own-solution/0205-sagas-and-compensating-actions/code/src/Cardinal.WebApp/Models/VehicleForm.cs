using System.ComponentModel.DataAnnotations;
using Cardinal.WebApp.Data;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Cardinal.WebApp.Models;

public class VehicleForm {
	[Display(Name = "Email address")]
	[Required(ErrorMessage = "Enter your email address.")]
	[EmailAddress(ErrorMessage = "That doesn't look like an email address.")]
	[StringLength(254, ErrorMessage = "That's too long to be an email address.")]
	public string? EmailAddress { get; set; }

	/// <summary>The car to show on the page. Never read from the form.</summary>
	[BindNever]
	public QuoteRequest? Vehicle { get; set; }
}
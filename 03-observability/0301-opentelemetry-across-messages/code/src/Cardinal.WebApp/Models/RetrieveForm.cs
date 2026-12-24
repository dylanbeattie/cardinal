using System.ComponentModel.DataAnnotations;

namespace Cardinal.WebApp.Models;

public class RetrieveForm {
	[Display(Name = "Email address")]
	[Required(ErrorMessage = "Enter your email address.")]
	[EmailAddress(ErrorMessage = "That doesn't look like an email address.")]
	[StringLength(254, ErrorMessage = "That's too long to be an email address.")]
	public string? EmailAddress { get; set; }
}
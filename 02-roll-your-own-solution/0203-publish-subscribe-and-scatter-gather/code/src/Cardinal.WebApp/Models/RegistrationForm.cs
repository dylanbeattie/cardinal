using System.ComponentModel.DataAnnotations;

namespace Cardinal.WebApp.Models;

public class RegistrationForm {
	[Display(Name = "Registration number")]
	[Required(ErrorMessage = "Enter your car's registration number.")]
	[StringLength(10, ErrorMessage = "That's too long to be a registration number.")]
	[RegularExpression("[A-Za-z0-9 ]+", ErrorMessage = "Use only letters, numbers and spaces.")]
	public string? Registration { get; set; }
}
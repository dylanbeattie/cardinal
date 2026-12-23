using System.ComponentModel.DataAnnotations;
using Cardinal.Messages;
using Cardinal.WebApp.Data;

namespace Cardinal.WebApp.Models;

public class DriverForm {
	[Required(ErrorMessage = "Choose your title.")]
	[StringLength(10, ErrorMessage = "Choose your title from the list.")]
	public string? Title { get; set; }

	[Display(Name = "First name")]
	[Required(ErrorMessage = "Enter your first name.")]
	[StringLength(100, ErrorMessage = "Your first name can't be more than 100 characters.")]
	public string? FirstName { get; set; }

	[Display(Name = "Last name")]
	[Required(ErrorMessage = "Enter your last name.")]
	[StringLength(100, ErrorMessage = "Your last name can't be more than 100 characters.")]
	public string? LastName { get; set; }

	[Display(Name = "Date of birth")]
	[DataType(DataType.Date)]
	[Required(ErrorMessage = "Enter your date of birth.")]
	public DateOnly? DateOfBirth { get; set; }

	[Display(Name = "Type of driving licence")]
	[Required(ErrorMessage = "Choose your type of driving licence.")]
	public LicenceType? LicenceType { get; set; }

	[Display(Name = "How long have you held this licence?")]
	[Required(ErrorMessage = "Choose how long you've held your licence.")]
	[Range(0, 25)]
	public int? LicenceYears { get; set; }
}
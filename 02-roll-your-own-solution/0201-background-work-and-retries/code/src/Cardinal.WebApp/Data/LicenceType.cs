using System.ComponentModel.DataAnnotations;

namespace Cardinal.WebApp.Data;

public enum LicenceType {
	[Display(Name = "Full UK")]
	FullUk,

	[Display(Name = "Full UK (automatic only)")]
	FullUkAutomatic,

	[Display(Name = "Provisional UK")]
	ProvisionalUk,

	[Display(Name = "Full EU")]
	FullEu,

	[Display(Name = "Full European")]
	FullEuropean,

	[Display(Name = "Full International")]
	FullInternational
}
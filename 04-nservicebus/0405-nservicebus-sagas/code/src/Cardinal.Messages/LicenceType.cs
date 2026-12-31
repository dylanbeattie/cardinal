using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Cardinal.Messages;

[JsonConverter(typeof(JsonStringEnumConverter<LicenceType>))]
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
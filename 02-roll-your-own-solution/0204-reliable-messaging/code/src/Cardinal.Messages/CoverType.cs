using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Cardinal.Messages;

[JsonConverter(typeof(JsonStringEnumConverter<CoverType>))]
public enum CoverType {
	[Display(Name = "Comprehensive")]
	Comprehensive,

	[Display(Name = "Third party, fire and theft")]
	ThirdPartyFireAndTheft,

	[Display(Name = "Third party only")]
	ThirdPartyOnly
}
using System.ComponentModel.DataAnnotations;

namespace Cardinal.WebApp.Data;

public enum CoverType {
	[Display(Name = "Comprehensive")]
	Comprehensive,

	[Display(Name = "Third party, fire and theft")]
	ThirdPartyFireAndTheft,

	[Display(Name = "Third party only")]
	ThirdPartyOnly
}
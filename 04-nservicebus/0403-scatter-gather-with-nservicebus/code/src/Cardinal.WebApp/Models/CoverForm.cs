using System.ComponentModel.DataAnnotations;
using Cardinal.Messages;
using Cardinal.WebApp.Data;

namespace Cardinal.WebApp.Models;

public class CoverForm {
	/// <summary>
	/// Chosen when we show the form, so if we're sent the same form twice, we can tell.
	/// </summary>
	[Required]
	public Guid? RoundId { get; set; }

	[Display(Name = "Type of cover")]
	[Required(ErrorMessage = "Choose the type of cover you'd like.")]
	public CoverType? CoverType { get; set; }

	[Display(Name = "No-claims bonus")]
	[Required(ErrorMessage = "Choose your no-claims bonus.")]
	[Range(0, 9)]
	public int? NoClaimsYears { get; set; }

	[Display(Name = "Start date")]
	[DataType(DataType.Date)]
	[Required(ErrorMessage = "Choose when you'd like your cover to start.")]
	public DateOnly? StartDate { get; set; }
}
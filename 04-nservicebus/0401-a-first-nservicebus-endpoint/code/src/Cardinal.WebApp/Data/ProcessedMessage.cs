using System.ComponentModel.DataAnnotations;

namespace Cardinal.WebApp.Data;

/// <summary>A message we've already handled, so we'll know it if we see it again.</summary>
public class ProcessedMessage {
	[Key]
	public Guid MessageId { get; set; }

	public DateTime ProcessedAt { get; set; }
}
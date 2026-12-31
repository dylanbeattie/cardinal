using System.ComponentModel.DataAnnotations;

namespace Cardinal.WebApp.Data;

/// <summary>A message we've promised to send, and haven't sent yet.</summary>
public class OutboxMessage {
	/// <summary>Counts up from 1, so we send messages in the order we wrote them.</summary>
	public long Id { get; set; }

	public Guid MessageId { get; set; }

	[MaxLength(100)]
	public required string Type { get; set; }

	public bool IsEvent { get; set; }

	[MaxLength(100_000)]
	public required string Body { get; set; }

	/// <summary>Which trace this message is part of, and where in it.</summary>
	[MaxLength(55)]
	public string? TraceParent { get; set; }
}
namespace Cardinal.WebApp.Data;

public enum QuoteStatus {
	Quoted,

	/// <summary>The insurer said no.</summary>
	Declined,

	/// <summary>The insurer never gave us an answer.</summary>
	Failed
}
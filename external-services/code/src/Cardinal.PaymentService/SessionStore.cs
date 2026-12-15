using System.Security.Cryptography;

namespace Cardinal.PaymentService;

public enum SessionStatus { Open, Paid, Cancelled, Expired, Refunded }

public sealed record Session {
	public required string Id { get; init; }
	public required long Amount { get; init; }
	public required string Currency { get; init; }
	public required string Description { get; init; }
	public string? Reference { get; init; }
	public required Uri SuccessUrl { get; init; }
	public required Uri CancelUrl { get; init; }
	public Uri? CallbackUrl { get; init; }
	public required DateTimeOffset CreatedAt { get; init; }
	public required DateTimeOffset ExpiresAt { get; init; }
	public SessionStatus Status { get; init; }
	public string? PaymentReference { get; init; }
	public DateTimeOffset? PaidAt { get; init; }
	public DateTimeOffset? RefundedAt { get; init; }
}

/// <summary>What happened when someone tried to change a session.</summary>
public enum SessionChange { Done, NotFound, WrongStatus }

/// <summary>Payment sessions, in memory. An open session past its expiry time is expired.</summary>
public sealed class SessionStore(TimeProvider time) {
	private const string ID_CHARACTERS = "abcdefghijkmnopqrstuvwxyz23456789";

	private readonly Lock gate = new();
	private readonly Dictionary<string, Session> sessions = [];

	public Session Add(Session session) {
		lock (gate) sessions[session.Id] = session;
		return session;
	}

	public Session? Find(string id) {
		lock (gate) return sessions.TryGetValue(id, out var session) ? WithExpiry(session) : null;
	}

	public (SessionChange Change, Session? Session) Pay(string id) => Change(id, SessionStatus.Open, session => session with {
		Status = SessionStatus.Paid,
		PaymentReference = NewId("pay_"),
		PaidAt = time.GetUtcNow()
	});

	public (SessionChange Change, Session? Session) Cancel(string id)
		=> Change(id, SessionStatus.Open, session => session with { Status = SessionStatus.Cancelled });

	public (SessionChange Change, Session? Session) Refund(string id)
		=> Change(id, SessionStatus.Paid, session => session with { Status = SessionStatus.Refunded, RefundedAt = time.GetUtcNow() });

	public static string NewId(string prefix) => prefix + RandomNumberGenerator.GetString(ID_CHARACTERS, 16);

	private (SessionChange, Session?) Change(string id, SessionStatus from, Func<Session, Session> change) {
		lock (gate) {
			if (!sessions.TryGetValue(id, out var session)) return (SessionChange.NotFound, null);
			session = WithExpiry(session);
			if (session.Status != from) return (SessionChange.WrongStatus, session);
			sessions[id] = change(session);
			return (SessionChange.Done, sessions[id]);
		}
	}

	private Session WithExpiry(Session session)
		=> session.Status == SessionStatus.Open && time.GetUtcNow() > session.ExpiresAt ? session with { Status = SessionStatus.Expired } : session;
}

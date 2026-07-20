using WhatsAppEnterpriseBot.Models.Enums;

namespace WhatsAppEnterpriseBot.Services.Background;

public sealed class WhatsAppSession
{
    public SessionState State { get; set; } = SessionState.Idle;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public interface IWhatsAppSessionStore
{
    WhatsAppSession GetOrCreate(string ownerPhoneE164);
    void SetState(string ownerPhoneE164, SessionState state);
}

/// <summary>
/// In-process session store for conversational state. Replace with Redis for multi-instance deployments.
/// </summary>
public sealed class InMemoryWhatsAppSessionStore : IWhatsAppSessionStore
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, WhatsAppSession> _sessions = new();

    public WhatsAppSession GetOrCreate(string ownerPhoneE164)
    {
        return _sessions.GetOrAdd(ownerPhoneE164, _ => new WhatsAppSession());
    }

    public void SetState(string ownerPhoneE164, SessionState state)
    {
        var session = GetOrCreate(ownerPhoneE164);
        session.State = state;
        session.UpdatedAtUtc = DateTime.UtcNow;
    }
}

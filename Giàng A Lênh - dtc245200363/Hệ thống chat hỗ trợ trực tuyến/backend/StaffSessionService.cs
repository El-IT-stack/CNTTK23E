using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace ChatSupport.Backend;

public sealed class StaffSessionService
{
    private readonly ConcurrentDictionary<string, StaffSession> sessions = new();

    public string Create(Guid staffId)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        sessions[token] = new StaffSession(staffId, DateTimeOffset.UtcNow.AddHours(8));
        return token;
    }

    public bool TryGetStaffId(string? token, out Guid staffId)
    {
        staffId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(token) || !sessions.TryGetValue(token, out var session)) return false;
        if (session.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            sessions.TryRemove(token, out _);
            return false;
        }
        staffId = session.StaffId;
        return true;
    }

    public void Revoke(string? token)
    {
        if (!string.IsNullOrWhiteSpace(token)) sessions.TryRemove(token, out _);
    }

    public void RevokeStaff(Guid staffId)
    {
        foreach (var session in sessions.Where(item => item.Value.StaffId == staffId).ToArray())
            sessions.TryRemove(session.Key, out _);
    }

    private sealed record StaffSession(Guid StaffId, DateTimeOffset ExpiresAt);
}

using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace ChatSupport.Backend;

public sealed class CustomerSessionService
{
    private readonly ConcurrentDictionary<string, CustomerSession> sessions = new();

    public string Create(Guid customerId)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        sessions[token] = new CustomerSession(customerId, DateTimeOffset.UtcNow.AddHours(8));
        return token;
    }

    public bool TryGetCustomerId(string? token, out Guid customerId)
    {
        customerId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(token) || !sessions.TryGetValue(token, out var session)) return false;
        if (session.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            sessions.TryRemove(token, out _);
            return false;
        }
        customerId = session.CustomerId;
        return true;
    }

    public void Revoke(string? token)
    {
        if (!string.IsNullOrWhiteSpace(token)) sessions.TryRemove(token, out _);
    }

    public void RevokeCustomer(Guid customerId)
    {
        foreach (var session in sessions.Where(item => item.Value.CustomerId == customerId).ToArray())
            sessions.TryRemove(session.Key, out _);
    }

    private sealed record CustomerSession(Guid CustomerId, DateTimeOffset ExpiresAt);
}

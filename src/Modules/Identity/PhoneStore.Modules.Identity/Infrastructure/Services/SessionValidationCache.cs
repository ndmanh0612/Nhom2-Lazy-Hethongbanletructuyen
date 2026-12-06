using Microsoft.Extensions.Caching.Memory;
using PhoneStore.Modules.Identity.Domain.Entities;

namespace PhoneStore.Modules.Identity.Infrastructure.Services;

public sealed class SessionValidationCache(IMemoryCache cache)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    private readonly object _gate = new();
    private long _revision;

    internal bool TryGetActive(string sessionId, long userId, UserRole role, out long revision)
    {
        lock (_gate)
        {
            revision = _revision;
            return cache.TryGetValue(Key(sessionId), out (long UserId, UserRole Role) session)
                && session == (userId, role);
        }
    }

    internal bool TryRemember(string sessionId, long userId, UserRole role, DateTimeOffset expiresAt, long revision)
    {
        lock (_gate)
        {
            // A DB read that overlapped a revocation must be repeated before caching it.
            if (revision != _revision)
            {
                return false;
            }

            cache.Set(Key(sessionId), (userId, role), expiresAt);
            return true;
        }
    }

    internal void Invalidate(IReadOnlyList<string> sessionIds)
    {
        if (sessionIds.Count == 0)
        {
            return;
        }

        lock (_gate)
        {
            _revision++;
            foreach (var sessionId in sessionIds)
            {
                cache.Remove(Key(sessionId));
            }
        }
    }

    private static (Type, string) Key(string sessionId) => (typeof(SessionValidationCache), sessionId);
}

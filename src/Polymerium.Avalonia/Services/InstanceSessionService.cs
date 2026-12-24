using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Polymerium.Avalonia.Models;
using TridentCore.Abstractions.FileModels;
using TridentCore.Core.Services;

namespace Polymerium.Avalonia.Services;

public sealed class InstanceSessionService(ProfileManager profiles)
{
    // A deleted instance's key can be reused. Its drafts and build results must not follow the key.
    private readonly ConditionalWeakTable<Profile, InstanceSession> _sessions = new();

    public InstanceSession Open(string key, Profile profile) => _sessions.GetValue(profile, _ => new(key));

    public bool TryGetProfile(InstanceSession session, [NotNullWhen(true)] out Profile? profile)
    {
        if (profiles.TryGetImmutable(session.Key, out profile)
            && _sessions.TryGetValue(profile, out var current) && current == session)
        {
            return true;
        }

        profile = null;
        return false;
    }
}

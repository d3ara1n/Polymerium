using System.Collections.Generic;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions.Extensions;
using TridentCore.Abstractions.FileModels;
using TridentCore.Core.Services;

namespace Polymerium.Avalonia.Services;

public sealed class ModpackReleaseService(
    PersistenceService persistence,
    InstanceSessionService sessions,
    ProfileManager profiles,
    InstanceManager instances)
{
    public enum SaveResult { Saved, Unavailable, Incomplete, Conflict }

    internal (string Name, string Author, string Version) GetDefaults(Profile profile)
    {
        var name = profile.GetOverride<string>(Profile.OVERRIDE_MODPACK_NAME);
        var author = profile.GetOverride<string>(Profile.OVERRIDE_MODPACK_AUTHOR);
        var version = profile.GetOverride<string>(Profile.OVERRIDE_MODPACK_VERSION);
        if (author is null && persistence.GetDefaultAccount() is { } account
            && AccountHelper.TryToCooked(account, out var cooked))
        {
            author = cooked.Username;
        }

        return (string.IsNullOrWhiteSpace(name) ? profile.Name : name,
                author ?? string.Empty,
                string.IsNullOrWhiteSpace(version) ? "1.0.0" : version);
    }

    public void BeginEdit(InstanceSession session)
    {
        if (session.ReleaseDraft is not null || !sessions.TryGetProfile(session, out var profile)) return;

        var release = GetDefaults(profile);
        profile.Overrides.TryGetValue(Profile.OVERRIDE_MODPACK_NAME, out var name);
        profile.Overrides.TryGetValue(Profile.OVERRIDE_MODPACK_AUTHOR, out var author);
        profile.Overrides.TryGetValue(Profile.OVERRIDE_MODPACK_VERSION, out var version);
        session.ReleaseDraft = new()
        {
            OriginalName = name,
            OriginalAuthor = author,
            OriginalVersion = version,
            Name = release.Name,
            Author = release.Author,
            Version = release.Version
        };
    }

    public SaveResult Save(InstanceSession session)
    {
        if (session.ReleaseDraft is not { } draft || instances.IsInUse(session.Key)) return SaveResult.Unavailable;
        if (string.IsNullOrWhiteSpace(draft.Name) || string.IsNullOrWhiteSpace(draft.Version)) return SaveResult.Incomplete;
        if (!sessions.TryGetProfile(session, out _)) return SaveResult.Conflict;

        var changes = new Dictionary<string, (object? Original, object? Value)>
        {
            [Profile.OVERRIDE_MODPACK_NAME] = (draft.OriginalName, draft.Name.Trim()),
            [Profile.OVERRIDE_MODPACK_AUTHOR] = (draft.OriginalAuthor, draft.Author?.Trim() ?? string.Empty),
            [Profile.OVERRIDE_MODPACK_VERSION] = (draft.OriginalVersion, draft.Version.Trim())
        };
        if (!profiles.TryUpdateOverrides(session.Key, changes)) return SaveResult.Conflict;
        session.ReleaseDraft = null;
        return SaveResult.Saved;
    }
}

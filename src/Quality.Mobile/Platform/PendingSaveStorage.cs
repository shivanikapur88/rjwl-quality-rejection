using Quality.Mobile.Core.Services;

namespace Quality.Mobile.Platform;

/// <summary>
/// Unanswered saves (their submission ids and details), kept so a retry after an app restart reuses the same id and the server
/// can be asked whether it was recorded. Holds no password or token.
/// Astra third recheck: MAUI Preferences on Android commit with SharedPreferences.apply(), which returns BEFORE the data is on
/// disk and cannot report a failure, so a save could be sent without a recoverable id. Stored instead in a file in the app's
/// data folder, written durably (DurableFileStorage: fsync + atomic replace; failures are reported, then nothing is sent).
/// </summary>
public sealed class PendingSaveStorage() : DurableFileStorage(Path.Combine(FileSystem.AppDataDirectory, "pending-saves.json"))
{
    private const string LegacyKey = "entries.pendingSaves";   // versions before this kept it in Preferences

    public override string? Load() => base.Load() ?? Preferences.Default.Get<string?>(LegacyKey, null);   // migrated on the next Save

    public override void Save(string json)
    {
        base.Save(json);
        if (Preferences.Default.ContainsKey(LegacyKey)) Preferences.Default.Remove(LegacyKey);
    }
}

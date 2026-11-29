using Quality.Mobile.Core.Services;

namespace Quality.Mobile.Platform;

/// <summary>Astra review: unanswered saves (their submission ids and details) are kept in the app's preferences, so a retry after an
/// app restart reuses the same id and the server can be asked whether it was recorded. Holds no password or token.</summary>
public sealed class PendingSaveStorage : IPendingSaveStorage
{
    private const string Key = "entries.pendingSaves";
    public string? Load() => Preferences.Default.Get<string?>(Key, null);
    public void Save(string json) => Preferences.Default.Set(Key, json);
}

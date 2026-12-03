using Quality.Mobile.Core.ViewModels;

namespace Quality.Mobile.Platform;

/// <summary>Analysis release: opens the supervisor dashboard (Daily Reconciliation) in the system browser.</summary>
public sealed class ExternalLinks : IExternalLinks
{
    public Task OpenAsync(Uri uri) => Browser.Default.OpenAsync(uri, BrowserLaunchMode.SystemPreferred);
}

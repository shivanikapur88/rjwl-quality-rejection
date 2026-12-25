using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Quality.Tests.Unit;

/// <summary>R128 (L6): the settings that are shipped do not write every SQL command into the plant's log.</summary>
public sealed class RegisterR128SettingsTests
{
    [Fact]
    public void R128_the_shipped_settings_log_no_sql_commands_but_keep_their_failures()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "src", "Quality.Api", "appsettings.json"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var settings = new ConfigurationBuilder().AddJsonFile(Path.Combine(dir.FullName, "src", "Quality.Api", "appsettings.json")).Build();
        using var logs = LoggerFactory.Create(b => b.AddConfiguration(settings.GetSection("Logging")).AddConsole());
        // the name Entity Framework gives each executed command (Information) and each failed one (Error)
        var sql = logs.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command");
        Assert.False(sql.IsEnabled(LogLevel.Information));
        Assert.True(sql.IsEnabled(LogLevel.Error));
        Assert.True(logs.CreateLogger("Quality.Api.Start").IsEnabled(LogLevel.Information));
    }
}

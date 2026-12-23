using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Quality.Tests.ClockHost;

/// <summary>R124 test tool. Usage: dotnet Quality.Tests.ClockHost.dll PORT MINUTES. Serves the API on 127.0.0.1:PORT with its clock MINUTES
/// away from the real time; the clock runs at normal speed. The settings come from the environment, as for the API itself. It starts
/// only with Register:SyntheticData, so it cannot serve a plant database that is set up as one.</summary>
public static class ClockHost
{
    private sealed class Shifted(TimeSpan by) : TimeProvider { public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + by; }

    public static async Task<int> Main(string[] args)
    {
        if (args.Length != 2 || !int.TryParse(args[0], out var port) || !int.TryParse(args[1], out var minutes)) { Console.Error.WriteLine("PORT MINUTES"); return 2; }
        if (!string.Equals(Environment.GetEnvironmentVariable("Register__SyntheticData"), "true", StringComparison.OrdinalIgnoreCase)) { Console.Error.WriteLine("Synthetic data only: Register__SyntheticData=true is needed."); return 2; }
        var clock = new Shifted(TimeSpan.FromMinutes(minutes));
        using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseUrls().ConfigureTestServices(s =>
        {
            s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock);
            // the library that checks a token's lifetime reads the machine's clock
            s.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o => o.TokenValidationParameters.LifetimeValidator = (from, to, _, p) =>
                (from is null || from <= clock.GetUtcNow().UtcDateTime + p.ClockSkew) && to is DateTime t && t > clock.GetUtcNow().UtcDateTime - p.ClockSkew);
        }));
        app.UseKestrel(o => o.Listen(System.Net.IPAddress.Loopback, port));
        app.StartServer();
        Console.WriteLine($"clock host on {port}, {minutes} minutes from the real time");
        // SIGTERM stops the web host, not this method: leave with it, or whoever started the program waits for ever
        var stopped = new TaskCompletionSource();
        app.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.Register(stopped.SetResult);
        await stopped.Task;
        return 0;
    }
}

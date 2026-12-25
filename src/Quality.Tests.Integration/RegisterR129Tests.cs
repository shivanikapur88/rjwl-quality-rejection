using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R129: corrections from the deep check of R128 that need the server.</summary>
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R129_a_machine_without_a_count_is_named_by_its_code_and_shop()
    {
        var d = new DateOnly(2037, 4, 6); await using var f = await FloorAsync(d, "R129M", 2, false);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start");
        await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", null, f.Model, f.Die1));
        using var scope = f.App.Services.CreateScope();
        var code = (await scope.ServiceProvider.GetRequiredService<Quality.Core.Abstractions.IMasterData>().GetMachinesAsync(null, null, null)).Single(m => m.Id == f.M1).MachineCode;
        foreach (var path in new[] { $"period?from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}", $"morning?date={d:yyyy-MM-dd}" })
        {
            var r = await Get(f.Pqm, "/api/register/reports/" + path); Assert.Equal(HttpStatusCode.OK, r.Status);
            var left = r.Body.GetProperty("rates").EnumerateArray().SelectMany(x => x.GetProperty("exclusions").EnumerateArray()).Select(x => x.GetString()!).Where(x => x.Contains(" rejects without")).Distinct().ToList();
            Assert.Equal((path, $"{d:d MMM} A CNC machine {code}: 1 rejects without a production count, left out"), (path, Assert.Single(left)));
        }
    }
}

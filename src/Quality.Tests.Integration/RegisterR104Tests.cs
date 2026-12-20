using Xunit;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Quality.Tests.Integration;
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R104_trial_review_is_read_only_and_flags_unconfigured_inputs()
    {
        await using var floor=await FloorAsync(new DateOnly(2036,9,15),"R104",2,true,Trial100());
        const string path="/api/register/reports/trial-check";
        foreach(var client in new[]{floor.OpM,floor.SupA})
            Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync(path)).StatusCode);
        foreach(var client in new[]{floor.Pqm,floor.Mgmt})
        {
            var review=await client.GetFromJsonAsync<JsonElement>(path);
            Assert.False(review.GetProperty("checksPassed").GetBoolean());
            var gaps=review.GetProperty("rosterGaps").EnumerateArray().ToArray();
            foreach (var stage in new[]{"PO","PT","FI"})
                Assert.Contains(gaps,g=>g.GetProperty("stage").GetString()==stage && !g.GetProperty("available").GetBoolean());
            Assert.Equal(0,review.GetProperty("assignments").GetInt32());
            Assert.Contains("Check the rework matrix",review.GetProperty("issues").EnumerateArray().Select(v=>v.GetString()));
        }
    }
}

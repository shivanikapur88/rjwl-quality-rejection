using Microsoft.Data.SqlClient;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R128 (workstream 11): a server that does not answer is a setup failure with its own words, without the connection string.</summary>
public sealed class RegisterR128SetupTests
{
    [Fact]
    public async Task R128_a_silent_test_server_is_reported_as_setup_and_names_no_secret()
    {
        var closed = new SqlConnectionStringBuilder { DataSource = "127.0.0.1,1", UserID = "synthetic", Password = "Synthetic-Secret-1", TrustServerCertificate = true, ConnectTimeout = 2 }.ConnectionString;
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => SqlFixture.AnswersAsync(closed, 3));
        Assert.StartsWith("Setup: ", e.Message); Assert.Contains("No test has run", e.Message); Assert.DoesNotContain("Synthetic-Secret-1", e.ToString());
    }
}

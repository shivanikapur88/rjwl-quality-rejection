using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Quality.Api.Controllers;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R124. The database's version: what readiness says for each wrong order of the scripts, read through the API's own
/// low-privilege login, and that the state is put right by the scripts it names. Synthetic databases of its own.</summary>
public sealed class RegisterR124DbTests
{
    const string Listing = "qa.RegisterUnresolvedBindings", Ok = "ok", Again = "Run db/27, then db/15 again (see the database runbook).";

    static async Task Sql(string cs, string sql) { await using var c = new SqlConnection(cs); await c.OpenAsync(); await SqlFixture.Exec(c, sql); }

    /// <summary>A newly started API each time (the answer is kept for some seconds), as after a restart.</summary>
    static async Task<(string State, string Advice)> Ready(SqlFixture own)
    {
        await using var app = own.CreateFactory(new Dictionary<string, string?> { ["Register:Enabled"] = "true", ["Register:SyntheticData"] = "true" });
        var r = await app.CreateClient().GetAsync("/api/health/ready"); var text = await r.Content.ReadAsStringAsync();
        foreach (var secret in new[] { own.ApiLogin, own.Prefix, "Password", "Server=", "User Id", "qa." }) Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        var body = JsonDocument.Parse(text).RootElement; var state = body.GetProperty("components").GetProperty("register").GetString()!;
        Assert.Equal(state == Ok ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable, r.StatusCode);
        return (state, string.Join(" ", body.GetProperty("warnings").EnumerateArray().Select(w => w.GetString()).Where(w => w!.StartsWith("register", StringComparison.OrdinalIgnoreCase))));
    }

    internal static async Task Rights(SqlFixture own)
    {
        var text = (await File.ReadAllTextAsync(Path.Combine(SqlFixture.DbDir, "15_api_permissions.sql"))).Replace("N'qr_api'", $"N'{own.ApiLogin}'");
        await using var c = new SqlConnection(own.MasterCs); await c.OpenAsync();
        foreach (var batch in System.Text.RegularExpressions.Regex.Split(text, @"^\s*GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline).Where(b => b.Trim().Length > 0)) await SqlFixture.Exec(c, batch);
    }

    [Fact]
    public async Task Readiness_names_the_scripts_for_every_wrong_order_and_the_scripts_put_it_right()
    {
        if (SqlFixture.Server is null) return;
        await using var own = new SqlFixture(); await own.InitializeAsync();
        Task Run(string script) => SqlFixture.RunScripts(own.MasterCs, script);
        const string db27 = "27_upgrade_master_register_r67", db26 = "26_upgrade_master_register_r66";
        Assert.Equal((Ok, ""), await Ready(own));
        // the API may read the listing's text and nothing more
        async Task<int> May(string right)
        {
            await using var c = new SqlConnection(own.ApiDb("Master")); await c.OpenAsync();
            await using var cmd = new SqlCommand($"SELECT ISNULL(HAS_PERMS_BY_NAME(N'{Listing}', N'OBJECT', N'{right}'), 0)", c); return Convert.ToInt32(await cmd.ExecuteScalarAsync());
        }
        Assert.Equal((1, 0, 0), (await May("VIEW DEFINITION"), await May("EXECUTE"), await May("ALTER")));

        // an earlier round's listing (its text differs)
        await Sql(own.MasterCs, $"EXEC (N'ALTER PROCEDURE {Listing} AS SELECT 1 AS Earlier;');");
        var (state, advice) = await Ready(own);
        Assert.Equal("unavailable", state); Assert.EndsWith(Again, advice);
        // db/27 alone creates the listing again, which drops the right to read it: still reported, until db/15 follows
        await Run(db27); (state, advice) = await Ready(own);
        Assert.Equal("unavailable", state); Assert.EndsWith(Again, advice);
        await Rights(own); Assert.Equal((Ok, ""), await Ready(own));
        // both scripts again change nothing
        await Run(db27); Assert.Equal((Ok, ""), await Ready(own)); await Rights(own); Assert.Equal((Ok, ""), await Ready(own));

        // db/26 after db/27 puts back the trigger that stops at 50 links
        await Run(db26); (state, advice) = await Ready(own);
        Assert.Equal("unavailable", state); Assert.EndsWith(Again, advice);
        await Run(db27); Assert.Equal((Ok, ""), await Ready(own));   // the listing was not changed, so its right is still there

        // removed listing, removed right
        await Sql(own.MasterCs, $"DROP PROCEDURE {Listing};"); Assert.EndsWith(Again, (await Ready(own)).Advice);
        await Run(db27); await Rights(own); Assert.Equal((Ok, ""), await Ready(own));
        await Sql(own.MasterCs, $"REVOKE VIEW DEFINITION ON {Listing} FROM [{own.ApiLogin}];"); Assert.EndsWith(Again, (await Ready(own)).Advice);
        await Rights(own); Assert.Equal((Ok, ""), await Ready(own));
        // a missing table right is said first; the scripts still follow
        await Sql(own.MasterCs, $"REVOKE INSERT ON qa.RegisterCloseOps FROM [{own.ApiLogin}]; EXEC (N'ALTER PROCEDURE {Listing} AS SELECT 1 AS Earlier;');");
        (_, advice) = await Ready(own);
        Assert.Contains("run db/19 and db/20, then db/15 again", advice); Assert.EndsWith("If this message stays, run db/27, then db/15 again.", advice);
        await Run(db27); await Rights(own); Assert.Equal((Ok, ""), await Ready(own));

        // db/29: the index removed, switched off, or another index under its name; the script puts each right, again and again
        const string index = "IX_RegisterSubmissions_Amends", db29 = "29_upgrade_master_register_r124";
        foreach (var wrong in new[] { $"DROP INDEX {index} ON qa.RegisterSubmissions;", $"ALTER INDEX {index} ON qa.RegisterSubmissions DISABLE;", $"DROP INDEX {index} ON qa.RegisterSubmissions; CREATE INDEX {index} ON qa.RegisterSubmissions (CreatedBy);" })
        {
            await Sql(own.MasterCs, wrong); Assert.EndsWith("Run db/29, then db/15 again (see the database runbook).", (await Ready(own)).Advice);
            await Run(db29); Assert.Equal((Ok, ""), await Ready(own));
        }
        await Run(db29); Assert.Equal((Ok, ""), await Ready(own));
    }

    /// <summary>An upgrade that is cut off changes nothing, and the same script completes afterwards.</summary>
    [Fact]
    public async Task An_interrupted_db27_leaves_the_earlier_version_whole()
    {
        if (SqlFixture.Server is null) return;
        await using var own = new SqlFixture(); await own.InitializeAsync();
        const string marker = "SELECT COUNT(*) FROM qa.SchemaVersions WHERE Script = N'27_upgrade_master_register_r67'";
        await SqlFixture.RunScripts(own.MasterCs, "26_upgrade_master_register_r66");
        await Sql(own.MasterCs, $"DROP PROCEDURE {Listing}; DELETE FROM qa.SchemaVersions WHERE Script = N'27_upgrade_master_register_r67';");
        Task<string> Text(string obj) => SqlFixture.Scalar<string>(own.MasterCs, $"SELECT ISNULL(OBJECT_DEFINITION(OBJECT_ID(N'{obj}')), N'')");
        var earlier = await Text("qa.TR_RegisterDecisions_EffectiveBinding");
        await using (var busy = new SqlConnection(own.MasterCs))   // someone is writing: the change of the trigger has to wait
        {
            await busy.OpenAsync(); await using var tx = (SqlTransaction)await busy.BeginTransactionAsync();
            await using (var hold = new SqlCommand("SELECT COUNT(*) FROM qa.RegisterDecisions WITH (TABLOCKX, HOLDLOCK)", busy, tx)) await hold.ExecuteScalarAsync();
            await using var c = new SqlConnection(own.MasterCs); await c.OpenAsync(); await SqlFixture.Exec(c, "SET LOCK_TIMEOUT 1500;");
            var script = await File.ReadAllTextAsync(Path.Combine(SqlFixture.DbDir, "27_upgrade_master_register_r67.sql")); var stopped = 0;
            foreach (var batch in System.Text.RegularExpressions.Regex.Split(script, @"^\s*GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline).Where(b => b.Trim().Length > 0))
                try { await SqlFixture.Exec(c, batch); } catch (SqlException e) when (e.Number is 1222) { stopped++; break; }
            Assert.Equal(1, stopped);
        }
        Assert.Equal((earlier, "", 0), (await Text("qa.TR_RegisterDecisions_EffectiveBinding"), await Text(Listing), await SqlFixture.Scalar<int>(own.MasterCs, marker)));
        Assert.EndsWith(Again, (await Ready(own)).Advice);
        await SqlFixture.RunScripts(own.MasterCs, "27_upgrade_master_register_r67"); await Rights(own);
        Assert.Equal(1, await SqlFixture.Scalar<int>(own.MasterCs, marker)); Assert.Equal((Ok, ""), await Ready(own));
    }

    [Fact]
    public void The_version_readiness_compares_is_this_packages_own()
    {
        var script = File.ReadAllText(Path.Combine(SqlFixture.DbDir, "27_upgrade_master_register_r67.sql")).Replace("\r", "");
        var readiness = (string)typeof(HealthController).GetField("RegisterGrantsSql", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        foreach (var name in new[] { "Def", "Proc" })
        {
            var text = System.Text.RegularExpressions.Regex.Match(script, @"DECLARE @" + name + @" nvarchar\(max\) = N'((?:[^']|'')*)';").Groups[1].Value.Replace("''", "'");
            Assert.Contains("0x" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.Unicode.GetBytes(text))), readiness);
        }
        Assert.DoesNotContain("EXEC qa.RegisterUnresolvedBindings", readiness, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Advice_lists_each_script_once_in_order()
    {
        Assert.Equal("register: the database is not at this release's version. Run db/22, db/24, db/27, then db/15 again (see the database runbook).",
            HealthController.RegisterAdvice(["a b (db/27)", "c (db/24)", "d (db/22)", "e (db/27)"]));
        Assert.EndsWith("then db/15 again (see the database runbook).", HealthController.RegisterAdvice(["qa.ShiftAttendance UPDATE (HandoverNote)"]));
        // R124 (independent review): a missing HOLD table no longer hides the other scripts
        var both = HealthController.RegisterAdvice(["qa.RegisterIssue SELECT", "x (db/27)"]);
        Assert.EndsWith("Run db/27, db/28, then db/15 again (see the database runbook).", both);
    }
}

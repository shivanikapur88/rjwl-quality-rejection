using Quality.Core.Register;

namespace Quality.Tests.Unit;

public class RegisterR89Tests
{
    [Theory]
    [InlineData("GDC","WarmUp","GDC")]
    [InlineData("MC","Setting","MC")]
    [InlineData("MC","MR","MC")]
    [InlineData("PT","CRAM","GDC")]
    [InlineData("FI","CRAM","GDC")]
    [InlineData("PO","Casting","GDC")]
    public void R89_each_stage_requires_trace(string stage, string category, string source)
    {
        var payload = new RegisterPayload {
            Quantity = 1, ModelId = 1, MachineId = 1, DieId = 1, Category = category, Defect = "SYN",
            DetectionStage = stage, SourceStage = source, CastingDate = new(2031,6,9),
            CastingShift = "S1", DetectedLocal = "2031-06-10T09:45"
        };
        Assert.Empty(RegisterValidation.Validate("Rejection", payload, true));
        Assert.Equal(stage is "PO" or "PT" or "FI",
            RegisterValidation.Validate("Rejection", payload with { MachineId = null }, true).Count == 0);
        foreach (var bad in new[] { payload with { CastingDate = null }, payload with { CastingShift = "" },
            payload with { DieId = null }, payload with { CavityUnreadable = true },
            payload with { DetectedLocal = null }, payload with { ModelId = null } })
            Assert.NotEmpty(RegisterValidation.Validate("Rejection", bad, true));
    }

    [Fact]
    public void R89_denominators_are_stage_and_shift_specific()
    {
        var day = new DateOnly(2031,6,10);
        var reports = new ManagementReport("2031-06","S1+S2",true,"","",[new("Machine and cavity",[],[])]);
        var stages = new Dictionary<Guid,string>();
        var rows = new List<PostedFact>();
        void Add(string stage, int? made, string shift = "S1")
        {
            var id = Guid.NewGuid();
            stages.Add(id, stage);
            rows.Add(new(id, made == null ? "Rejection" : "Production", 1, day, shift, new RegisterPayload {
                MachineId = 1, ModelId = 1, DieId = stage == "GDC" || made == null ? 1 : null, Produced = made,
                Quantity = made == null ? 1 : null, Category = "Casting", DetectionStage = stage
            }, DateTime.UnixEpoch));
        }
        Add("GDC",50); Add("GDC",null);
        Add("PO",20); Add("PO",null);
        Add("PT",10); Add("PT",null,"S2");
        reports.AddStageRates(rows,stages,[new(1,"SYN",true,[new(1,1,"01",true)])],
            new Dictionary<int,string>{{1,"SYN-1"}}, _ => "SYN-C");
        var parts = reports.Tables[0].Breakdown;
        Assert.All(parts.Single(t=>t.Name.StartsWith("GDC")).Rows, r=>Assert.Equal(2m,r[5]));
        var po = parts.Single(t=>t.Name.StartsWith("PO"));
        Assert.Null(po.Rows.Single(r=>Equals(r[0],"Cavity"))[5]);
        Assert.Equal(5m, po.Rows.Single(r=>Equals(r[0],"Customer"))[5]);
        Assert.All(parts.Single(t=>t.Name.StartsWith("PT")).Rows,r=>Assert.Null(r[5]));
    }
}

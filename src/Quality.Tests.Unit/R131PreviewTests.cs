using System.Text.Json;
using Quality.Core.Register;

namespace Quality.Tests.Unit;

public sealed class R131PreviewTests
{
    [Fact]
    public void R131_selection_trace_preserves_old_json_and_detects_a_mismatched_count()
    {
        var old = new RegisterPayload { MachineId=1, Produced=200 };
        Assert.DoesNotContain("selectionTrace", old.ToJson());
        var audit = new SelectionTrace("qr",1,2,null,"VMC",DateTimeOffset.UnixEpoch,200,true,false);
        var signed = old with { SelectionTrace=audit };
        Assert.Equal(signed, RegisterPayload.FromJson(signed.ToJson()));
        Assert.Empty(RegisterValidation.Validate("Production", signed));
        Assert.NotEmpty(RegisterValidation.Validate("Production", signed with { Produced=201 }));
        Assert.NotEmpty(RegisterValidation.Validate("Production", signed with { MachineId=2 }));
    }

    [Fact]
    public void R131_save_matches_the_observation_and_delayed_sends_preserve_it()
    {
        var day=new DateOnly(2031,1,1);
        var at=new DateTimeOffset(2031,1,1,8,0,0,TimeSpan.Zero);
        var id=Guid.NewGuid();
        var seen=new ProductionSignal(2,3,200,at,"S1",day,"VMC","demo",null,null,null);
        var evidence=new SignalEvidence(1,id,"MC",seen);
        var audit=new SelectionTrace("selection",2,3,null,"VMC",at,200,true,false);
        var payload=new RegisterPayload {MachineId=2,ModelId=3,Produced=200,SelectionTrace=audit};
        var entry=new SubmitRequest(Guid.NewGuid(),"Production","MC",day,"S1",payload,AttendanceId:id,SavedAtUtc:at.AddMinutes(1));
        var path=Path.GetTempFileName();
        try {
            File.WriteAllText(path,JsonSerializer.Serialize(new[]{seen}));
            var now=at.AddMinutes(1).UtcDateTime;
            Assert.True(evidence.Matches(1,entry,now,path));
            Assert.False(evidence.Matches(2,entry,now,path));
            Assert.False(evidence.Matches(1,entry with {AttendanceId=Guid.NewGuid()},now,path));
            Assert.False(evidence.Matches(1,entry with {Payload=payload with {Produced=199}},now,path));
            File.WriteAllText(path,JsonSerializer.Serialize(new[]{seen with {Actual=201}}));
            Assert.False(evidence.Matches(1,entry,now,path));
            File.WriteAllText(path,JsonSerializer.Serialize(new[]{seen with {Run="other"}}));
            Assert.False(evidence.Matches(1,entry,now,path));
            var queued=entry with {Queued=true};
            Assert.True(evidence.Matches(1,queued,now.AddDays(1),null));
            Assert.False(evidence.Matches(1,queued with {SavedAtUtc=at.AddMinutes(6)},now.AddDays(1),null));
            Assert.False(evidence.Matches(1,queued with {Payload=payload with {ModelId=4}},now.AddDays(1),null));
        } finally {File.Delete(path);}
    }

    [Theory]
    [InlineData("current","current")]
    [InlineData("empty","missing")]
    [InlineData("duplicate","ambiguous")]
    [InlineData("reset","ambiguous")]
    [InlineData("otherModel","allocation")]
    [InlineData("inactive","scope")]
    [InlineData("outside","scope")]
    [InlineData("disabled","off")]
    [InlineData("missing","unavailable")]
    [InlineData("broken","invalid")]
    [InlineData("absent","invalid")]
    [InlineData("duplicateValue","invalid")]
    [InlineData("late","stale")]
    [InlineData("future","invalid")]
    [InlineData("negative","invalid")]
    [InlineData("zero","current")]
    [InlineData("shift","calendar")]
    [InlineData("midnight","current")]
    [InlineData("end","current")]
    [InlineData("next","calendar")]
    [InlineData("cnc","current")]
    [InlineData("wrongSource","invalid")]
    public void R131_only_valid_scoped_readings(string scenario,string expected)
    {
        var day = new DateOnly(2030,12,31);
        var at = new DateTimeOffset(2030,12,31,18,0,0,TimeSpan.FromMinutes(330));
        if (scenario=="midnight") at=at.AddHours(6);
        if (scenario=="end") at=at.AddHours(12).AddTicks(-1);
        if (scenario=="next") at=at.AddHours(12);
        if (scenario=="shift") at=at.AddSeconds(-1);
        var now=at.AddSeconds(scenario switch {"late"=>301,"future"=>-1,_=>0});
        var row = new ProductionSignal(2, scenario=="otherModel"?9:3,scenario switch {"zero"=>0,"negative"=>-1,_=>200},
            at,"S2",day,scenario is "cnc" or "wrongSource"?"VMC":"GDC","example","C",4,null);
        var shift = new ShiftAttendance(Guid.NewGuid(),1,1,"A",day,"S2",[2],at.UtcDateTime,
            scenario=="inactive"?at.UtcDateTime:null);
        var context=new RegisterContext("Operator",1,"test","test",scenario!="disabled",day,
            [new StationContext("A",1,"test",scenario=="cnc"?"MC":"GDC",["Rejection"],[new MachineRef(2,"M","machine")])],
            shift,[],[],[],[],DailyCells:[new DailyCell(day,"C",2,3,4)]);
        var file=Path.Combine(Path.GetTempPath(),Path.GetRandomFileName());
        try {
            ProductionSignal[] data=scenario switch {"empty"=>[], "duplicate"=>[row,row],"reset"=>[row,row with {Actual=1}],_=>[row]};
            if(scenario=="cnc")data[0]=row with { DieId=null, Cell=null };
            var json=JsonSerializer.Serialize(data);
            if(scenario=="absent")json=json.Replace("\"Actual\":200,","");
            if(scenario=="duplicateValue")json=json.Replace("\"Actual\":200","\"Actual\":0,\"Actual\":200");
            if(scenario!="missing")File.WriteAllText(file,scenario=="broken"?"{":json);
            var preview=ProductionPreview.Read(file,context,scenario=="outside"?55:2,now);
            Assert.Equal(expected,preview.State);
            Assert.Equal(expected is "current" or "allocation"?data[0]:null,preview.Signal);
        } finally {File.Delete(file);}
    }
}

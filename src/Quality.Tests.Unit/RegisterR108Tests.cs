using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR108Tests
{
    [Theory]
    [InlineData(999,1)]
    [InlineData(5,0)]
    public void Only_usable_links_cover_the_station_and_shift(int cavity, int missing)
    {
        var day = new DateOnly(2036,9,1);
        var options = new RegisterOptions(null,true,CastingCells:["A","B"],Maker:new MakerFlow([],[
            new(day,"A",21,1,5),new(day,"B",22,1,cavity),new(day.AddDays(-1),"B",22,1,5)]));
        var review = TrialCheck.Inspect(options,day,["S1","S2"],
            [new(1,"SYN-X",true,[new(5,1,"X",true),new(999,1,"Y",false)])],_=>"SYN-C",
            [21,22],[31],Stages.Detection,castingRosters:new Dictionary<(string,string),IReadOnlyList<int>> {
                [("SYN-G","S1")]=[21,22], [("SYN-G","S2")]=[22], [("SYN-X","S2")]=[] });
        Assert.Equal(missing,review.InvalidLinks);
        Assert.Equal(missing,review.UnassignedMachines);
        Assert.Equal(missing,review.AssignmentGaps.Length);
        if (missing>0) Assert.Equal(new TrialAssignmentGap("SYN-G","S2"),review.AssignmentGaps[0]);
    }
}

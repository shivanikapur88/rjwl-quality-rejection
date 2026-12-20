using System.Reflection;
using Quality.Core.Abstractions;
using Quality.Core.Common;
using Quality.Core.Entities;
using Quality.Core.Register;
using Quality.Core.Services;

namespace Quality.Tests.Unit;

/// <summary>R52: a shift may be started on the plant's current production day or the day before (the two the tablet offers), at
/// any hour. Between midnight UTC and the first shift (05:30 to 06:00 in India) the UTC date is already the next day; the day
/// before was refused there with "A shift is started on its own production day." Synthetic data only.</summary>
public class RegisterStartDayTests
{
    private static readonly TimeZoneInfo Ist = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");

    [Theory]
    // 05:45 IST on 7 Dec (00:15 UTC): production day 6 Dec (shift C)
    [InlineData("2031-12-07T00:15:00Z", "2031-12-06", true)]
    [InlineData("2031-12-07T00:15:00Z", "2031-12-05", true)]
    [InlineData("2031-12-07T00:15:00Z", "2031-12-07", true)]
    [InlineData("2031-12-07T00:15:00Z", "2031-12-04", false)]
    [InlineData("2031-12-07T00:15:00Z", "2031-12-08", false)]
    // 10:00 IST on 7 Dec (04:30 UTC): production day 7 Dec (shift A)
    [InlineData("2031-12-07T04:30:00Z", "2031-12-06", true)]
    [InlineData("2031-12-07T04:30:00Z", "2031-12-05", false)]
    public async Task Shift_start_day_is_checked_against_the_production_day(string utc, string day, bool inRange)
    {
        var master = DispatchProxy.Create<IMasterData, NoStations>();
        var store = DispatchProxy.Create<IRegisterStore, NoStations>();
        var service = new RegisterService(store, master, new At(DateTimeOffset.Parse(utc)), new RegisterOptions(null, true), new Calendar());
        var r = await service.StartShiftAsync(new CurrentUser(9, "SYN-9", RoleNames.QualityInspector), "SYN-ST", null,
            DateOnly.Parse(day), "A", [], RegisterApp.Current);
        Assert.False(r.IsSuccess);
        // in range, the check goes on to the station (none is assigned to the synthetic operator)
        Assert.Equal(inRange ? "station_not_assigned" : "date_out_of_range", r.Error!.Code);
    }

    private sealed class At(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private sealed class Calendar : IShiftCalendarProvider { public Task<ShiftCalendar> GetAsync() => Task.FromResult(ShiftCalendar.Default(Ist)); }

    public class NoStations : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IMasterData.GetShiftDefinitionsAsync) => Task.FromResult<IReadOnlyList<ShiftDefinition>>(ShiftCalendar.Default(Ist).Shifts.ToList()),
            nameof(IMasterData.GetUserShopIdsAsync) => Task.FromResult<IReadOnlyList<int>>([1]),
            nameof(IRegisterStore.GetStationsAsync) => Task.FromResult<IReadOnlyList<Station>>([]),
            nameof(IRegisterStore.GetUserStationsAsync) => Task.FromResult<IReadOnlyList<string>>([]),
            _ => throw new NotSupportedException(targetMethod?.Name)
        };
    }
}

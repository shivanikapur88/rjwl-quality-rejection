using System.Reflection;
using Quality.Core.Abstractions;
using Quality.Core.Common;
using Quality.Core.Entities;
using Quality.Core.Register;
using Quality.Core.Services;

namespace Quality.Tests.Unit;

public class RegisterDirectoryTests
{
    // Exercise the real context builder. The integration test separately verifies the EF shop predicate through SQL.
    [Theory]
    [InlineData(RoleNames.Supervisor, "1,3,4", "3")]
    [InlineData(RoleNames.PlantQualityManager, "1,2,3,4,5", "3,5")]
    [InlineData(RoleNames.Management, "", "")]
    [InlineData(RoleNames.QualityInspector, "", "")]
    public async Task Context_directory_matches_the_reader_role(string role, string names, string alternates)
    {
        var master = DispatchProxy.Create<IMasterData, DirectoryProxy>();
        var store = DispatchProxy.Create<IRegisterStore, DirectoryProxy>();
        var service = new RegisterService(store, master, TimeProvider.System, new RegisterOptions(null, true));
        var result = await service.ContextAsync(new CurrentUser(9, "SYN-9", role), new DateOnly(2031, 5, 1));
        var ctx = Assert.IsType<RegisterContext>(result.Value);
        Assert.Equal(names, string.Join(",", ctx.People.Select(p => p.Id)));
        Assert.Equal(alternates, string.Join(",", ctx.Alternates.Select(p => p.Id)));
        Assert.Equal(role is RoleNames.Supervisor or RoleNames.PlantQualityManager ? 1 : 0,
            ((DirectoryProxy)(object)master).DirectoryReads);
    }

    public class DirectoryProxy : DispatchProxy
    {
        public int DirectoryReads;
        static readonly (int Id, int Shop, string Role, bool Active)[] Staff =
        [
            (1, 1, RoleNames.QualityInspector, true), (2, 2, RoleNames.QualityInspector, true),
            (3, 1, RoleNames.Supervisor, true), (4, 1, RoleNames.Supervisor, false), (5, 2, RoleNames.Supervisor, true),
            (6, 1, RoleNames.Management, true), (7, 1, RoleNames.Administrator, true)
        ];
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(IMasterData.GetUsersAsync))
            {
                DirectoryReads++;
                var scope = (IReadOnlyCollection<int>?)args![2];
                return Task.FromResult<IReadOnlyList<User>>(Staff.Where(x => scope == null || scope.Contains(x.Shop))
                    .Select(x => new User { Id = x.Id, DisplayName = "Synthetic " + x.Id,
                        Role = new Role { RoleName = x.Role }, IsActive = x.Active }).ToList());
            }
            return targetMethod?.Name switch
            {
                nameof(IMasterData.GetUserShopIdsAsync) => Task.FromResult<IReadOnlyList<int>>([1]),
                nameof(IMasterData.GetAllShopsAsync) => Task.FromResult<IReadOnlyList<Shop>>([]),
                nameof(IMasterData.GetMachinesAsync) => Task.FromResult<IReadOnlyList<Machine>>([]),
                nameof(IMasterData.GetUserAsync) => Task.FromResult<User?>(null),
                nameof(IRegisterStore.GetStationsAsync) => Task.FromResult<IReadOnlyList<Station>>([]),
                nameof(IRegisterStore.GetUserStationsAsync) => Task.FromResult<IReadOnlyList<string>>([]),
                nameof(IRegisterStore.ListAttendanceAsync) => Task.FromResult<IReadOnlyList<ShiftAttendance>>([]),
                _ => throw new NotSupportedException(targetMethod?.Name)
            };
        }
    }
}

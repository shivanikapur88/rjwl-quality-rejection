using System.Reflection;
using Quality.Core.Abstractions;
using Quality.Core.Register;
using Quality.Core.Services;

namespace Quality.Tests.Unit;

public class RegisterR136PreviewTests
{
    [Theory]
    [InlineData(1, 2, "A", 200, true)]
    [InlineData(1, 2, null, 200, true)]
    [InlineData(3, 2, "A", 200, false)]
    [InlineData(1, 4, "A", 200, false)]
    [InlineData(1, 2, "B", 200, false)]
    [InlineData(null, null, null, 0, true)]
    public async Task Reading_checks_the_same_count_scope_as_submission(int? model, int? die, string? cell, int output, bool expected)
    {
        var store = DispatchProxy.Create<IRegisterStore, PreviewStore>();
        var service = new RegisterService(store, DispatchProxy.Create<IMasterData, PreviewStore>(),
            TimeProvider.System, new RegisterOptions(null, true, Enabled: true));
        var signal = new ProductionSignal(9, 1, 340, DateTimeOffset.UtcNow, "S1", new(2035, 1, 2),
            "GDC", "RUN", "A", 2, null);
        var entry = new Submission {
            SubmissionId = Guid.NewGuid(), Kind = RegisterKinds.Production,
            Versions = [new SubmissionVersion(1, new RegisterPayload {
                MachineId = 9, ModelId = model, DieId = die, CastingCell = cell, Produced = output
            }, 7, DateTime.UtcNow, null)]
        };
        var fixture = (PreviewStore)(object)store;
        fixture.Rows = [entry];
        Assert.Equal(expected, await service.CountRecordedAsync(5, signal));
        fixture.Rows = [entry, entry with {
            SubmissionId = Guid.NewGuid(), AmendsSubmissionId = entry.SubmissionId,
            IsReversal = true, Status = SubmissionStatus.Approved, ApprovedAt = DateTime.UtcNow
        }];
        Assert.False(await service.CountRecordedAsync(5, signal));
    }

    public class PreviewStore : DispatchProxy
    {
        public IReadOnlyList<Submission> Rows { get; set; } = [];
        protected override object Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch {
            nameof(IRegisterStore.ListAsync) or nameof(IRegisterStore.ChainAsync) => Task.FromResult(Rows),
            _ => throw new NotSupportedException(targetMethod?.Name)
        };
    }
}

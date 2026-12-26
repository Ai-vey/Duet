using Duet.Server.Domain;
using Duet.Shared.Contracts;
using TaskStatus = Duet.Shared.Contracts.TaskStatus;

namespace Duet.Domain.Tests;

public sealed class JointCompletionRulesTests
{
    private static readonly DateTimeOffset UtcNow = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Partner = Guid.NewGuid();

    [Fact]
    public void Joint_StaysOpenUntilEveryAssigneeCompletes()
    {
        var state = new TaskCompletionState(AssigneeMode.Joint, [Owner, Partner], [Owner], UtcNow);

        Assert.Equal(TaskStatus.InProgress, JointCompletionRules.ResolveStatus(state));
        Assert.Null(JointCompletionRules.ResolveCompletedAt(state, UtcNow));
        Assert.False(JointCompletionRules.CanComplete(Owner, state));
        Assert.True(JointCompletionRules.CanComplete(Partner, state));

        var finished = state with { CompletedAssigneeIds = [Owner, Partner] };
        Assert.Equal(TaskStatus.Done, JointCompletionRules.ResolveStatus(finished));
        Assert.Equal(UtcNow, JointCompletionRules.ResolveCompletedAt(finished, UtcNow));
        Assert.False(JointCompletionRules.CanComplete(Partner, finished));
    }

    [Theory]
    [InlineData(AssigneeMode.Self)]
    [InlineData(AssigneeMode.Partner)]
    public void SingleAssignee_CompletesImmediately(AssigneeMode mode)
    {
        var state = new TaskCompletionState(mode, [Owner], [Owner], UtcNow);
        Assert.Equal(TaskStatus.Done, JointCompletionRules.ResolveStatus(state));
    }

    [Fact]
    public void TaskWithoutAssignees_CannotBeDone()
    {
        var state = new TaskCompletionState(AssigneeMode.Joint, [], [], UtcNow);
        Assert.Equal(TaskStatus.Todo, JointCompletionRules.ResolveStatus(state));
    }
}

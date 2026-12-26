using Duet.Shared.Contracts;
using TaskStatus = Duet.Shared.Contracts.TaskStatus;

namespace Duet.Server.Domain;

/// <summary>Снимок состояния исполнителей задачи для проверки закрытия.</summary>
public sealed record TaskCompletionState(
    AssigneeMode Mode,
    IReadOnlyCollection<Guid> Assignees,
    IReadOnlyCollection<Guid> CompletedAssigneeIds,
    DateTimeOffset? CompletedAtUtc);

/// <summary>
/// Joint-задача закрывается только тогда, когда ВСЕ assignees отметили выполнение.
/// Для Self/Partner достаточно отметки единственного исполнителя.
/// </summary>
public static class JointCompletionRules
{
    public static TaskStatus ResolveStatus(TaskCompletionState state)
    {
        if (state.Assignees.Count == 0)
            return TaskStatus.Todo;

        var allCompleted = state.Assignees.All(id => state.CompletedAssigneeIds.Contains(id));
        return allCompleted ? TaskStatus.Done : TaskStatus.InProgress;
    }

    /// <summary>Возвращает момент закрытия задачи по UTC или null, если задача ещё открыта.</summary>
    public static DateTimeOffset? ResolveCompletedAt(TaskCompletionState state, DateTimeOffset utcNow) =>
        ResolveStatus(state) == TaskStatus.Done ? utcNow : null;

    /// <summary>Допустимо ли участнику отметить выполнение своей части.</summary>
    public static bool CanComplete(Guid userId, TaskCompletionState state) =>
        state.Assignees.Contains(userId) && !state.CompletedAssigneeIds.Contains(userId);
}

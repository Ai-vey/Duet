namespace Duet.Shared.Contracts;

/// <summary>Запись о трате пары в рублях.</summary>
public sealed record ExpenseDto(
    Guid Id,
    Guid CoupleId,
    Guid CreatedBy,
    decimal Amount,
    string? Category,
    string? Note,
    DateOnly SpentOn,
    Guid ClientGuid,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Добавление траты; client_guid защищает от дублей при повторе запроса.</summary>
public sealed record ExpenseCreateDto(
    Guid ClientGuid,
    decimal Amount,
    string? Category,
    string? Note,
    DateOnly SpentOn);

/// <summary>Сумма трат по категории за выбранный месяц.</summary>
public sealed record ExpenseCategoryTotalDto(
    string Category,
    decimal Total,
    int Count);

/// <summary>Статистика трат пары за месяц в рублях.</summary>
public sealed record ExpenseSummaryDto(
    int Year,
    int Month,
    decimal Total,
    int Count,
    IReadOnlyList<ExpenseCategoryTotalDto> Categories);

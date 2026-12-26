namespace Duet.Server.Data.Entities;

/// <summary>Запись о трате пары в рублях (statistic по бюджету без лимитов).</summary>
public sealed class Expense
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public Guid CreatedBy { get; set; }
    public decimal Amount { get; set; }
    public string? Category { get; set; }
    public string? Note { get; set; }
    public DateOnly SpentOn { get; set; }
    public Guid ClientGuid { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

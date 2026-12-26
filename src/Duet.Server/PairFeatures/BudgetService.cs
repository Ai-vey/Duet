using Duet.Server.Common;
using Duet.Server.Data;
using Duet.Server.Data.Entities;
using Duet.Server.Hubs;
using Duet.Shared.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Duet.Server.PairFeatures;

/// <summary>Журнал трат пары в рублях и статистика за месяц. Все даты и время — UTC.</summary>
public sealed class BudgetService(DuetDbContext db, IHubContext<DuetHub> hub)
{
    private static DateTimeOffset UtcNow() => DateTimeOffset.UtcNow;

    private async Task TickleAsync(Guid coupleId, Guid entityId, CancellationToken ct) =>
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(
            HubMethods.ExpenseChanged,
            new CoupleFeatureChangedEvent(HubMethods.ExpenseChanged, entityId, UtcNow()), ct);

    public async Task<IReadOnlyList<ExpenseDto>> ListAsync(
        Guid coupleId, int? year, int? month, CancellationToken ct = default)
    {
        var query = db.Expenses.Where(x => x.CoupleId == coupleId && x.DeletedAt == null);
        if (year is { } y && month is { } m)
        {
            var from = new DateOnly(y, m, 1);
            var to = from.AddMonths(1);
            query = query.Where(x => x.SpentOn >= from && x.SpentOn < to);
        }
        return (await query
            .OrderByDescending(x => x.SpentOn).ThenByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .ToListAsync(ct))
            .Select(ToDto).ToList();
    }

    public async Task<ExpenseSummaryDto> SummaryAsync(
        Guid coupleId, int year, int month, CancellationToken ct = default)
    {
        var from = new DateOnly(year, month, 1);
        var to = from.AddMonths(1);
        var rows = await db.Expenses
            .Where(x => x.CoupleId == coupleId && x.DeletedAt == null && x.SpentOn >= from && x.SpentOn < to)
            .Select(x => new { x.Amount, x.Category })
            .ToListAsync(ct);

        var categories = rows
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Category) ? "Без категории" : x.Category.Trim())
            .Select(g => new ExpenseCategoryTotalDto(g.Key, g.Sum(x => x.Amount), g.Count()))
            .OrderByDescending(x => x.Total).ThenBy(x => x.Category)
            .ToList();

        return new ExpenseSummaryDto(year, month, rows.Sum(x => x.Amount), rows.Count, categories);
    }

    public async Task<ServiceResult<ExpenseDto>> CreateAsync(
        Guid coupleId, Guid userId, ExpenseCreateDto req, CancellationToken ct = default)
    {
        var existing = await db.Expenses
            .FirstOrDefaultAsync(x => x.CoupleId == coupleId && x.ClientGuid == req.ClientGuid, ct);
        if (existing is not null) return ServiceResult<ExpenseDto>.Ok(ToDto(existing));

        var now = UtcNow();
        var expense = new Expense
        {
            Id = Guid.NewGuid(),
            CoupleId = coupleId,
            CreatedBy = userId,
            Amount = Math.Round(req.Amount, 2, MidpointRounding.AwayFromZero),
            Category = string.IsNullOrWhiteSpace(req.Category) ? null : req.Category.Trim(),
            Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim(),
            SpentOn = req.SpentOn,
            ClientGuid = req.ClientGuid,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Expenses.Add(expense);
        await db.SaveChangesAsync(ct);
        await TickleAsync(coupleId, expense.Id, ct);
        return ServiceResult<ExpenseDto>.Ok(ToDto(expense));
    }

    public async Task<ServiceResult<ExpenseDto>> DeleteAsync(
        Guid coupleId, Guid id, CancellationToken ct = default)
    {
        var expense = await db.Expenses
            .FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId && x.DeletedAt == null, ct);
        if (expense is null)
            return ServiceResult<ExpenseDto>.Fail(ProblemCodes.NotFound, "Трата не найдена.");
        var now = UtcNow();
        expense.DeletedAt = now;
        expense.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await TickleAsync(coupleId, expense.Id, ct);
        return ServiceResult<ExpenseDto>.Ok(ToDto(expense));
    }

    private static ExpenseDto ToDto(Expense e) =>
        new(e.Id, e.CoupleId, e.CreatedBy, e.Amount, e.Category, e.Note,
            e.SpentOn, e.ClientGuid, e.CreatedAt, e.UpdatedAt);
}

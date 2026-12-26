using Duet.Shared.Contracts;
using FluentValidation;

namespace Duet.Server.Endpoints;

public sealed class SetupValidator : AbstractValidator<SetupRequest>
{
    public SetupValidator()
    {
        RuleFor(x => x.Login).NotEmpty().MinimumLength(3).MaximumLength(64)
            .Matches("^[a-zA-Z0-9._-]+$").WithMessage("Логин: латиница, цифры, . _ -.");
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(256);
        RuleFor(x => x.DeviceId).NotEmpty();
    }
}

public sealed class LoginValidator : AbstractValidator<LoginRequest>
{
    public LoginValidator()
    {
        RuleFor(x => x.Login).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Password).NotEmpty();
        RuleFor(x => x.DeviceId).NotEmpty();
    }
}

public sealed class RefreshValidator : AbstractValidator<RefreshRequest>
{
    public RefreshValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty();
        RuleFor(x => x.DeviceId).NotEmpty();
    }
}

public sealed class PairAcceptValidator : AbstractValidator<PairAcceptRequest>
{
    public PairAcceptValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MinimumLength(8).MaximumLength(32);
        RuleFor(x => x.Login).NotEmpty().MinimumLength(3).MaximumLength(64)
            .Matches("^[a-zA-Z0-9._-]+$").WithMessage("Логин: латиница, цифры, . _ -.");
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(256);
        RuleFor(x => x.DeviceId).NotEmpty();
    }
}

public sealed class ChangePasswordValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(8).MaximumLength(256);
        RuleFor(x => x.CycleRewrap).NotNull();
    }
}

public sealed class TaskUpsertValidator : AbstractValidator<TaskUpsertDto>
{
    public TaskUpsertValidator()
    {
        RuleFor(x => x.ClientGuid).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(512);
        RuleFor(x => x.DueAt).Must(x => x is null || x.Value.Offset == TimeSpan.Zero)
            .WithMessage("due_at должен быть в UTC.");
        RuleFor(x => x.Rrule).MaximumLength(500).When(x => x.Rrule is not null);
    }
}

public sealed class EventUpsertValidator : AbstractValidator<EventUpsertDto>
{
    public EventUpsertValidator()
    {
        RuleFor(x => x.ClientGuid).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(512);
        RuleFor(x => x.StartAt).Must(x => x.Offset == TimeSpan.Zero).WithMessage("start_at должен быть в UTC.");
        RuleFor(x => x.EndAt).Must(x => x is null || x.Value.Offset == TimeSpan.Zero)
            .WithMessage("end_at должен быть в UTC.");
        RuleFor(x => x.Rrule).MaximumLength(500).When(x => x.Rrule is not null);
    }
}

public sealed class SharedListUpsertValidator : AbstractValidator<SharedListUpsertDto>
{
    public SharedListUpsertValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Emoji).MaximumLength(16).When(x => x.Emoji is not null);
        RuleFor(x => x.Color).MaximumLength(24).When(x => x.Color is not null);
    }
}

public sealed class SharedListItemCreateValidator : AbstractValidator<SharedListItemCreateDto>
{
    public SharedListItemCreateValidator()
    {
        RuleFor(x => x.ClientGuid).NotEmpty();
        RuleFor(x => x.Text).NotEmpty().MaximumLength(512);
    }
}

public sealed class SharedListItemUpdateValidator : AbstractValidator<SharedListItemUpdateDto>
{
    public SharedListItemUpdateValidator()
    {
        RuleFor(x => x.Text).MaximumLength(512).When(x => x.Text is not null);
        RuleFor(x => x.BaseVersion).GreaterThan(0);
    }
}

public sealed class HugCreateValidator : AbstractValidator<HugCreateDto>
{
    public HugCreateValidator()
    {
        RuleFor(x => x.ClientGuid).NotEmpty();
        RuleFor(x => x.Note).MaximumLength(240).When(x => x.Note is not null);
    }
}

public sealed class YearCapsuleCreateValidator : AbstractValidator<YearCapsuleCreateDto>
{
    public YearCapsuleCreateValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(2000, 2100);
        RuleFor(x => x.EncryptedArchive).NotNull().Must(x => x.Length >= 28 && x.Length <= 512 * 1024 * 1024)
            .WithMessage("Зашифрованный архив должен быть от 28 байт до 512 МБ.");
        RuleFor(x => x.Sha256).Matches("^[0-9a-fA-F]{64}$");
    }
}

public sealed class MessageUpsertValidator : AbstractValidator<MessageUpsertDto>
{
    public MessageUpsertValidator()
    {
        RuleFor(x => x.ClientGuid).NotEmpty();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Body).MaximumLength(8000).When(x => x.Body is not null);
        RuleFor(x => x.Body).NotEmpty().When(x => x.Kind == MessageKind.Text);
    }
}

public sealed class MessageEditValidator : AbstractValidator<MessageEditDto>
{
    public MessageEditValidator()
    {
        RuleFor(x => x.Body).NotEmpty().MaximumLength(8000);
        RuleFor(x => x.BaseVersion).GreaterThan(0);
    }
}

public sealed class ReactionUpsertValidator : AbstractValidator<ReactionUpsertDto>
{
    public ReactionUpsertValidator() => RuleFor(x => x.Emoji).NotEmpty().MaximumLength(16);
}

public sealed class PinValidator : AbstractValidator<PinDto>
{
    public PinValidator() => RuleFor(x => x.MessageId).NotEmpty();
}

public sealed class CycleProfileUpsertValidator : AbstractValidator<CycleProfileUpsertDto>
{
    public CycleProfileUpsertValidator()
    {
        RuleFor(x => x.EncPayload).Must(x => x is { Length: > 0 and <= 256 * 1024 });
        RuleFor(x => x.Salt).Must(x => x is { Length: >= 16 and <= 64 });
        RuleFor(x => x.WrappedDek).Must(x => x is { Length: >= 28 and <= 128 });
        RuleFor(x => x.KeyVersion).GreaterThan(0);
        RuleFor(x => x.BaseVersion).GreaterThanOrEqualTo(0);
        RuleFor(x => x.RecoveryWrappedDek).NotEmpty().When(x => x.RecoverySalt is { Length: > 0 });
        RuleFor(x => x.RecoverySalt).Must(x => x is { Length: >= 16 })
            .When(x => x.RecoveryWrappedDek is { Length: > 0 });
    }
}

public sealed class CycleEntryUpsertValidator : AbstractValidator<CycleEntryUpsertDto>
{
    public CycleEntryUpsertValidator()
    {
        RuleFor(x => x.ClientGuid).NotEmpty();
        RuleFor(x => x.EncPayload).Must(x => x is { Length: > 0 and <= 256 * 1024 });
    }
}

public sealed class CycleShareUpsertValidator : AbstractValidator<CycleShareUpsertDto>
{
    public CycleShareUpsertValidator()
    {
        RuleFor(x => x.Level).IsInEnum();
        RuleFor(x => x.EncPayload).NotEmpty().When(x => x.Level != CycleShareLevel.None);
        RuleFor(x => x.EncPayload).Null().When(x => x.Level == CycleShareLevel.None);
        RuleFor(x => x.BaseVersion).GreaterThanOrEqualTo(0);
    }
}

public sealed class UploadInitValidator : AbstractValidator<UploadInitRequest>
{
    public UploadInitValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Mime).NotEmpty().MaximumLength(128);
        RuleFor(x => x.SizeBytes).GreaterThan(0);
        RuleFor(x => x.ExpectedSha256).Must(x => x is null || x.Length == 32)
            .WithMessage("ExpectedSha256 должен быть 32 байта.");
    }
}

public sealed class AdminQuotaUpdateValidator : AbstractValidator<AdminQuotaUpdateDto>
{
    public AdminQuotaUpdateValidator() => RuleFor(x => x.MediaQuotaBytes).GreaterThan(0);
}

public sealed class AdminBackupScheduleValidator : AbstractValidator<AdminBackupScheduleDto>
{
    public AdminBackupScheduleValidator() => RuleFor(x => x.HourUtc).InclusiveBetween(0, 23);
}

public sealed class AdminBroadcastPushValidator : AbstractValidator<AdminBroadcastPushRequest>
{
    public AdminBroadcastPushValidator() => RuleFor(x => x.Reason).MaximumLength(64);
}

public sealed class ExpenseCreateValidator : AbstractValidator<ExpenseCreateDto>
{
    public ExpenseCreateValidator()
    {
        RuleFor(x => x.ClientGuid).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0).LessThanOrEqualTo(1_000_000_000m);
        RuleFor(x => x.Category).MaximumLength(64);
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.SpentOn).Must(x => x.Year is >= 2000 and <= 2100);
    }
}

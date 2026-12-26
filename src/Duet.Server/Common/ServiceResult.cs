namespace Duet.Server.Common;

/// <summary>Результат доменной операции без выброса исключений для ожидаемых ошибок.</summary>
public sealed record ServiceResult<T>(T? Value, string? ErrorCode = null, string? Detail = null)
{
    public bool IsValid => ErrorCode is null;
    public static ServiceResult<T> Ok(T value) => new(value);
    public static ServiceResult<T> Fail(string code, string detail) => new(default, code, detail);
}

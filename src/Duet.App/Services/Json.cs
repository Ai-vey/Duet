using System.Text.Json;
using System.Text.Json.Serialization;

namespace Duet.App.Services;

/// <summary>Единые настройки JSON: camelCase, как у сервера.</summary>
internal static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}

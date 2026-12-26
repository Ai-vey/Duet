using Duet.Shared;

namespace Duet.Domain.Tests;

/// <summary>Проверки валидации адреса сервера (защита от UriFormatException и неверного ввода).</summary>
public sealed class ServerUrlRulesTests
{
    [Theory]
    [InlineData("https://192.168.1.10:7266")]
    [InlineData("https://100.64.0.10:7266")]
    [InlineData("https://duet.example.com:7266/")]
    [InlineData("http://10.0.2.2:7266")]
    [InlineData("https://[::1]:7266")]
    public void ValidUrlsAccepted(string url) => Assert.True(ServerUrlRules.IsValid(url));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("https://100.64.0.10:7266:1234")]
    [InlineData("https://host:99999")]
    [InlineData("ftp://host:7266")]
    [InlineData("not-a-url")]
    [InlineData("https://user:pass@host:7266")]
    [InlineData("https://host:7266/path?x=1")]
    public void InvalidUrlsRejected(string? url) => Assert.False(ServerUrlRules.IsValid(url));

    [Fact]
    public void NormalizeTrimsWhitespaceAndTrailingSlash() =>
        Assert.Equal("https://100.64.0.10:7266", ServerUrlRules.Normalize("  https://100.64.0.10:7266/  "));
}

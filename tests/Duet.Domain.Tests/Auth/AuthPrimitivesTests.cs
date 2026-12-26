using System.Security.Cryptography;
using Duet.Server.Auth;
using Duet.Server.Common;
using Duet.Server.Domain;

namespace Duet.Domain.Tests.Auth;

public sealed class AuthPrimitivesTests
{
    private static readonly string Password = "pw-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    [Fact]
    public void Argon2id_ShouldVerifyOnlyCorrectPassword()
    {
        var phc = Argon2PasswordHasher.Hash(Password);
        Assert.StartsWith("$argon2id$v=19$m=65536,t=3,p=1$", phc);
        Assert.True(Argon2PasswordHasher.Verify(Password, phc));
        Assert.False(Argon2PasswordHasher.Verify("other-" + Password, phc));
        Assert.False(Argon2PasswordHasher.Verify(Password, "malformed"));
    }

    [Fact]
    public void InviteCode_IsUnambiguousAndTokensAreUnique()
    {
        var code = TokenHasher.NewInviteCode();
        Assert.Equal(12, code.Length);
        Assert.DoesNotContain('0', code);
        Assert.DoesNotContain('O', code);
        Assert.DoesNotContain('1', code);
        Assert.DoesNotContain('I', code);
        Assert.NotEqual(TokenHasher.NewOpaqueToken(), TokenHasher.NewOpaqueToken());
        Assert.Equal(TokenHasher.Sha256(code), TokenHasher.Sha256(code));
    }

    [Fact]
    public void Cursor_RoundTripAndInvalidInput()
    {
        var time = new DateTimeOffset(2026, 12, 24, 12, 30, 0, TimeSpan.Zero);
        var id = Guid.NewGuid();
        var encoded = CursorCodec.Encode(time, id);

        Assert.True(CursorCodec.TryDecode(encoded, out var decodedTime, out var decodedId));
        Assert.Equal(time, decodedTime);
        Assert.Equal(id, decodedId);
        Assert.False(CursorCodec.TryDecode("not-a-cursor", out _, out _));
    }

    [Fact]
    public void Lockout_TriggersAfterMaxFailuresAndExpires()
    {
        var now = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        var (count, lockUntil) = LockoutRules.RegisterFailure(0, 5, 15, now);
        Assert.Equal(1, count);
        Assert.Null(lockUntil);

        for (var i = 0; i < 3; i++)
        {
            (count, lockUntil) = LockoutRules.RegisterFailure(count, 5, 15, now);
            Assert.Null(lockUntil);
        }
        Assert.Equal(4, count);

        var (c5, l5) = LockoutRules.RegisterFailure(count, 5, 15, now);
        Assert.Equal(0, c5);
        Assert.Equal(now.AddMinutes(15), l5);
        Assert.True(LockoutRules.IsLocked(l5, now.AddMinutes(1)));
        Assert.False(LockoutRules.IsLocked(l5, now.AddMinutes(16)));
    }
}

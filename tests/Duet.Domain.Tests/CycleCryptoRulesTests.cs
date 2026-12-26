using System.Security.Cryptography;
using System.Text;
using Duet.Shared.Crypto;

namespace Duet.Domain.Tests;

public sealed class CycleCryptoRulesTests
{
    // Уменьшенные параметры только для скорости юнит-тестов; боевые дефолты в Argon2Parameters.
    private static readonly Argon2Parameters Fast = new(MemoryKiB: 1024, Iterations: 1, Parallelism: 1);

    private static readonly string Password = "pw-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private static readonly string Recovery = "rc-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    [Fact]
    public void WrapAndUnwrap_WithPasswordAndRecoveryCode_RoundTrip()
    {
        var material = CycleCryptoRules.Create(Password, Recovery, Fast);

        Assert.Equal(CycleCryptoRules.WrappedDekBytes, material.WrappedDek.Length);
        Assert.Equal(CycleCryptoRules.WrappedDekBytes, material.RecoveryWrappedDek.Length);
        Assert.NotEqual(material.Salt, material.RecoverySalt);
        Assert.NotEqual(material.Dek, material.WrappedDek);

        Assert.Equal(material.Dek, CycleCryptoRules.UnwrapWithPassword(material.WrappedDek, material.Salt, Password, Fast));
        Assert.Equal(material.Dek,
            CycleCryptoRules.UnwrapWithRecoveryCode(material.RecoveryWrappedDek, material.RecoverySalt, Recovery, Fast));
    }

    [Fact]
    public void WrongPasswordOrRecoveryCode_FailsAuthentication()
    {
        var material = CycleCryptoRules.Create(Password, Recovery, Fast);

        Assert.Throws<AuthenticationTagMismatchException>(() =>
            CycleCryptoRules.UnwrapWithPassword(material.WrappedDek, material.Salt, "wrong-password", Fast));
        Assert.Throws<AuthenticationTagMismatchException>(() =>
            CycleCryptoRules.UnwrapWithRecoveryCode(material.RecoveryWrappedDek, material.RecoverySalt, "wrong-code", Fast));
    }

    [Fact]
    public void Payload_RoundTrip_AndTamperDetection()
    {
        var material = CycleCryptoRules.Create(Password, Recovery, Fast);
        var plaintext = Encoding.UTF8.GetBytes("{\"start\":\"2026-12-01\",\"flow\":\"medium\"}");

        var enc = CycleCryptoRules.EncryptPayload(material.Dek, plaintext);
        Assert.NotEqual(plaintext, enc);
        Assert.Equal(plaintext, CycleCryptoRules.DecryptPayload(material.Dek, enc));

        var tampered = (byte[])enc.Clone();
        tampered[^1] ^= 0x01;
        Assert.Throws<AuthenticationTagMismatchException>(() => CycleCryptoRules.DecryptPayload(material.Dek, tampered));

        Assert.Throws<CryptographicException>(() => CycleCryptoRules.DecryptPayload(material.Dek, [1, 2, 3]));
    }

    [Fact]
    public void RewrapForNewPassword_PreservesDekAndInvalidatesOldPassword()
    {
        var original = CycleCryptoRules.Create(Password, Recovery, Fast);
        var rewrapped = CycleCryptoRules.Wrap(original.Dek, "new-password", "new-recovery", Fast, keyVersion: 2);

        Assert.Equal(2, rewrapped.KeyVersion);
        Assert.Equal(original.Dek, CycleCryptoRules.UnwrapWithPassword(rewrapped.WrappedDek, rewrapped.Salt, "new-password", Fast));
        Assert.Throws<AuthenticationTagMismatchException>(() =>
            CycleCryptoRules.UnwrapWithPassword(rewrapped.WrappedDek, rewrapped.Salt, Password, Fast));
        Assert.Throws<AuthenticationTagMismatchException>(() =>
            CycleCryptoRules.UnwrapWithPassword(original.WrappedDek, original.Salt, "new-password", Fast));
    }

    [Fact]
    public void ProductionArgon2Parameters_Work()
    {
        var material = CycleCryptoRules.Create(Password, Recovery);
        Assert.Equal(material.Dek,
            CycleCryptoRules.UnwrapWithPassword(material.WrappedDek, material.Salt, Password));
    }
}

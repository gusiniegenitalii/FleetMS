using Fleet.Core;
using Fleet.Presentation;
using Isopoh.Cryptography.Argon2;

namespace Fleet.Tests;

public class PasswordsTests
{
    private const string Good = "correct horse battery";

    [Fact]
    public void S1_7_Hash_is_an_argon2id_phc_string_with_the_required_parameters()
    {
        var hash = Passwords.Hash(Good);

        Assert.StartsWith("$argon2id$v=19$m=19456,t=2,p=1$", hash, StringComparison.Ordinal);
        var parts = hash.Split('$');
        Assert.Equal(6, parts.Length);
        Assert.Equal(16, Decode(parts[4]).Length);
        Assert.Equal(32, Decode(parts[5]).Length);
    }

    private static byte[] Decode(string unpadded)
    {
        var text = unpadded.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(text.PadRight(text.Length + ((4 - (text.Length % 4)) % 4), '='));
    }

    [Fact]
    public void S1_7_The_same_password_gets_a_different_hash_every_time()
    {
        Assert.NotEqual(Passwords.Hash(Good), Passwords.Hash(Good));
    }

    [Fact]
    public void S1_7_Verify_accepts_the_right_password_and_rejects_others()
    {
        var hash = Passwords.Hash(Good);

        Assert.True(Passwords.Verify(hash, Good));
        Assert.False(Passwords.Verify(hash, Good + "x"));
        Assert.False(Passwords.Verify(hash, string.Empty));
        Assert.False(Passwords.Verify(hash, Good.ToUpperInvariant()));
    }

    [Fact]
    public void S1_7_Unicode_passwords_round_trip()
    {
        const string password = "p\u00E4ssw\u00F6rd-\u0434\u043B\u044F-\U0001F600-12";

        var hash = Passwords.Hash(password);

        Assert.True(Passwords.Verify(hash, password));
        Assert.False(Passwords.Verify(hash, "passw0rd-different-12"));
    }

    [Fact]
    public void S1_7_Verify_works_for_hashes_made_with_other_parameters()
    {
        var weaker = Argon2.Hash(Good, timeCost: 1, memoryCost: 1024, parallelism: 1, type: Argon2Type.HybridAddressing);
        var stronger = Argon2.Hash(Good, timeCost: 3, memoryCost: 4096, parallelism: 2, type: Argon2Type.HybridAddressing);

        Assert.True(Passwords.Verify(weaker, Good));
        Assert.False(Passwords.Verify(weaker, "wrong password here"));
        Assert.True(Passwords.Verify(stronger, Good));
        Assert.False(Passwords.Verify(stronger, "wrong password here"));
    }

    [Fact]
    public void S1_7_Garbage_in_the_database_does_not_verify_and_does_not_throw()
    {
        Assert.False(Passwords.Verify("not a hash", Good));
        Assert.False(Passwords.Verify(string.Empty, Good));
        Assert.False(Passwords.Verify("$argon2id$v=19$m=1,t=1,p=1$bad$bad", Good));
    }

    [Fact]
    public void S1_7_The_dummy_hash_is_a_valid_hash_with_the_production_parameters()
    {
        Assert.StartsWith("$argon2id$v=19$m=19456,t=2,p=1$", Passwords.DummyHash, StringComparison.Ordinal);
        Assert.Same(Passwords.DummyHash, Passwords.DummyHash);
        Assert.False(Passwords.Verify(Passwords.DummyHash, Good));
    }

    [Fact]
    public void S1_7_Null_arguments_are_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => Passwords.Hash(null!));
        Assert.Throws<ArgumentNullException>(() => Passwords.Verify(null!, Good));
        Assert.Throws<ArgumentNullException>(() => Passwords.Verify("x", null!));
    }

    [Theory]
    [InlineData(11, ErrorCode.PasswordTooShort)]
    [InlineData(129, ErrorCode.PasswordTooLong)]
    public void S1_7_Lengths_outside_twelve_to_one_hundred_twenty_eight_are_rejected(int length, ErrorCode expected)
    {
        var result = Validation.Password(new string('x', length));
        Assert.False(result.IsOk);
        Assert.Equal(expected, result.Error!.Value);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(128)]
    public void S1_7_Boundary_lengths_are_accepted_and_hash_fine(int length)
    {
        var password = new string('x', length);
        Assert.True(Validation.Password(password).IsOk);
        Assert.True(Passwords.Verify(Passwords.Hash(password), password));
    }
}

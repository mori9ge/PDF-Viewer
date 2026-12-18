using System.Security.Cryptography;
using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>
/// Decision 133: key, hash and password buffers of the AES-256 encryption are overwritten after use, also when an
/// exception ends the work. Observed through the random source (the file key is its first request) and the test hook
/// <see cref="Aes256Encryption.ClearedForTest"/> (thread-static: only buffers of this test's own thread).
/// </summary>
public class KeyBufferTests
{
    private static bool AllZero(byte[] buffer) => buffer.All(b => b == 0);

    /// <summary>Random bytes like the real source; remembers every array it handed out.</summary>
    private sealed class RecordingRandom
    {
        public List<byte[]> Given { get; } = new();

        public int? FailAt { get; init; }

        public byte[] Next(int count)
        {
            if (FailAt == Given.Count)
            {
                throw new CryptographicException("test: no more random bytes");
            }

            var bytes = RandomNumberGenerator.GetBytes(count);
            Given.Add(bytes);
            return bytes;
        }

        public byte[] FileKey => Given[0];
    }

    private static List<byte[]> CollectCleared(Action action)
    {
        var cleared = new List<byte[]>();
        Aes256Encryption.ClearedForTest = cleared.Add;
        try
        {
            action();
        }
        finally
        {
            Aes256Encryption.ClearedForTest = null;
        }

        return cleared;
    }

    [Fact]
    public void The_file_key_is_kept_until_dispose_and_overwritten_then()
    {
        var random = new RecordingRandom();
        var encryption = Aes256Encryption.Create("geheim", "geheim", Aes256Encryption.AllPermissions, random.Next);
        Assert.Equal(32, random.FileKey.Length);
        Assert.False(AllZero(random.FileKey)); // still needed for every object of the file

        var data = "Seite 1"u8.ToArray();
        Assert.Equal(data, encryption.Decrypt(encryption.Encrypt(data, 1, 0)));

        encryption.Dispose();

        Assert.True(AllZero(random.FileKey));
        Assert.Throws<ObjectDisposedException>(() => encryption.Encrypt(data, 1, 0));
        encryption.Dispose(); // twice is fine
    }

    [Fact]
    public void Passwords_intermediate_keys_and_round_buffers_are_zero_after_create()
    {
        var random = new RecordingRandom();
        Aes256Encryption? encryption = null;
        var cleared = CollectCleared(() => encryption = Aes256Encryption.Create("Benutzer", "Besitzer-1", Aes256Encryption.AllPermissions, random.Next));
        using var _ = encryption;

        Assert.All(cleared, b => Assert.True(AllZero(b)));
        Assert.Contains(cleared, b => b.Length == "Benutzer".Length); // the prepared user password
        Assert.Contains(cleared, b => b.Length == "Besitzer-1".Length); // the prepared owner password
        Assert.Equal(5, cleared.Count(b => b.Length == 16)); // the AES key of each of the four hashes and the plain /Perms
        Assert.Equal(4, cleared.Count(b => b.Length == 64)); // K of each hash
        Assert.Equal(4, cleared.Count(b => b.Length == 32)); // the four hash results, two of them the keys for /UE and /OE
        Assert.DoesNotContain(cleared, b => ReferenceEquals(b, random.FileKey)); // the file key lives on in the object
        Assert.False(AllZero(random.FileKey));
    }

    [Fact]
    public void Everything_is_overwritten_when_create_fails()
    {
        // The random source fails at the 4 random bytes of /Perms: after the file key and all hashes.
        var random = new RecordingRandom { FailAt = 5 };
        List<byte[]> cleared = null!;

        cleared = CollectCleared(() => Assert.Throws<CryptographicException>(() => Aes256Encryption.Create("geheim", "geheim", Aes256Encryption.AllPermissions, random.Next)));

        Assert.True(AllZero(random.FileKey));
        Assert.Contains(cleared, b => ReferenceEquals(b, random.FileKey));
        Assert.All(cleared, b => Assert.True(AllZero(b)));
        Assert.Contains(cleared, b => b.Length == "geheim".Length);
    }

    [Fact]
    public void A_password_that_is_too_long_is_overwritten_before_the_exception()
    {
        var cleared = CollectCleared(() => Assert.Throws<PasswordTooLongException>(() => Aes256Encryption.PreparePassword(new string('x', 128))));

        var buffer = Assert.Single(cleared);
        Assert.Equal(128, buffer.Length);
        Assert.True(AllZero(buffer));
    }

    [Fact]
    public void The_owner_password_too_long_overwrites_the_user_password_already_prepared()
    {
        var random = new RecordingRandom();
        var cleared = CollectCleared(() => Assert.Throws<PasswordTooLongException>(() => Aes256Encryption.Create("geheim", new string('x', 200), Aes256Encryption.AllPermissions, random.Next)));

        Assert.Empty(random.Given); // no key drawn
        Assert.Contains(cleared, b => b.Length == "geheim".Length && AllZero(b));
    }

    [Fact]
    public void Hash_overwrites_its_round_buffers_and_still_gives_the_same_result()
    {
        var password = "geheim"u8.ToArray();
        var salt = RandomNumberGenerator.GetBytes(8);
        var u = RandomNumberGenerator.GetBytes(48);
        byte[] hash = null!;

        var cleared = CollectCleared(() => hash = Aes256Encryption.Hash(password, salt, u));

        Assert.Equal(EncryptionReferenceTests.ReferenceHash(password, salt, u), hash);
        Assert.False(AllZero(hash)); // the result belongs to the caller
        Assert.Equal(4, cleared.Count); // K, K1, E, AES key
        Assert.All(cleared, b => Assert.True(AllZero(b)));
        Assert.Equal(2, cleared.Count(b => b.Length == (password.Length + 64 + u.Length) * 64));
        Assert.Equal("geheim"u8.ToArray(), password); // the caller's input is untouched
    }
}

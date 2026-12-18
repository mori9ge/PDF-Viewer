using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace PdfViewer.Core.Security;

/// <summary>How the strings and streams of one object are encrypted, and the /Encrypt dictionary that describes it.</summary>
public interface IPdfEncryption
{
    /// <summary>The /Encrypt dictionary (written unencrypted).</summary>
    PdfDict EncryptDictionary { get; }

    /// <summary>The first /ID entry the key depends on (revisions 2–4); null: keep the file's /ID or make one.</summary>
    byte[]? DocumentId => null;

    /// <summary>Encrypts the data of a string or stream of object <paramref name="number"/>/<paramref name="generation"/>.</summary>
    byte[] Encrypt(byte[] data, int number, int generation);
}

/// <summary>
/// The standard security handler, revision 6 (AES-256, ISO 32000-2, 7.6.4), for writing (L4c, decision 94): a random
/// 256-bit file key; /U and /O from the passwords with the hash of algorithm 2.B (SHA-256/384/512 and AES-128 rounds);
/// /UE and /OE hold the file key wrapped with AES-256 (algorithms 8 and 9); /Perms the permissions (algorithm 10).
/// Strings and streams are AES-256-CBC with a random IV in front and PKCS#7 padding (7.6.3). Only .NET cryptography.
/// <para>
/// Passwords: prepared like SASLprep (<see cref="PasswordRules.Prepare"/>), UTF-8, at most 127 bytes (7.6.4.3.3); longer
/// ones are refused (decision 131). No permissions matrix: all permissions are granted (/P = -4), the owner password is
/// the user password.
/// </para>
/// <para>
/// Key material (decision 133): every secret array (password bytes, intermediate keys, the buffers of each round of
/// algorithm 2.B, the plain /Perms block, the file key) is overwritten with <see cref="CryptographicOperations.ZeroMemory"/>
/// as soon as it is no longer needed, also when an exception ends the work (try/finally). The file key lives until
/// <see cref="Dispose"/>; dispose the encryption right after the file is written. Strings (the password itself) cannot be
/// overwritten.
/// </para>
/// </summary>
public sealed class Aes256Encryption : IPdfEncryption, IDisposable
{
    /// <summary>All permissions (bits 1 and 2 must be 0, ISO 32000-2 table 22).</summary>
    public const int AllPermissions = -4;

    private readonly byte[] _fileKey;
    private bool _disposed;

    private Aes256Encryption(byte[] fileKey, PdfDict dictionary)
    {
        _fileKey = fileKey;
        EncryptDictionary = dictionary;
    }

    /// <summary>Tests: called on the creating thread with every secret buffer right after it was overwritten.</summary>
    [ThreadStatic]
    internal static Action<byte[]>? ClearedForTest;

    public PdfDict EncryptDictionary { get; }

    /// <summary>A new encryption with a random key. <paramref name="ownerPassword"/> null: same as the user password.</summary>
    public static Aes256Encryption Create(string userPassword, string? ownerPassword = null, int permissions = AllPermissions) =>
        Create(userPassword, ownerPassword ?? userPassword, permissions, RandomNumberGenerator.GetBytes);

    /// <summary>
    /// With a given source of random bytes (tests: known values). The first request (32 bytes) is the file key, which the
    /// new object takes over; it is overwritten by <see cref="Dispose"/>, or here if creating fails.
    /// </summary>
    public static Aes256Encryption Create(string userPassword, string ownerPassword, int permissions, Func<int, byte[]> random)
    {
        ArgumentNullException.ThrowIfNull(userPassword);
        ArgumentNullException.ThrowIfNull(ownerPassword);
        ArgumentNullException.ThrowIfNull(random);
        byte[]? user = null, owner = null, fileKey = null, userCheck = null, userKey = null, ownerCheck = null, ownerKey = null, perms = null;
        var created = false;
        try
        {
            user = PreparePassword(userPassword);
            owner = PreparePassword(ownerPassword);
            fileKey = random(32);

            // Algorithm 8: /U = hash(user, validation salt) + validation salt + key salt; /UE = file key wrapped.
            var userValidationSalt = random(8);
            var userKeySalt = random(8);
            userCheck = Hash(user, userValidationSalt, Array.Empty<byte>());
            var u = Concat(userCheck, userValidationSalt, userKeySalt);
            userKey = Hash(user, userKeySalt, Array.Empty<byte>());
            var ue = AesNoPadding(userKey, fileKey);

            // Algorithm 9: the same for the owner, with /U as additional input.
            var ownerValidationSalt = random(8);
            var ownerKeySalt = random(8);
            ownerCheck = Hash(owner, ownerValidationSalt, u);
            var o = Concat(ownerCheck, ownerValidationSalt, ownerKeySalt);
            ownerKey = Hash(owner, ownerKeySalt, u);
            var oe = AesNoPadding(ownerKey, fileKey);

            // Algorithm 10: /Perms = AES-256-ECB(P (little endian, extended to 64 bit) + 'T' + "adb" + 4 random bytes).
            perms = new byte[16];
            BinaryPrimitives.WriteInt32LittleEndian(perms, permissions);
            perms[4] = perms[5] = perms[6] = perms[7] = 0xFF;
            perms[8] = (byte)'T';
            perms[9] = (byte)'a';
            perms[10] = (byte)'d';
            perms[11] = (byte)'b';
            random(4).CopyTo(perms, 12);
            byte[] encryptedPerms;
            using (var aes = Aes.Create())
            {
                aes.Key = fileKey;
#pragma warning disable CA5358 // ISO 32000-2 algorithm 10 prescribes ECB for the single /Perms block.
                encryptedPerms = aes.EncryptEcb(perms, PaddingMode.None);
#pragma warning restore CA5358
            }

            var filter = new PdfDict(new()
            {
                new("/Type", new PdfName("/CryptFilter")),
                new("/CFM", new PdfName("/AESV3")),
                new("/AuthEvent", new PdfName("/DocOpen")),
                new("/Length", new PdfRaw("32")),
            });
            var dictionary = new PdfDict(new()
            {
                new("/Filter", new PdfName("/Standard")),
                new("/V", new PdfRaw("5")),
                new("/R", new PdfRaw("6")),
                new("/Length", new PdfRaw("256")),
                new("/CF", new PdfDict(new() { new("/StdCF", filter) })),
                new("/StmF", new PdfName("/StdCF")),
                new("/StrF", new PdfName("/StdCF")),
                new("/P", new PdfRaw(permissions.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                new("/U", new PdfString(u)),
                new("/O", new PdfString(o)),
                new("/UE", new PdfString(ue)),
                new("/OE", new PdfString(oe)),
                new("/Perms", new PdfString(encryptedPerms)),
                new("/EncryptMetadata", new PdfRaw("true")),
            });
            var encryption = new Aes256Encryption(fileKey, dictionary);
            created = true;
            return encryption;
        }
        finally
        {
            Clear(user, owner, userCheck, userKey, ownerCheck, ownerKey, perms);
            if (!created)
            {
                Clear(fileKey);
            }
        }
    }

    /// <summary>AES-256-CBC with a random IV in front and PKCS#7 padding (revision 6 uses the file key for every object).</summary>
    public byte[] Encrypt(byte[] data, int number, int generation)
    {
        ArgumentNullException.ThrowIfNull(data);
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var aes = Aes.Create();
        aes.Key = _fileKey;
        var iv = RandomNumberGenerator.GetBytes(16);
        return Concat(iv, aes.EncryptCbc(data, iv, PaddingMode.PKCS7));
    }

    /// <summary>Decrypts what <see cref="Encrypt"/> wrote (tests).</summary>
    public byte[] Decrypt(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var aes = Aes.Create();
        aes.Key = _fileKey;
        return aes.DecryptCbc(data.AsSpan(16), data.AsSpan(0, 16), PaddingMode.PKCS7);
    }

    /// <summary>Overwrites the file key (decision 133); <see cref="Encrypt"/> is not possible afterwards.</summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            Clear(_fileKey);
        }
    }

    /// <summary>
    /// The password as the security handler uses it (7.6.4.3.3): prepared like SASLprep (<see cref="PasswordRules.Prepare"/>),
    /// UTF-8. Longer than 127 bytes: <see cref="PasswordTooLongException"/> (decision 131); the caller overwrites the result.
    /// </summary>
    public static byte[] PreparePassword(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var bytes = Encoding.UTF8.GetBytes(PasswordRules.Prepare(password));
        if (bytes.Length > PasswordRules.MaxBytes)
        {
            Clear(bytes);
            throw new PasswordTooLongException(bytes.Length); // decision 131: refused, never cut
        }

        return bytes;
    }

    /// <summary>
    /// Algorithm 2.B (ISO 32000-2, 7.6.4.3.4): the hash of password, salt and (for the owner) /U. The caller overwrites
    /// the result if it is secret. The working buffers (K, the 64 repetitions K1, E, the AES key) are allocated once at
    /// their largest size and overwritten at the end, also after an exception (decision 133).
    /// </summary>
    public static byte[] Hash(byte[] password, byte[] salt, byte[] userKey)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(salt);
        ArgumentNullException.ThrowIfNull(userKey);
        var largestBlock = password.Length + 64 + userKey.Length; // K is 32, 48 or 64 bytes
        var k = new byte[64];
        var k1 = new byte[largestBlock * 64];
        var e = new byte[largestBlock * 64];
        var aesKey = new byte[16];
        try
        {
            int kLength;
            using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                sha.AppendData(password);
                sha.AppendData(salt);
                sha.AppendData(userKey);
                kLength = sha.GetHashAndReset(k);
            }

            for (var round = 0; ;)
            {
                // K1 = 64 × (password + K + /U); E = AES-128-CBC(key = K[0..16], IV = K[16..32], no padding).
                var blockLength = password.Length + kLength + userKey.Length;
                var block = k1.AsSpan(0, blockLength);
                password.CopyTo(block);
                k.AsSpan(0, kLength).CopyTo(block[password.Length..]);
                userKey.CopyTo(block[(password.Length + kLength)..]);
                for (var i = 1; i < 64; i++)
                {
                    block.CopyTo(k1.AsSpan(i * blockLength));
                }

                k.AsSpan(0, 16).CopyTo(aesKey);
                int written;
                using (var aes = Aes.Create())
                {
                    aes.Key = aesKey;
                    written = aes.EncryptCbc(k1.AsSpan(0, blockLength * 64), k.AsSpan(16, 16), e, PaddingMode.None);
                }

                // The first 16 bytes of E as a big-endian number modulo 3 (256 ≡ 1 mod 3: the sum of the bytes).
                var sum = 0;
                for (var i = 0; i < 16; i++)
                {
                    sum += e[i];
                }

                var encrypted = e.AsSpan(0, written);
                kLength = (sum % 3) switch
                {
                    0 => SHA256.HashData(encrypted, k),
                    1 => SHA384.HashData(encrypted, k),
                    _ => SHA512.HashData(encrypted, k),
                };
                round++;
                if (round >= 64 && encrypted[^1] <= round - 32)
                {
                    return k[..32];
                }
            }
        }
        finally
        {
            Clear(k, k1, e, aesKey);
        }
    }

    private static byte[] AesNoPadding(byte[] key, byte[] data)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        return aes.EncryptCbc(data, new byte[16], PaddingMode.None);
    }

    private static void Clear(params byte[]?[] buffers)
    {
        foreach (var buffer in buffers)
        {
            if (buffer is not null)
            {
                CryptographicOperations.ZeroMemory(buffer);
                ClearedForTest?.Invoke(buffer);
            }
        }
    }

    private static byte[] Concat(params byte[][] parts)
    {
        var result = new byte[parts.Sum(p => p.Length)];
        var offset = 0;
        foreach (var p in parts)
        {
            p.CopyTo(result, offset);
            offset += p.Length;
        }

        return result;
    }
}

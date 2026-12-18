using System.Security.Cryptography;
using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Test files only: the older standard security handler revisions 2–4 (ISO 32000-1, 7.6.3, algorithms 1–5) for
/// <see cref="PdfEncryptor"/>, so the tests can build RC4-40, RC4-128 and AES-128 files that PDFium must open. The app
/// itself only writes AES-256 (<see cref="Aes256Encryption"/>); MD5 and RC4 stay out of the product.
/// </summary>
#pragma warning disable CA5351 // MD5 and RC4 are what these old PDF revisions prescribe; test files only.
internal sealed class LegacyEncryption : IPdfEncryption
{
    private static readonly byte[] Padding =
    {
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    };

    private readonly byte[] _key;
    private readonly bool _aes;

    public enum Kind
    {
        Rc4Bits40,
        Rc4Bits128,
        Aes128,
    }

    public LegacyEncryption(Kind kind, string userPassword, string ownerPassword, int permissions, byte[] id)
    {
        var revision = kind switch { Kind.Rc4Bits40 => 2, Kind.Rc4Bits128 => 3, _ => 4 };
        var length = kind == Kind.Rc4Bits40 ? 5 : 16;
        _aes = kind == Kind.Aes128;
        DocumentId = id;
        var user = Pad(userPassword);
        var owner = Pad(ownerPassword.Length > 0 ? ownerPassword : userPassword);

        // Algorithm 3: /O.
        var ownerKey = MD5.HashData(owner);
        if (revision >= 3)
        {
            for (var i = 0; i < 50; i++)
            {
                ownerKey = MD5.HashData(ownerKey[..length]);
            }
        }

        ownerKey = ownerKey[..length];
        var o = Rc4(ownerKey, user);
        if (revision >= 3)
        {
            for (var i = 1; i <= 19; i++)
            {
                o = Rc4(ownerKey.Select(b => (byte)(b ^ i)).ToArray(), o);
            }
        }

        // Algorithm 2: the file key.
        var p = BitConverter.GetBytes(permissions);
        var key = MD5.HashData(user.Concat(o).Concat(p).Concat(id).ToArray());
        if (revision >= 3)
        {
            for (var i = 0; i < 50; i++)
            {
                key = MD5.HashData(key[..length]);
            }
        }

        _key = key[..length];

        // Algorithms 4 and 5: /U.
        byte[] u;
        if (revision == 2)
        {
            u = Rc4(_key, Padding);
        }
        else
        {
            u = Rc4(_key, MD5.HashData(Padding.Concat(id).ToArray()));
            for (var i = 1; i <= 19; i++)
            {
                u = Rc4(_key.Select(b => (byte)(b ^ i)).ToArray(), u);
            }

            u = u.Concat(new byte[16]).ToArray();
        }

        var entries = new List<KeyValuePair<string, PdfValue>>
        {
            new("/Filter", new PdfName("/Standard")),
            new("/V", new PdfRaw(revision switch { 2 => "1", 3 => "2", _ => "4" })),
            new("/R", new PdfRaw(revision.ToString(System.Globalization.CultureInfo.InvariantCulture))),
            new("/Length", new PdfRaw((length * 8).ToString(System.Globalization.CultureInfo.InvariantCulture))),
            new("/O", new PdfString(o)),
            new("/U", new PdfString(u)),
            new("/P", new PdfRaw(permissions.ToString(System.Globalization.CultureInfo.InvariantCulture))),
        };
        if (revision == 4)
        {
            var filter = new PdfDict(new() { new("/CFM", new PdfName("/AESV2")), new("/AuthEvent", new PdfName("/DocOpen")), new("/Length", new PdfRaw("16")) });
            entries.Add(new("/CF", new PdfDict(new() { new("/StdCF", filter) })));
            entries.Add(new("/StmF", new PdfName("/StdCF")));
            entries.Add(new("/StrF", new PdfName("/StdCF")));
        }

        EncryptDictionary = new PdfDict(entries);
    }

    public PdfDict EncryptDictionary { get; }

    public byte[]? DocumentId { get; }

    /// <summary>Algorithm 1: object key from file key, object and generation number ("sAlT" for AES), then RC4 or AES-CBC.</summary>
    public byte[] Encrypt(byte[] data, int number, int generation)
    {
        var input = _key.Concat(new[] { (byte)number, (byte)(number >> 8), (byte)(number >> 16), (byte)generation, (byte)(generation >> 8) });
        if (_aes)
        {
            input = input.Concat("sAlT"u8.ToArray());
        }

        var objectKey = MD5.HashData(input.ToArray())[..Math.Min(_key.Length + 5, 16)];
        if (!_aes)
        {
            return Rc4(objectKey, data);
        }

        using var aes = Aes.Create();
        aes.Key = objectKey;
        var iv = RandomNumberGenerator.GetBytes(16);
        return iv.Concat(aes.EncryptCbc(data, iv, PaddingMode.PKCS7)).ToArray();
    }

    private static byte[] Pad(string password)
    {
        var bytes = Encoding.Latin1.GetBytes(password);
        return bytes.Concat(Padding).Take(32).ToArray();
    }

    private static byte[] Rc4(byte[] key, byte[] data)
    {
        var s = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 255;
            (s[i], s[j]) = (s[j], s[i]);
        }

        var result = new byte[data.Length];
        for (int k = 0, i = 0, j = 0; k < data.Length; k++)
        {
            i = (i + 1) & 255;
            j = (j + s[i]) & 255;
            (s[i], s[j]) = (s[j], s[i]);
            result[k] = (byte)(data[k] ^ s[(s[i] + s[j]) & 255]);
        }

        return result;
    }
}
#pragma warning restore CA5351

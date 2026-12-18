using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>
/// The AES-256 encryption (decisions 94, 132) checked against published reference values, independent of PDFium:
/// <list type="bullet">
/// <item>SHA-256/384/512: examples of NIST FIPS 180-2 (appendices B–D, "abc" and the two-block messages) and the
/// well-known hashes of the empty message. AES: NIST FIPS 197, appendix C.1 and C.3; AES-CBC: NIST SP 800-38A, F.2.1 and
/// F.2.5. Works of the US government, not protected by copyright in the US; only the values are used.</item>
/// <item>Algorithm 2.B, /U, /O, /UE, /OE and /Perms of revision 6: the values of the pdf.js unit tests
/// (test/unit/crypto_spec.js, "PDF20Algorithm" and the AES-256 dictionaries of "CipherTransformFactory"), Copyright 2017
/// Mozilla Foundation, Apache License 2.0 (https://github.com/mozilla/pdf.js, http://www.apache.org/licenses/LICENSE-2.0).
/// Only the byte values are taken over, no code; pdf.js is an implementation independent of this one and of PDFium.</item>
/// </list>
/// Algorithm 2.B is also checked against <see cref="ReferenceHash"/>, written here directly from the text of ISO 32000-2,
/// 7.6.4.3.4 (other modulo, other loop), for inputs without published values.
/// </summary>
public class EncryptionReferenceTests
{
    // ---------------------------------------------------------------- SHA-2 (FIPS 180-2)

    private const string TwoBlocks256 = "abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq";
    private const string TwoBlocks512 = "abcdefghbcdefghicdefghijdefghijkefghijklfghijklmghijklmnhijklmnoijklmnopjklmnopqklmnopqrlmnopqrsmnopqrstnopqrstu";

    [Theory]
    [InlineData("", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
    [InlineData("abc", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData(TwoBlocks256, "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1")]
    public void Sha256_matches_fips_180_2(string message, string expected) =>
        Assert.Equal(Convert.FromHexString(expected), SHA256.HashData(Encoding.ASCII.GetBytes(message)));

    [Theory]
    [InlineData("", "38b060a751ac96384cd9327eb1b1e36a21fdb71114be07434c0cc7bf63f6e1da274edebfe76f65fbd51ad2f14898b95b")]
    [InlineData("abc", "cb00753f45a35e8bb5a03d699ac65007272c32ab0eded1631a8b605a43ff5bed8086072ba1e7cc2358baeca134c825a7")]
    [InlineData(TwoBlocks512, "09330c33f71147e83d192fc782cd1b4753111b173b3b05d22fa08086e3b0f712fcc7c71a557e2db966c3e9fa91746039")]
    public void Sha384_matches_fips_180_2(string message, string expected) =>
        Assert.Equal(Convert.FromHexString(expected), SHA384.HashData(Encoding.ASCII.GetBytes(message)));

    [Theory]
    [InlineData("", "cf83e1357eefb8bdf1542850d66d8007d620e4050b5715dc83f4a921d36ce9ce47d0d13c5d85f2b0ff8318d2877eec2f63b931bd47417a81a538327af927da3e")]
    [InlineData("abc", "ddaf35a193617abacc417349ae20413112e6fa4e89a97ea20a9eeee64b55d39a2192992a274fc1a836ba3c23a3feebbd454d4423643ce80e2a9ac94fa54ca49f")]
    [InlineData(TwoBlocks512, "8e959b75dae313da8cf4f72814fc143f8f7779c6eb9f7fa17299aeadb6889018501d289e4900f7e4331b99dec4b5433ac7d329eeb6dd26545e96e55b874be909")]
    public void Sha512_matches_fips_180_2(string message, string expected) =>
        Assert.Equal(Convert.FromHexString(expected), SHA512.HashData(Encoding.ASCII.GetBytes(message)));

    // ---------------------------------------------------------------- AES (FIPS 197, SP 800-38A)

    [Theory]
    [InlineData("000102030405060708090a0b0c0d0e0f", "69c4e0d86a7b0430d8cdb78070b4c55a")] // C.1, AES-128 (rounds of 2.B)
    [InlineData("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f", "8ea2b7ca516745bfeafc49904b496089")] // C.3, AES-256 (/Perms)
    public void Aes_block_matches_fips_197(string key, string expected)
    {
        using var aes = Aes.Create();
        aes.Key = Convert.FromHexString(key);
        var plain = Convert.FromHexString("00112233445566778899aabbccddeeff");

        var cipher = aes.EncryptEcb(plain, PaddingMode.None);

        Assert.Equal(Convert.FromHexString(expected), cipher);
        Assert.Equal(plain, aes.DecryptEcb(cipher, PaddingMode.None));
    }

    private const string CbcPlain = "6bc1bee22e409f96e93d7e117393172aae2d8a571e03ac9c9eb76fac45af8e5130c81c46a35ce411e5fbc1191a0a52eff69f2445df4f9b17ad2b417be66c3710";

    [Theory]
    [InlineData("2b7e151628aed2a6abf7158809cf4f3c", "7649abac8119b246cee98e9b12e9197d5086cb9b507219ee95db113a917678b273bed6b8e3c1743b7116e69e222295163ff1caa1681fac09120eca307586e1a7")] // F.2.1
    [InlineData("603deb1015ca71be2b73aef0857d77811f352c073b6108d72d9810a30914dff4", "f58c4c04d6e5f1ba779eabfb5f7bfbd69cfc4e967edb808d679f777bc6702c7d39f23369a9d9bacfa530e26304231461b2eb05e2c39be9fcda6c19078c6a9d1b")] // F.2.5
    public void Aes_cbc_matches_sp_800_38a(string key, string expected)
    {
        using var aes = Aes.Create();
        aes.Key = Convert.FromHexString(key);
        var iv = Convert.FromHexString("000102030405060708090a0b0c0d0e0f");

        Assert.Equal(Convert.FromHexString(expected), aes.EncryptCbc(Convert.FromHexString(CbcPlain), iv, PaddingMode.None));
        Assert.Equal(Convert.FromHexString(CbcPlain), aes.DecryptCbc(Convert.FromHexString(expected), iv, PaddingMode.None));
    }

    [Fact]
    public void Object_encryption_is_aes_256_cbc_with_the_iv_in_front_and_pkcs7_padding()
    {
        // ISO 32000-2, 7.6.3: decrypted here with the AES of .NET alone (no code of Aes256Encryption).
        var fileKey = Convert.FromHexString("603deb1015ca71be2b73aef0857d77811f352c073b6108d72d9810a30914dff4");
        var encryption = Aes256Encryption.Create("geheim", "geheim", Aes256Encryption.AllPermissions, KnownRandom(fileKey));
        var data = Encoding.ASCII.GetBytes("BT /F1 12 Tf 72 720 Td (Hallo) Tj ET"); // 36 bytes: padded to 48

        var encrypted = encryption.Encrypt(data, 4, 0);

        Assert.Equal(16 + 48, encrypted.Length);
        using var aes = Aes.Create();
        aes.Key = fileKey;
        Assert.Equal(data, aes.DecryptCbc(encrypted.AsSpan(16), encrypted.AsSpan(0, 16), PaddingMode.PKCS7));
    }

    // ---------------------------------------------------------------- algorithm 2.B and the revision 6 dictionary (pdf.js)

    private static readonly byte[] User = "user"u8.ToArray();
    private static readonly byte[] Owner = "owner"u8.ToArray();

    /// <summary>
    /// pdf.js "aes256IsoDict": user password "user", owner password "owner". Its dictionary says /P -1084, but its /Perms
    /// holds -4 (pdf.js does not check /Perms); <see cref="Dictionary6.P"/> is the value in /Perms.
    /// </summary>
    private static readonly Dictionary6 Iso = new(
        U: Unescape("%5E%E6%CDK%A6c%FAL%DB%80%11U9%11%21%A4%96.g%B0%A0%9C%BB%E9" + "%A6%DF%A3%FD%93%EB_%B8S%F5%92e%C6%F7%22%C6%BF%0B%10%5E%ED%" + "D8%14%AF"),
        O: Unescape("X%E8%3E6%F5%1A%F5%D1%89%7B%DDH%C71%25%D9%1FJs%A7%7F%9E%B0M" + "-%A3W/%27Z%D9%8D%8E%E8%A9%D0%CA%D6%05%B9%1D%D0%B9.%0BL%87%" + "95"),
        UE: Unescape("y%D0%02%B5%E6Y%9C%3C%FD%8F%D4%1CT%B4%C4%B1%AD%80%DDk.%14%" + "5E%BA%873_%18%14%DF%FE%24"),
        OE: Unescape("%D1I%E0Mg%9B%C9%B5%BED%DF%14%3EZ8%D2%05%F0%B2%80%EE%7CD%F" + "E%FD%F4%3El%D0%87%0A%FB"),
        Perms: Unescape("l%AD%0F%A0%EBM%86WM%3E%CB%B5%E0X%C97"),
        P: -4);

    /// <summary>pdf.js "aes256IsoBlankDict": the empty user password.</summary>
    private static readonly Dictionary6 Blank = new(
        U: Unescape("%1A%A9%DC%918%83%93k%29%5B%117%B16%DB%E8%8E%FE%28%E5%89%D4" + "%0E%AD%12%3B%7DN_6fez%8BG%18%05YOh%7DZH%A3Z%87%17*"),
        O: Unescape("%F7%DB%99U%A6M%ACk%AF%CF%D7AFw%E9%C1%91%CBDgI%23R%CF%0C%15" + "r%D74%0D%CE%E9%91@%E4%98QF%BF%88%7Ej%DE%AD%8F%F4@%C1"),
        UE: Unescape("%A0%0AZU%27%1D%27%2C%0B%FE%0E%A2L%F9b%5E%A1%B9%D6v7b%B26%" + "A9N%99%F1%A4Deq"),
        OE: Unescape("%A4a%88%20h%1B%7F%CD%D5%CAc%D8R%83%E5%D6%1C%D2%98%07%984%" + "BA%AF%1B%B4%7FQ%F8%1EU%7D"),
        Perms: Unescape("%03%F2i%07%0D%C3%F9%F2%28%80%B7%F5%DD%D1c%EB"),
        P: -4);

    /// <summary>pdf.js "aes256SaslPrepDict": user password "S\u00AASL&lt;soft hyphen&gt;prep", prepared "SaSLprep".</summary>
    private static readonly Dictionary6 SaslPrep = new(
        U: Unescape("%98%1E%80%12%14Y%93D%0By%2F%07q%5E%CC%7B%D1%CDg%2C%5B2%DD%B7" + "%C0%7D%C7%D5%1F5Q%23%BD%CA1%FDm%7B%B7%D1%60%29v%91%D23%E1%B4"),
        O: Unescape("%21%14%DF%F5%89%2A%5F%97%B6%B7%EB%F8P%02%7DY%FD%95%82%CA%BD" + "%1C%A6T%5E%8Bq%01%FC%9D%D2%00%84z%F4%89%E8%3EX%DFq%CF%CE%F2F" + "%A6%B2%95"),
        UE: Unescape("w%20v%EF%AD%EC%02%AD%C6%1B%06%DEP%DE%BE8%DD%A5%DB%C77%8E%035L" + "%1D%FD%DD%13%83%AC%9B"),
        OE: Unescape("A%F1%BF%91%AA%8B%F03%D8m%CF%0B%14%19%D6%BF%8B%2AO%FAln%AAb%85" + "%F2SB%7C%CF%FBX"),
        Perms: Unescape("%0E%FE%02%22%FB5f%A68t%0Ca%11%17Jf"),
        P: -4);

    /// <summary>pdf.js "aes256SaslPrepFallbackDict": owner password "pass&lt;soft hyphen&gt;word" set without preparation.</summary>
    private static readonly Dictionary6 Unprepared = new(
        U: Unescape("i%0C%B0%B9%B7%90%AAXN%C916E%2E%C2%CF%BEG%DE%1Dqf%8F%3A%BF%92" + "%FB%FA%C8o%23%11%A0%A1%A2%A3%A4%A5%A6%A7%B0%B1%B2%B3%B4%B5%B6" + "%B7"),
        O: Unescape("%B1O%A6A%BD%E9%19%09%EC%FFuG%3C%BEWZ%2CN%F6%C7Cz%9A%E1%84%15" + "%0C66%AE%B4%E6%C0%C1%C2%C3%C4%C5%C6%C7%D0%D1%D2%D3%D4%D5%D6%D7"),
        UE: Unescape("%D0%C0%E4rM%F7%E7%D2%FA%A0%90%7B%BC%BE%86p5%B5%27%A1%10%8A%86" + "%86%95%2B%92%B4%E1%F4%A5%9A"),
        OE: Unescape("%0BE%22%A4%AAX%DA%C5%D4%DAL%A0%91Q%3E%3AE%EE%B7%97W%CFm%B8%AC" + "%8Ak%80%B4%5D%EB%0F"),
        Perms: Unescape("%ED%D4%5FM%ED%9E%DE%F9%82%C8%A9%7F%C1%CC%C4%B4"),
        P: -4);

    /// <summary>The file key pdf.js expects for <see cref="Iso"/> ("getUserKey"/"getOwnerKey").</summary>
    private static readonly byte[] IsoFileKey =
    {
        42, 218, 213, 39, 73, 91, 72, 79, 67, 38, 248, 133, 18, 189, 61, 34,
        107, 79, 29, 56, 59, 181, 213, 118, 113, 34, 65, 210, 87, 174, 22, 239,
    };

    [Fact]
    public void Dictionaries_of_the_reference_have_the_sizes_of_revision_6()
    {
        foreach (var d in new[] { Iso, Blank, SaslPrep, Unprepared })
        {
            Assert.Equal(48, d.U.Length);
            Assert.Equal(48, d.O.Length);
            Assert.Equal(32, d.UE.Length);
            Assert.Equal(32, d.OE.Length);
            Assert.Equal(16, d.Perms.Length);
        }
    }

    [Fact]
    public void Hash_2B_checks_the_user_password_of_pdfjs()
    {
        // pdf.js "should correctly check a user key": hash(password, validation salt) = first 32 bytes of /U.
        Assert.Equal(Iso.U[..32], Aes256Encryption.Hash(User, Iso.U[32..40], Array.Empty<byte>()));
        Assert.NotEqual(Iso.U[..32], Aes256Encryption.Hash(Owner, Iso.U[32..40], Array.Empty<byte>()));
    }

    [Fact]
    public void Hash_2B_checks_the_owner_password_of_pdfjs()
    {
        // pdf.js "should correctly check an owner key": with the 48 bytes of /U as additional input.
        Assert.Equal(Iso.O[..32], Aes256Encryption.Hash(Owner, Iso.O[32..40], Iso.U));
    }

    [Fact]
    public void The_file_key_of_pdfjs_comes_from_ue_and_from_oe()
    {
        Assert.Equal(IsoFileKey, Unwrap(Aes256Encryption.Hash(User, Iso.U[40..48], Array.Empty<byte>()), Iso.UE));
        Assert.Equal(IsoFileKey, Unwrap(Aes256Encryption.Hash(Owner, Iso.O[40..48], Iso.U), Iso.OE));
    }

    [Fact]
    public void Perms_of_pdfjs_decrypt_to_the_permissions()
    {
        AssertPerms(Iso, IsoFileKey);
    }

    [Fact]
    public void The_empty_user_password_of_pdfjs_opens_the_blank_dictionary()
    {
        Assert.Equal(Blank.U[..32], Aes256Encryption.Hash(Array.Empty<byte>(), Blank.U[32..40], Array.Empty<byte>()));
        AssertPerms(Blank, Unwrap(Aes256Encryption.Hash(Array.Empty<byte>(), Blank.U[40..48], Array.Empty<byte>()), Blank.UE));
    }

    [Fact]
    public void The_prepared_password_opens_the_saslprep_dictionary_of_pdfjs()
    {
        // "S" + ª + "SL" + soft hyphen + "prep": NFKC makes ª an "a", the soft hyphen is mapped to nothing.
        var password = Aes256Encryption.PreparePassword("S\u00AASL\u00ADprep");
        Assert.Equal("SaSLprep"u8.ToArray(), password);
        Assert.Equal(SaslPrep.U[..32], Aes256Encryption.Hash(password, SaslPrep.U[32..40], Array.Empty<byte>()));
        AssertPerms(SaslPrep, Unwrap(Aes256Encryption.Hash(password, SaslPrep.U[40..48], Array.Empty<byte>()), SaslPrep.UE));

        // The unprepared bytes do not open it.
        Assert.NotEqual(SaslPrep.U[..32], Aes256Encryption.Hash(Encoding.UTF8.GetBytes("S\u00AASL\u00ADprep"), SaslPrep.U[32..40], Array.Empty<byte>()));
    }

    [Fact]
    public void A_file_protected_without_preparation_needs_the_password_as_typed()
    {
        // Why opening tries the password as typed first (decision 131): this writer set the owner password
        // "pass" + soft hyphen + "word" without SASLprep (UTF-8 bytes as typed); the prepared "password" does not open it.
        var encodings = PasswordRules.OpenEncodings("pass" + SoftHyphen + "word");
        Assert.Equal(Encoding.UTF8.GetBytes("pass" + SoftHyphen + "word"), encodings[0]);
        Assert.Equal("password"u8.ToArray(), encodings[1]);
        Assert.Equal(Unprepared.O[..32], Aes256Encryption.Hash(encodings[0], Unprepared.O[32..40], Unprepared.U));
        Assert.NotEqual(Unprepared.O[..32], Aes256Encryption.Hash(encodings[1], Unprepared.O[32..40], Unprepared.U));
        AssertPerms(Unprepared, Unwrap(Aes256Encryption.Hash(encodings[0], Unprepared.O[40..48], Unprepared.U), Unprepared.OE), marker: "rue");
    }

    private const char SoftHyphen = (char)0xAD;

    // ---------------------------------------------------------------- own writer, checked like a reader

    [Theory]
    [InlineData("geheim", "geheim")]
    [InlineData("Pässwört ß €", "Besitzer")]
    [InlineData("", "nur-besitzer")]
    public void A_written_dictionary_passes_every_check_of_a_reader(string user, string owner)
    {
        // Algorithms 11, 12 and 13 (ISO 32000-2, 7.6.4.4.10–12) with the reference hash below: /U, /O, the file key
        // from /UE and from /OE, and /Perms.
        var fileKey = RandomNumberGenerator.GetBytes(32);
        var encryption = Aes256Encryption.Create(user, owner, -1084, KnownRandom(fileKey));
        var d = Read(encryption.EncryptDictionary);
        var userBytes = Encoding.UTF8.GetBytes(PasswordRules.Prepare(user));
        var ownerBytes = Encoding.UTF8.GetBytes(PasswordRules.Prepare(owner));

        Assert.Equal(d.U[..32], ReferenceHash(userBytes, d.U[32..40], Array.Empty<byte>()));
        Assert.Equal(d.O[..32], ReferenceHash(ownerBytes, d.O[32..40], d.U));
        Assert.Equal(fileKey, Unwrap(ReferenceHash(userBytes, d.U[40..48], Array.Empty<byte>()), d.UE));
        Assert.Equal(fileKey, Unwrap(ReferenceHash(ownerBytes, d.O[40..48], d.U), d.OE));
        Assert.Equal(-1084, d.P);
        AssertPerms(d, fileKey);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(127)]
    public void Hash_2B_equals_the_reference_written_from_the_specification(int passwordLength)
    {
        for (var i = 0; i < 8; i++)
        {
            var password = RandomNumberGenerator.GetBytes(passwordLength);
            var salt = RandomNumberGenerator.GetBytes(8);
            var u = i % 2 == 0 ? Array.Empty<byte>() : RandomNumberGenerator.GetBytes(48);

            Assert.Equal(ReferenceHash(password, salt, u), Aes256Encryption.Hash(password, salt, u));
        }
    }

    /// <summary>
    /// Algorithm 2.B as ISO 32000-2, 7.6.4.3.4 words it, deliberately unlike <see cref="Aes256Encryption.Hash"/>: K =
    /// SHA-256(password, salt, udata); then rounds of K1 = 64 × (password, K, udata), E = AES-128-CBC(key = K[0..16],
    /// IV = K[16..32], no padding), the first 16 bytes of E as a big-endian number modulo 3 choose SHA-256/384/512 of E as
    /// the next K; at least 64 rounds, and after the 64th until the last byte of E is at most the round number − 32.
    /// </summary>
    internal static byte[] ReferenceHash(byte[] password, byte[] salt, byte[] udata)
    {
        var k = SHA256.HashData([.. password, .. salt, .. udata]);
        var round = 0;
        byte[] e;
        do
        {
            var k1 = Enumerable.Repeat<byte[]>([.. password, .. k, .. udata], 64).SelectMany(b => b).ToArray();
            using var aes = Aes.Create();
            aes.Key = k[..16];
            e = aes.EncryptCbc(k1, k[16..32], PaddingMode.None);
            var remainder = (int)(new BigInteger(e.AsSpan(0, 16), isUnsigned: true, isBigEndian: true) % 3);
            k = remainder == 0 ? SHA256.HashData(e) : remainder == 1 ? SHA384.HashData(e) : SHA512.HashData(e);
            round++;
        }
        while (round < 64 || e[^1] > round - 32);

        return k[..32];
    }

    // ---------------------------------------------------------------- helpers

    private static readonly byte[] ExtendedSign = { 0xFF, 0xFF, 0xFF, 0xFF };

    /// <summary>The strings of a revision-6 /Encrypt dictionary; <paramref name="P"/> the permissions /Perms holds.</summary>
    internal sealed record Dictionary6(byte[] U, byte[] O, byte[] UE, byte[] OE, byte[] Perms, int P);

    /// <summary>Algorithms 2.A e/f: the file key is /UE (or /OE) decrypted with AES-256-CBC, IV 0, no padding.</summary>
    private static byte[] Unwrap(byte[] intermediateKey, byte[] wrapped)
    {
        using var aes = Aes.Create();
        aes.Key = intermediateKey;
        return aes.DecryptCbc(wrapped, new byte[16], PaddingMode.None);
    }

    /// <summary>
    /// Algorithm 13: /Perms decrypted with AES-256-ECB holds P (little endian, extended), T/F and "adb". The synthetic
    /// pdf.js fixture <see cref="Unprepared"/> holds "True" there instead (readable text: the decryption is right).
    /// </summary>
    private static void AssertPerms(Dictionary6 d, byte[] fileKey, string marker = "adb")
    {
        using var aes = Aes.Create();
        aes.Key = fileKey;
        var perms = aes.DecryptEcb(d.Perms, PaddingMode.None);

        Assert.Equal(d.P, BinaryPrimitives.ReadInt32LittleEndian(perms));
        Assert.Equal(ExtendedSign, perms[4..8]);
        Assert.Contains(perms[8], "TF"u8.ToArray());
        Assert.Equal(Encoding.ASCII.GetBytes(marker), perms[9..12]);
    }

    private static Dictionary6 Read(PdfDict d) => new(
        Assert.IsType<PdfString>(d["/U"]).Bytes,
        Assert.IsType<PdfString>(d["/O"]).Bytes,
        Assert.IsType<PdfString>(d["/UE"]).Bytes,
        Assert.IsType<PdfString>(d["/OE"]).Bytes,
        Assert.IsType<PdfString>(d["/Perms"]).Bytes,
        int.Parse(Assert.IsType<PdfRaw>(d["/P"]).Text, System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Random bytes for <see cref="Aes256Encryption.Create(string, string, int, Func{int, byte[]})"/>: first the given file key.</summary>
    internal static Func<int, byte[]> KnownRandom(byte[] fileKey)
    {
        var first = true;
        return n =>
        {
            if (first && n == 32)
            {
                first = false;
                return (byte[])fileKey.Clone();
            }

            return RandomNumberGenerator.GetBytes(n);
        };
    }

    /// <summary>JavaScript's unescape as used in the pdf.js test: %XX is a byte, every other character its own code.</summary>
    private static byte[] Unescape(string text)
    {
        var bytes = new List<byte>(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '%' && i + 2 < text.Length && Uri.IsHexDigit(text[i + 1]) && Uri.IsHexDigit(text[i + 2]))
            {
                bytes.Add(Convert.ToByte(text.Substring(i + 1, 2), 16));
                i += 2;
            }
            else
            {
                bytes.Add(checked((byte)text[i]));
            }
        }

        return bytes.ToArray();
    }
}

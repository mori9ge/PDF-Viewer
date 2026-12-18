using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>L4c: PDF syntax, AES-256 (revision 6) and the password rules, without PDFium.</summary>
public class PdfSecurityTests
{
    [Fact]
    public void Literal_strings_with_escapes_and_nested_parentheses_are_read_as_bytes()
    {
        var parser = new PdfParser(Encoding.Latin1.GetBytes(@"(a\(b\) (c) \\ \n\101\0618\
x)"), 0);

        var value = Assert.IsType<PdfString>(parser.ReadValue());

        Assert.Equal(Encoding.Latin1.GetBytes("a(b) (c) \\ \nA18x"), value.Bytes);
    }

    [Fact]
    public void Dictionaries_arrays_references_names_and_hex_strings_round_trip()
    {
        const string text = "<</Type /Page/Kids [3 0 R 4 0 R] /Rect [0 -1.5 612 792] /Name/A#20B /Hex <48656C6C6F> /N null /B true>>";

        var dict = Assert.IsType<PdfDict>(new PdfParser(Encoding.Latin1.GetBytes(text), 0).ReadValue());
        var again = Assert.IsType<PdfDict>(new PdfParser(Encoding.Latin1.GetBytes(PdfWriter.ToText(dict)), 0).ReadValue());

        Assert.Equal(new PdfName("/Page"), dict["/Type"]);
        Assert.Equal(new PdfRef(4, 0), Assert.IsType<PdfArray>(dict["/Kids"]).Items[1]);
        Assert.Equal(new PdfRaw("-1.5"), Assert.IsType<PdfArray>(dict["/Rect"]).Items[1]);
        Assert.Equal(new PdfName("/A#20B"), dict["/Name"]);
        Assert.Equal("Hello"u8.ToArray(), Assert.IsType<PdfString>(dict["/Hex"]).Bytes);
        Assert.Equal(PdfWriter.ToText(dict), PdfWriter.ToText(again));
    }

    [Fact]
    public void Two_numbers_without_R_stay_numbers()
    {
        var array = Assert.IsType<PdfArray>(new PdfParser("[1 0 0 1 72 700]"u8.ToArray(), 0).ReadValue());

        Assert.All(array.Items, i => Assert.IsType<PdfRaw>(i));
        Assert.Equal(6, array.Items.Count);
    }

    [Fact]
    public void Aes256_encrypts_with_a_fresh_iv_and_decrypts_again()
    {
        var encryption = Aes256Encryption.Create("geheim");
        var data = Encoding.UTF8.GetBytes("Seite 1: Text mit Umlauten äöü");

        var a = encryption.Encrypt(data, 5, 0);
        var b = encryption.Encrypt(data, 5, 0);

        Assert.NotEqual(a, b); // random IV
        Assert.Equal(0, (a.Length - 16) % 16);
        Assert.Equal(data, encryption.Decrypt(a));
        Assert.Equal(data, encryption.Decrypt(b));
    }

    [Fact]
    public void The_encrypt_dictionary_describes_revision_6_with_all_permissions()
    {
        var d = Aes256Encryption.Create("geheim").EncryptDictionary;

        Assert.Equal(new PdfRaw("5"), d["/V"]);
        Assert.Equal(new PdfRaw("6"), d["/R"]);
        Assert.Equal(new PdfRaw("-4"), d["/P"]);
        Assert.Equal(48, Assert.IsType<PdfString>(d["/U"]).Bytes.Length);
        Assert.Equal(48, Assert.IsType<PdfString>(d["/O"]).Bytes.Length);
        Assert.Equal(32, Assert.IsType<PdfString>(d["/UE"]).Bytes.Length);
        Assert.Equal(32, Assert.IsType<PdfString>(d["/OE"]).Bytes.Length);
        Assert.Equal(16, Assert.IsType<PdfString>(d["/Perms"]).Bytes.Length);
    }

    [Fact]
    public void The_user_hash_validates_the_password_like_a_reader_does()
    {
        // A reader checks hash(password, validation salt) against the first 32 bytes of /U (algorithm 11).
        var u = Assert.IsType<PdfString>(Aes256Encryption.Create("Pässwört").EncryptDictionary["/U"]).Bytes;
        var salt = u[32..40];

        Assert.Equal(u[..32], Aes256Encryption.Hash(Aes256Encryption.PreparePassword("Pässwört"), salt, Array.Empty<byte>()));
        Assert.NotEqual(u[..32], Aes256Encryption.Hash(Aes256Encryption.PreparePassword("Passwort"), salt, Array.Empty<byte>()));
    }

    [Fact]
    public void Passwords_are_prepared_like_saslprep_and_refused_above_127_bytes()
    {
        Assert.Equal("a b"u8.ToArray(), Aes256Encryption.PreparePassword("a\u00A0b")); // non-ASCII space
        Assert.Equal("ab"u8.ToArray(), Aes256Encryption.PreparePassword("a\u00ADb"));
        Assert.Equal(Encoding.UTF8.GetBytes("\u00E4"), Aes256Encryption.PreparePassword("a\u0308")); // NFKC
        Assert.Equal(127, Aes256Encryption.PreparePassword(new string('x', 127)).Length);

        // Decision 131: no longer cut (before: 200 × x gave 127 bytes, 100 × ä gave 126 bytes).
        Assert.Throws<PasswordTooLongException>(() => Aes256Encryption.PreparePassword(new string('x', 200)));
        Assert.Throws<PasswordTooLongException>(() => Aes256Encryption.PreparePassword(new string('ä', 100)));
        Assert.Throws<PasswordTooLongException>(() => Aes256Encryption.Create(new string('x', 128)));
    }

    [Theory]
    [InlineData("", "", "leeres")]
    [InlineData(null, null, "leeres")]
    [InlineData("geheim", "Geheim", "stimmen nicht")]
    [InlineData("\u00AD", "\u00AD", "unsichtbaren")]
    public void Unusable_passwords_are_refused_with_a_reason(string? password, string? confirmation, string reason)
    {
        Assert.Contains(reason, PasswordRules.Validate(password, confirmation), StringComparison.Ordinal);
    }

    [Fact]
    public void Long_passwords_are_refused_and_good_ones_accepted()
    {
        var tooLong = new string('ä', 64); // 128 bytes
        Assert.Contains("zu lang", PasswordRules.Validate(tooLong, tooLong), StringComparison.Ordinal);
        Assert.Null(PasswordRules.Validate("Pässwört ß €", "Pässwört ß €"));
        Assert.Null(PasswordRules.Validate(new string('x', 127), new string('x', 127)));
    }

    [Fact]
    public void Files_with_cross_reference_streams_are_refused()
    {
        var file = Encoding.Latin1.GetBytes("%PDF-1.7\n1 0 obj\n<< /Type /XRef /Size 2 /W [1 2 1] /Length 0 >>\nstream\n\nendstream\nendobj\nstartxref\n9\n%%EOF\n");

        var error = Assert.Throws<PdfSyntaxException>(() => PdfEncryptor.Encrypt(file, new MemoryStream(), Aes256Encryption.Create("a")));

        Assert.Contains("Querverweis-Streams", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Structure_objects_left_over_from_the_original_are_left_out()
    {
        // As PDFium writes a whole document whose original had a cross-reference stream (decision 96): the old /XRef
        // stream, an unused object stream and the linearization dictionary are ordinary objects nobody refers to.
        var file = ClassicFile(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [] /Count 0 /Title (Text) >>",
            "<< /Linearized 1 /L 1234 /O 1 /E 1 /N 1 /T 1 /H [1 2] >>",
            "<< /Type /ObjStm /N 0 /First 0 /Length 0 >>\nstream\n\nendstream",
            "<< /Type /XRef /Size 6 /W [1 2 1] /Root 1 0 R /Length 4 >>\nstream\nabcd\nendstream");

        using var target = new MemoryStream();
        PdfEncryptor.Encrypt(file, target, Aes256Encryption.Create("a"));
        var text = Encoding.Latin1.GetString(target.ToArray());

        Assert.DoesNotContain("/XRef", text, StringComparison.Ordinal);
        Assert.DoesNotContain("/ObjStm", text, StringComparison.Ordinal);
        Assert.DoesNotContain("/Linearized", text, StringComparison.Ordinal);
        Assert.Contains("/Type /Catalog", text, StringComparison.Ordinal);
        Assert.DoesNotContain("(Text)", text, StringComparison.Ordinal); // strings encrypted
        Assert.Contains("\n3 0 obj\n<</Filter /Standard", text, StringComparison.Ordinal); // next free number: /Encrypt
        Assert.DoesNotContain("\n4 0 obj", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\n5 0 obj", text, StringComparison.Ordinal);
        Assert.Contains("trailer\n<</Size 4 ", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_left_over_structure_object_that_is_still_referred_to_refuses_the_file()
    {
        var file = ClassicFile(
            "<< /Type /Catalog /Pages 2 0 R /Extra 3 0 R >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "<< /Type /ObjStm /N 0 /First 0 /Length 0 >>\nstream\n\nendstream");

        var error = Assert.Throws<PdfSyntaxException>(() => PdfEncryptor.Encrypt(file, new MemoryStream(), Aes256Encryption.Create("a")));

        Assert.Contains("noch verwendet", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A file with a classic cross-reference table, objects numbered from 1, the first is the catalog.</summary>
    private static byte[] ClassicFile(params string[] objects)
    {
        var sb = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(sb.Length);
            sb.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
        }

        var xref = sb.Length;
        sb.Append("xref\n0 ").Append(objects.Length + 1).Append("\n0000000000 65535 f\r\n");
        foreach (var offset in offsets)
        {
            sb.Append(offset.ToString("D10", System.Globalization.CultureInfo.InvariantCulture)).Append(" 00000 n\r\n");
        }

        sb.Append("trailer\n<< /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }
}

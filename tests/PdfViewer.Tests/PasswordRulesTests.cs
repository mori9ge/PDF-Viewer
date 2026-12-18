using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>
/// Decision 131: password lengths are counted in UTF-8 bytes of the prepared password; too long is refused, never cut.
/// </summary>
public class PasswordRulesTests
{
    private const string Emoji = "\U0001F600"; // 4 bytes in UTF-8, 2 UTF-16 chars

    public static TheoryData<string, int> Lengths => new()
    {
        { new string('x', 126), 126 },
        { new string('x', 127), 127 },
        { new string('x', 128), 128 },
        { new string('ä', 63), 126 },
        { new string('ä', 63) + "x", 127 },
        { new string('ä', 64), 128 },
        { new string('€', 42), 126 },
        { new string('€', 42) + "x", 127 },
        { new string('€', 42) + "xx", 128 },
        { string.Concat(Enumerable.Repeat(Emoji, 31)) + "xx", 126 },
        { string.Concat(Enumerable.Repeat(Emoji, 31)) + "xxx", 127 },
        { string.Concat(Enumerable.Repeat(Emoji, 32)), 128 },
    };

    [Theory]
    [MemberData(nameof(Lengths))]
    public void Length_is_counted_in_utf8_bytes_and_127_is_the_limit(string password, int bytes)
    {
        Assert.Equal(bytes, PasswordRules.ByteCount(password));
        var problem = PasswordRules.Validate(password, password);
        if (bytes <= PasswordRules.MaxBytes)
        {
            Assert.Null(problem);
            Assert.Equal(PasswordProblem.None, PasswordRules.Check(password));
            Assert.Equal(bytes, Aes256Encryption.PreparePassword(password).Length); // used in full, nothing cut
        }
        else
        {
            Assert.Equal(PasswordProblem.TooLong, PasswordRules.Check(password));
            Assert.Contains("zu lang", problem, StringComparison.Ordinal);
            Assert.Contains("128 Bytes", problem, StringComparison.Ordinal);
            Assert.Contains("höchstens 127 Bytes", problem, StringComparison.Ordinal);
            var refused = Assert.Throws<PasswordTooLongException>(() => Aes256Encryption.PreparePassword(password));
            Assert.Equal(128, refused.ByteCount);
            Assert.DoesNotContain(password, refused.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Characters_are_not_bytes()
    {
        var umlauts = new string('ä', 64); // 64 characters, 128 bytes
        Assert.Equal(64, umlauts.Length);
        Assert.Equal(PasswordProblem.TooLong, PasswordRules.Check(umlauts));

        var emoji = string.Concat(Enumerable.Repeat(Emoji, 32)); // 64 UTF-16 chars, 128 bytes
        Assert.Equal(PasswordProblem.TooLong, PasswordRules.Check(emoji));
    }

    [Fact]
    public void Bytes_are_counted_after_preparation()
    {
        // Decomposed ü (u + combining diaeresis, 3 bytes) becomes ü (2 bytes) by NFKC; a soft hyphen is dropped.
        Assert.Equal(2, PasswordRules.ByteCount("u\u0308"));
        Assert.Equal(127, PasswordRules.ByteCount(new string('x', 127) + "\u00AD"));
        Assert.True(PasswordRules.IsUsable(new string('x', 127) + "\u00AD"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Empty_passwords_are_refused(string? password)
    {
        Assert.Equal(PasswordProblem.Empty, PasswordRules.Check(password));
        Assert.Contains("leeres", PasswordRules.Validate(password, password), StringComparison.Ordinal);
        Assert.Null(PasswordRules.OpenHint(password));
    }

    [Fact]
    public void Invisible_only_passwords_are_refused()
    {
        Assert.Equal(PasswordProblem.OnlyInvisible, PasswordRules.Check("\u00AD\u200B"));
    }

    [Fact]
    public void Opening_with_a_long_password_shows_a_note_instead_of_cutting_silently()
    {
        Assert.Null(PasswordRules.OpenHint(new string('x', 127)));
        var note = PasswordRules.OpenHint(new string('ä', 64));
        Assert.NotNull(note);
        Assert.Contains("128 Bytes", note, StringComparison.Ordinal);
        Assert.Contains("ersten 127 Bytes", note, StringComparison.Ordinal);
    }

    [Fact]
    public void A_short_ascii_password_is_tried_once_as_typed()
    {
        var encodings = PasswordRules.OpenEncodings("geheim");
        Assert.Single(encodings);
        Assert.Equal("geheim"u8.ToArray(), encodings[0]);
    }

    [Fact]
    public void Opening_tries_the_password_as_typed_then_prepared()
    {
        var encodings = PasswordRules.OpenEncodings("u\u0308 a\u00ADb");
        Assert.Equal(2, encodings.Count);
        Assert.Equal(Encoding.UTF8.GetBytes("u\u0308 a\u00ADb"), encodings[0]);
        Assert.Equal(Encoding.UTF8.GetBytes("ü ab"), encodings[1]);
    }

    [Fact]
    public void Opening_a_long_password_also_tries_the_forms_cut_at_127_bytes()
    {
        var ascii = PasswordRules.OpenEncodings(new string('x', 200));
        Assert.Equal(new[] { 200, 127 }, ascii.Select(e => e.Length));

        // 64 umlauts: as typed (128 bytes), cut after byte 127 like other readers (inside the last ä), and cut at the
        // character boundary (126 bytes) like versions of this app before decision 131.
        var umlauts = PasswordRules.OpenEncodings(new string('ä', 64));
        Assert.Equal(new[] { 128, 127, 126 }, umlauts.Select(e => e.Length));
        Assert.Equal(0xC3, umlauts[1][126]); // first byte of ä
        Assert.Equal(Encoding.UTF8.GetBytes(new string('ä', 63)), umlauts[2]);
    }

    [Theory]
    [InlineData(127, 127)]
    [InlineData(128, 126)] // 64 × ä: byte 127 continues the 64th ä
    public void Character_boundary_never_ends_inside_a_character(int bytes, int expected)
    {
        var utf8 = bytes == 127 ? Encoding.UTF8.GetBytes(new string('x', 127)) : Encoding.UTF8.GetBytes(new string('ä', 64));
        Assert.Equal(expected, PasswordRules.CharacterBoundary(utf8, PasswordRules.MaxBytes));
    }
}

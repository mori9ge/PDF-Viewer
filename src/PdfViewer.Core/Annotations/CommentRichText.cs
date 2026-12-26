using System.Globalization;
using System.Text;
using System.Xml;

namespace PdfViewer.Core.Annotations;

/// <summary>
/// The formatted version of a comment in the file (PDF /RC, XHTML; PDF 32000-1 12.7.3.4). /Contents always holds the plain text as
/// well; what does not match it is not shown, because the plain text is what every program reads. Reading happens in the worker,
/// without document types and without anything from outside the text.
/// </summary>
public static class CommentRichText
{
    /// <summary>Longest /RC that is read: room for more than 10,000 changes of format.</summary>
    public const int MaxLength = 1_000_000;

    private const string Xhtml = "http://www.w3.org/1999/xhtml";

    private static readonly XmlReaderSettings Settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        MaxCharactersInDocument = MaxLength,
    };

    /// <summary>One paragraph per line, one span per format.</summary>
    public static string ToFile(CommentContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var sb = new StringBuilder("<?xml version=\"1.0\"?><body xmlns=\"" + Xhtml + "\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0/\" xfa:APIVersion=\"Acrobat:11.0.0\" xfa:spec=\"2.0.2\" style=\"font-family:Helvetica;font-size:10pt\"><p dir=\"ltr\">");
        foreach (var (text, style) in content.Pieces())
        {
            var lines = text.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append("</p><p dir=\"ltr\">");
                }

                if (lines[i].Length > 0)
                {
                    sb.Append(CultureInfo.InvariantCulture, $"<span style=\"{Css(style)}\">").Append(System.Security.SecurityElement.Escape(lines[i])).Append("</span>");
                }
            }
        }

        return sb.Append("</p></body>").ToString();
    }

    private static string Css(CommentStyle style) =>
        $"font-weight:{(style.HasFlag(CommentStyle.Bold) ? "bold" : "normal")};font-style:{(style.HasFlag(CommentStyle.Italic) ? "italic" : "normal")};text-decoration:{(style.HasFlag(CommentStyle.Underline) ? "underline" : "none")}";

    /// <summary>
    /// The plain text with the formats of /RC. Without formats if there are none, if the XML is broken or if it says something else than
    /// the plain text. Programs differ in the white space they write, so only the other characters have to be the same.
    /// </summary>
    /// <param name="richText">/RC, empty if there is none.</param>
    /// <param name="text">/Contents, normalized.</param>
    public static CommentContent FromFile(string richText, string text)
    {
        ArgumentNullException.ThrowIfNull(richText);
        ArgumentNullException.ThrowIfNull(text);
        if (richText.Length is 0 or > MaxLength || Read(richText) is not { } rich)
        {
            return CommentContent.Plain(text);
        }

        if (string.Equals(rich.Text, text, StringComparison.Ordinal))
        {
            return CommentContent.FromStyles(text, rich.Styles);
        }

        var styles = new CommentStyle[text.Length];
        var (k, before, gap) = (0, CommentStyle.None, 0); // gap: white space waiting for the format of the next character
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                gap++;
                continue;
            }

            while (k < rich.Text.Length && char.IsWhiteSpace(rich.Text[k]))
            {
                k++;
            }

            if (k == rich.Text.Length || rich.Text[k] != text[i])
            {
                return CommentContent.Plain(text);
            }

            styles[i] = rich.Styles[k++];
            Array.Fill(styles, before & styles[i], i - gap, gap);
            (before, gap) = (styles[i], 0);
        }

        return rich.Text.AsSpan(k).IsWhiteSpace() ? CommentContent.FromStyles(text, styles) : CommentContent.Plain(text);
    }

    /// <summary>The text of the paragraphs with one style per character; null if this is not well-formed.</summary>
    private static (string Text, List<CommentStyle> Styles)? Read(string richText)
    {
        var text = new StringBuilder();
        var styles = new List<CommentStyle>();
        var open = new Stack<CommentStyle>();
        var current = CommentStyle.None;
        var paragraphs = 0;
        void Add(string value, CommentStyle style)
        {
            text.Append(value);
            styles.AddRange(Enumerable.Repeat(style, value.Length));
        }

        try
        {
            using var reader = XmlReader.Create(new StringReader(richText), Settings);
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        if (reader.LocalName == "br" || (reader.LocalName == "p" && paragraphs++ > 0))
                        {
                            Add("\n", CommentStyle.None);
                        }

                        if (!reader.IsEmptyElement)
                        {
                            open.Push(current);
                            current = Apply(current, reader.LocalName, reader.GetAttribute("style"));
                        }

                        break;
                    case XmlNodeType.EndElement:
                        current = open.Pop();
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                    case XmlNodeType.Whitespace when paragraphs > 0: // before the first paragraph it only formats the XML
                        Add(reader.Value, current);
                        break;
                }
            }
        }
        catch (XmlException)
        {
            return null;
        }

        return (text.ToString(), styles);
    }

    private static CommentStyle Apply(CommentStyle style, string element, string? css)
    {
        style |= element switch
        {
            "b" or "strong" => CommentStyle.Bold,
            "i" or "em" => CommentStyle.Italic,
            "u" => CommentStyle.Underline,
            _ => CommentStyle.None,
        };
        foreach (var declaration in (css ?? string.Empty).Split(';'))
        {
            var colon = declaration.IndexOf(':', StringComparison.Ordinal);
            if (colon < 0)
            {
                continue;
            }

            var words = declaration[(colon + 1)..].ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var (bold, italic) = (words.Any(IsBold), words.Any(w => w is "italic" or "oblique"));
            switch (declaration[..colon].Trim().ToLowerInvariant())
            {
                case "font-weight":
                    style = With(style, CommentStyle.Bold, bold);
                    break;
                case "font-style":
                    style = With(style, CommentStyle.Italic, italic);
                    break;
                case "font":
                    style = With(With(style, CommentStyle.Bold, bold), CommentStyle.Italic, italic);
                    break;
                case "text-decoration":
                    style = With(style, CommentStyle.Underline, words.Contains("underline"));
                    break;
            }
        }

        return style;
    }

    private static bool IsBold(string word) => word is "bold" or "bolder" or "600" or "700" or "800" or "900";

    private static CommentStyle With(CommentStyle style, CommentStyle flag, bool on) => on ? style | flag : style & ~flag;
}

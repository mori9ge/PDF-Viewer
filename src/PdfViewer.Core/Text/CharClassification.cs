namespace PdfViewer.Core.Text;

/// <summary>How a character takes part in hit testing, line building, selection and copying.</summary>
public enum CharClassification : byte
{
    /// <summary>Running text of the main stream (the orientation with the most characters).</summary>
    Body = 0,

    /// <summary>Text of another orientation (e.g. a margin note rotated by 90°). Own lines, own reading order.</summary>
    Rotated = 1,

    /// <summary>Far larger than the running text (watermark, background logo). Excluded, but kept in the model.</summary>
    Decorative = 2,

    /// <summary>Drawn twice at nearly the same place (pseudo-bold, shadow text). Excluded, but kept in the model.</summary>
    Duplicate = 3,

    /// <summary>
    /// A vertical bar glyph in the gutter between two text columns (a table rule read by an OCR, or typed). Excluded,
    /// but kept in the model (see <see cref="ColumnDetector"/>).
    /// </summary>
    TableRule = 4,
}

public static class CharClassificationExtensions
{
    /// <summary>Excluded characters are neither hit, selected, laid out into lines nor copied.</summary>
    public static bool IsExcluded(this CharClassification c) => c is CharClassification.Decorative or CharClassification.Duplicate or CharClassification.TableRule;
}

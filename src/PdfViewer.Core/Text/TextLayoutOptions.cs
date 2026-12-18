namespace PdfViewer.Core.Text;

/// <summary>
/// All thresholds of character classification, line building and hit testing in one place.
/// Lengths are in page points unless stated otherwise; factors relate to medians of a text stream.
/// </summary>
public sealed record TextLayoutOptions
{
    public static TextLayoutOptions Default { get; } = new();

    /// <summary>A character counts as 0/90/180/270° if its angle deviates by at most this many degrees.</summary>
    public double AngleTolerance { get; init; } = 5;

    /// <summary>
    /// Axis-aligned characters whose font size (or box height across the reading direction) exceeds this multiple
    /// of the main-stream median are decorative (watermark, background lettering).
    /// </summary>
    public double DecorativeSizeFactor { get; init; } = 4.0;

    /// <summary>Same as <see cref="DecorativeSizeFactor"/> for characters at other angles (e.g. a diagonal watermark).</summary>
    public double DecorativeSizeFactorOtherAngle { get; init; } = 2.0;

    /// <summary>Medians need at least this many main-stream characters; with fewer nothing is decorative.</summary>
    public int MinCharsForStatistics { get; init; } = 8;

    /// <summary>Duplicate: same character and intersection area / smaller box area at least this ratio.</summary>
    public double DuplicateOverlapRatio { get; init; } = 0.7;

    /// <summary>
    /// Line clustering: a character joins a line if its center (across the reading direction) is within this fraction
    /// of the stream's median character height from the line's reference center.
    /// </summary>
    public double LineCenterTolerance { get; init; } = 0.6;

    /// <summary>Characters taller than this multiple of the median height do not count for the line band.</summary>
    public double LineBandOutlierFactor { get; init; } = 2.5;

    /// <summary>
    /// A row is split into separate lines at gaps wider than this multiple of the median character height
    /// (OCR noise in the margin, labels far left, distant columns). Normal word gaps and narrow column gutters stay.
    /// </summary>
    public double RowSplitGapFactor { get; init; } = 3.0;

    /// <summary>
    /// Columns (see <see cref="ColumnDetector"/>): a text column is at least this many median character widths wide;
    /// 0 turns the column detection off (rows then run across all columns).
    /// </summary>
    public int ColumnMinChars { get; init; } = 15;

    /// <summary>Columns: each column has at least this many lines.</summary>
    public int ColumnMinLines { get; init; } = 3;

    /// <summary>
    /// Columns: a gutter is an empty vertical strip over the whole block at least this multiple of the median
    /// character height wide (word gaps of justified text do not line up over a whole column).
    /// </summary>
    public double ColumnGutterFactor { get; init; } = 1.0;

    /// <summary>
    /// Columns: blocks above or below the columns (headings, running heads, footers, text over a table) are cut off at
    /// horizontal gaps of at least this multiple of the median character height.
    /// </summary>
    public double ColumnBlockGapFactor { get; init; } = 0.8;

    /// <summary>
    /// Columns: at least this share of a column's consecutive line pairs must be full (the next line's first word would
    /// not have fit), i.e. running text wrapped in the column. Table cells with one entry per line are no columns.
    /// </summary>
    public double ColumnFlowRatio { get; init; } = 0.5;

    /// <summary>
    /// Scanned pages with own OCR (see <see cref="OcrTextMerger"/>): a word of the PDF's text layer is dropped when OCR
    /// words on its line cover at least this share of its width (the OCR read it, too).
    /// </summary>
    public double OcrCoverageRatio { get; init; } = 0.3;

    /// <summary>
    /// Scanned pages with own OCR: an uncovered layer word is only kept if an OCR word on its line lies within this
    /// multiple of its height (a word the OCR skipped); farther away it is noise of the scanner's OCR.
    /// </summary>
    public double OcrNeighborGapFactor { get; init; } = 2.0;

    /// <summary>
    /// Scanned pages with own OCR: an OCR line with a gap between two words wider than this multiple of its height, or
    /// starting that far right of its neighbours, is recognized again on its own (see <see cref="OcrGapFinder"/>).
    /// </summary>
    public double OcrGapFactor { get; init; } = 1.5;

    /// <summary>
    /// Margin labels ("Lösung:", "Beispiel:" left of the text column) have at most this many visible characters;
    /// 0 turns the detection off. They form their own stream, so selections and copies of the text skip them.
    /// </summary>
    public int MarginLabelMaxChars { get; init; } = 30;

    /// <summary>Margin labels are at most this share of the typical text line wide.</summary>
    public double MarginLabelMaxWidth { get; init; } = 0.3;

    /// <summary>A character of another stream is only hit if no main-stream character lies within this distance.</summary>
    public double MainStreamHitTolerance { get; init; } = 3;

    /// <summary>Highlights split a line at gaps larger than this multiple of the line height (columns).</summary>
    public double SegmentGapFactor { get; init; } = 1.5;

    /// <summary>
    /// Copying: consecutive lines belong to one paragraph only if their centers are at most this multiple of the
    /// typical line pitch apart (more space means a new paragraph, see <see cref="ParagraphDetector"/>).
    /// </summary>
    public double ParagraphPitchFactor { get; init; } = 1.4;

    /// <summary>Copying: a line indented by more than this multiple of the line height starts a new paragraph.</summary>
    public double ParagraphIndentFactor { get; init; } = 1.0;

    /// <summary>Copying inserts a space where the gap exceeds this multiple of the line height and no space exists.</summary>
    public double SpaceGapFactor { get; init; } = 0.15;
}

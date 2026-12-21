using System.Diagnostics;
using PdfViewer.Core;
using PdfViewer.Core.Search;
using PdfViewer.Core.Text;
using PDFiumCore;

namespace PdfViewer.Pdfium;

/// <summary>
/// Time of every step of the text extraction of one page in milliseconds (phase J3.1, decision 68). The steps are those
/// of <see cref="PdfiumDocument.GetPageText(int, int, CancellationToken)"/>, measured one after another (each per-character
/// call in its own pass over the page, so the passes can be compared).
/// </summary>
/// <param name="Page">Page index.</param>
/// <param name="Chars">Characters PDFium reports (FPDFText_CountChars).</param>
/// <param name="KeptChars">Characters of the resulting <see cref="PageText"/>.</param>
/// <param name="LoadPage">FPDF_LoadPage (parses the content stream).</param>
/// <param name="LoadTextPage">FPDFText_LoadPage (PDFium's own text analysis).</param>
/// <param name="CountChars">FPDFText_CountChars.</param>
/// <param name="BulkText">FPDFText_GetText for the whole page in one call.</param>
/// <param name="UnicodeAndGenerated">FPDFText_GetUnicode + FPDFText_IsGenerated per character.</param>
/// <param name="Boxes">FPDFText_GetLooseCharBox (or the tight box) per character, plus the display transform.</param>
/// <param name="AngleAndFontSize">FPDFText_GetCharAngle + FPDFText_GetFontSize per character.</param>
/// <param name="ScanCheck">Walking the page objects for the scan detection (<see cref="PageText.IsScanWithTextLayer"/>).</param>
/// <param name="Layout">The <see cref="PageText"/> constructor: classification, streams, lines, reading order, paragraphs.</param>
/// <param name="SearchText">Preparing the page for the search (<see cref="SearchablePageText.Build"/>).</param>
/// <param name="CacheInsert">Adding the text to an LRU text store like the app's (<see cref="PageTextCache.CreateStore"/>).</param>
/// <param name="InteropCalls">Native calls of the per-character passes.</param>
public sealed record PageTextProfile(
    int Page,
    int Chars,
    int KeptChars,
    double LoadPage,
    double LoadTextPage,
    double CountChars,
    double BulkText,
    double UnicodeAndGenerated,
    double Boxes,
    double AngleAndFontSize,
    double ScanCheck,
    double Layout,
    double SearchText,
    double CacheInsert,
    long InteropCalls)
{
    /// <summary>Everything the old text path did for a page (the bulk text call is not part of it).</summary>
    public double Total => LoadPage + LoadTextPage + CountChars + UnicodeAndGenerated + Boxes + AngleAndFontSize + ScanCheck + Layout + SearchText + CacheInsert;

    /// <summary>The per-character native calls (what a bulk call could replace).</summary>
    public double PerCharacter => UnicodeAndGenerated + Boxes + AngleAndFontSize;
}

public sealed partial class PdfiumDocument
{
    /// <summary>
    /// Extracts the text of a page like <see cref="GetPageText(int, int, CancellationToken)"/> (rotation 0) and measures every
    /// step (decision 68). The page is loaded freshly (not from the page cache) and closed again; the PDFium lock is held
    /// for the native steps only, the layout runs outside it as in the app. With <paramref name="store"/> the text is added
    /// to it (under the page index as source page of source 0). Diagnostics only.
    /// </summary>
    public PageTextProfile ProfilePageText(int pageIndex, Core.Caching.LruCache<Core.Documents.PageRef, PageText>? store = null) =>
        Profile(pageIndex, store).Profile;

    /// <summary>
    /// The page text exactly as the text extraction before phase J3 built it (one <c>FPDFText_GetUnicode</c> per character,
    /// the layout of the full <see cref="PageText"/>): the reference of the regression tests (decision 69).
    /// </summary>
    public PageText GetPageTextReference(int pageIndex) => Profile(pageIndex, null).Text;

    private (PageTextProfile Profile, PageText Text) Profile(int pageIndex, Core.Caching.LruCache<Core.Documents.PageRef, PageText>? store)
    {
        var sw = new Stopwatch();
        double Lap()
        {
            var ms = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            return ms;
        }

        double loadPage, loadTextPage, countChars, bulk, unicode, boxes, angles, scan;
        var isScan = false;
        long calls = 0;
        var chars = new List<char>();
        var boxList = new List<CharBox>();
        var metrics = new List<CharMetrics>();
        int count;
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            sw.Start();
            var page = fpdfview.FPDF_LoadPage(_document, pageIndex);
            if (page is null || page.__Instance == IntPtr.Zero)
            {
                throw new InvalidOperationException($"Seite {pageIndex + 1} kann nicht geladen werden.");
            }

            try
            {
                loadPage = Lap();
                var textPage = fpdf_text.FPDFTextLoadPage(page);
                loadTextPage = Lap();
                if (textPage is null || textPage.__Instance == IntPtr.Zero)
                {
                    return (new PageTextProfile(pageIndex, 0, 0, loadPage, loadTextPage, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), PageText.Empty(pageIndex));
                }

                try
                {
                    count = Math.Max(0, fpdf_text.FPDFTextCountChars(textPage));
                    countChars = Lap();

                    var buffer = new ushort[count + 1];
                    if (count > 0)
                    {
                        fpdf_text.FPDFTextGetText(textPage, 0, count, ref buffer[0]);
                    }

                    bulk = Lap();

                    // Pass 1: characters and the generated flag (what decides which characters get geometry).
                    var codes = new char[count];
                    var generated = new bool[count];
                    for (var i = 0; i < count; i++)
                    {
                        var code = fpdf_text.FPDFTextGetUnicode(textPage, i);
                        codes[i] = code is 0 or > 0xFFFF ? '�' : (char)code;
                        generated[i] = fpdf_text.FPDFTextIsGenerated(textPage, i) == 1 || codes[i] is '\r' or '\n';
                    }

                    calls += 2L * count;
                    unicode = Lap();

                    // Pass 2: boxes in display coordinates (the same transform as GetPageText).
                    var displaySize = GetPageSize(pageIndex, 0);
                    var matrix = GetPageToDisplayMatrix(page, displaySize, 0);
                    var rawBoxes = new CharBox[count];
                    using (var rect = new FS_RECTF_())
                    {
                        for (var i = 0; i < count; i++)
                        {
                            if (!generated[i])
                            {
                                rawBoxes[i] = GetDisplayBox(textPage, i, rect, matrix);
                                calls++;
                            }
                        }
                    }

                    boxes = Lap();

                    // Pass 3: angle and font size.
                    var pageRotation = fpdf_edit.FPDFPageGetRotation(page) * 90;
                    var rawMetrics = new CharMetrics[count];
                    for (var i = 0; i < count; i++)
                    {
                        if (!generated[i])
                        {
                            rawMetrics[i] = GetMetrics(textPage, i, pageRotation);
                            calls += 2;
                        }
                    }

                    angles = Lap();

                    // Same filtering as GetPageText: generated characters belong to the preceding one, text outside the
                    // visible area is dropped.
                    var visibleArea = new RectD(0, 0, displaySize.Width, displaySize.Height);
                    var lastPositionedVisible = true;
                    for (var i = 0; i < count; i++)
                    {
                        if (generated[i])
                        {
                            if (lastPositionedVisible)
                            {
                                chars.Add(codes[i]);
                                boxList.Add(CharBox.None);
                                metrics.Add(CharMetrics.Generated);
                            }

                            continue;
                        }

                        var box = rawBoxes[i];
                        if (box.HasBox && !box.ToRect().Inflate(0.01, 0.01).IntersectsWith(visibleArea))
                        {
                            lastPositionedVisible = false;
                            continue;
                        }

                        lastPositionedVisible = true;
                        chars.Add(codes[i]);
                        boxList.Add(box);
                        metrics.Add(rawMetrics[i]);
                    }

                    sw.Restart();
                    isScan = count > 0 && IsScanWithTextLayer(page);
                    scan = Lap();
                }
                finally
                {
                    fpdf_text.FPDFTextClosePage(textPage);
                }
            }
            finally
            {
                // The form environment never saw this page handle (no FORM_OnAfterLoadPage), so it is closed directly.
                fpdfview.FPDF_ClosePage(page);
            }
        }

        sw.Restart();
        var text = count <= 0
            ? PageText.Empty(pageIndex)
            : SectionSignCorrector.Correct(new RawPageText(pageIndex, new string(chars.ToArray()), boxList.ToArray(), metrics.ToArray(), isScan)).ToPageText();
        var layout = Lap();
        _ = SearchablePageText.Build(pageIndex, text);
        var search = Lap();
        store?.Add(new Core.Documents.PageRef(0, pageIndex), text, 1);
        var insert = Lap();
        return (new PageTextProfile(pageIndex, count, text.Length, loadPage, loadTextPage, countChars, bulk, unicode, boxes, angles, scan, layout, search, insert, calls), text);
    }
}

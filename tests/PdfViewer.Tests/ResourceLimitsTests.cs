using PdfViewer.Core;
using PdfViewer.Core.Limits;

namespace PdfViewer.Tests;

/// <summary>Limits for files before they are unpacked (decision 108).</summary>
public class ResourceLimitsTests
{
    private const long MiB = 1024 * 1024;

    // ---------------------------------------------------------------- file size

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(ResourceLimits.AskFileBytes - 1)]
    public void FileSize_BelowTheQuestion_IsAllowed(long bytes) =>
        Assert.Equal(ResourceVerdictKind.Allowed, ResourceLimits.CheckFileSize(bytes).Kind);

    [Theory]
    [InlineData(ResourceLimits.AskFileBytes)]
    [InlineData(600 * MiB)]
    [InlineData(ResourceLimits.MaxFileBytes)]
    public void FileSize_From512MB_Asks(long bytes)
    {
        var verdict = ResourceLimits.CheckFileSize(bytes);
        Assert.Equal(ResourceVerdictKind.Ask, verdict.Kind);
        Assert.Contains("Arbeitsspeicher", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void FileSize_Of600MB_NamesTheSize() =>
        Assert.Contains("600 MB", ResourceLimits.CheckFileSize(600 * MiB).Reason, StringComparison.Ordinal);

    [Theory]
    [InlineData(ResourceLimits.MaxFileBytes + 1)]
    [InlineData(long.MaxValue)]
    [InlineData(-1)]
    [InlineData(long.MinValue)]
    public void FileSize_AboveTheMaximumOrNegative_IsRejected(long bytes)
    {
        var verdict = ResourceLimits.CheckFileSize(bytes);
        Assert.Equal(ResourceVerdictKind.Rejected, verdict.Kind);
        Assert.False(string.IsNullOrWhiteSpace(verdict.Reason));
    }

    // ---------------------------------------------------------------- images

    [Theory]
    [InlineData(1, 1)]
    [InlineData(10_000, 10_000)] // exactly 100 megapixels
    [InlineData(1, ResourceLimits.MaxImagePixels)]
    [InlineData(4000, 3000)]
    public void Image_UpTo100Megapixels_IsAllowed(long width, long height) =>
        Assert.Equal(ResourceVerdictKind.Allowed, ResourceLimits.CheckImage(width, height).Kind);

    [Theory]
    [InlineData(10_000, 10_001)]
    [InlineData(1, ResourceLimits.MaxImagePixels + 1)]
    [InlineData(20_000, 20_000)]
    [InlineData(60_000, 60_000)]
    [InlineData(int.MaxValue, int.MaxValue)]
    public void Image_Above100Megapixels_IsRejected(long width, long height)
    {
        var verdict = ResourceLimits.CheckImage(width, height);
        Assert.Equal(ResourceVerdictKind.Rejected, verdict.Kind);
        Assert.Contains("100 Megapixel", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(long.MaxValue, long.MaxValue)] // the product overflows a long
    [InlineData(long.MaxValue, 2)]
    [InlineData(4_294_967_296, 4_294_967_296)]
    public void Image_WhosePixelCountOverflows_IsRejected(long width, long height) =>
        Assert.Equal(ResourceVerdictKind.Rejected, ResourceLimits.CheckImage(width, height).Kind);

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    [InlineData(-1, 100)]
    [InlineData(100, -5)]
    [InlineData(long.MinValue, long.MinValue)] // the product of two negatives would be positive
    [InlineData(-10_000, -10_000)]
    public void Image_WithZeroOrNegativeSize_IsRejected(long width, long height)
    {
        var verdict = ResourceLimits.CheckImage(width, height);
        Assert.Equal(ResourceVerdictKind.Rejected, verdict.Kind);
        Assert.Contains("ungültige Maße", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Image_WithoutFrames_IsRejected() =>
        Assert.Equal(ResourceVerdictKind.Rejected, ResourceLimits.CheckImage(Array.Empty<PixelSize>()).Kind);

    [Fact]
    public void Tiff_With500Frames_IsAllowed() =>
        Assert.Equal(ResourceVerdictKind.Allowed, ResourceLimits.CheckImage(Frames(500, 400, 400)).Kind);

    [Fact]
    public void Tiff_With501Frames_IsRejected()
    {
        var verdict = ResourceLimits.CheckImage(Frames(501, 10, 10));
        Assert.Equal(ResourceVerdictKind.Rejected, verdict.Kind);
        Assert.Contains("501 Seiten", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(long.MaxValue)]
    [InlineData(int.MaxValue + 1L)]
    [InlineData(1_000_000)]
    public void Tiff_WithHugeFrameCount_IsRejectedWithoutReadingTheFrames(long frameCount)
    {
        var read = 0;
        IEnumerable<PixelSize> Frames()
        {
            read++;
            yield return new PixelSize(10, 10);
        }

        Assert.Equal(ResourceVerdictKind.Rejected, ResourceLimits.CheckImage(frameCount, Frames()).Kind);
        Assert.Equal(0, read);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(long.MinValue)]
    public void Tiff_WithZeroOrNegativeFrameCount_IsRejected(long frameCount) =>
        Assert.Equal(ResourceVerdictKind.Rejected, ResourceLimits.CheckImage(frameCount, Array.Empty<PixelSize>()).Kind);

    [Fact]
    public void Tiff_WithOneOversizedFrame_IsRejectedAndNamesThePage()
    {
        var frames = Frames(5, 100, 100);
        frames[3] = new PixelSize(20_000, 20_000);
        var verdict = ResourceLimits.CheckImage(frames);
        Assert.Equal(ResourceVerdictKind.Rejected, verdict.Kind);
        Assert.Contains("Seite 4", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Tiff_With100ScannedA4Pages_Asks()
    {
        // 100 pages A4 at 300 dpi: 870 megapixels, measured 3,5 GB (decision 107).
        var verdict = ResourceLimits.CheckImage(Frames(100, 2480, 3508));
        Assert.Equal(ResourceVerdictKind.Ask, verdict.Kind);
        Assert.Contains("870 Megapixel", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("3,2 GB", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Tiff_PixelSumAtTheLimits()
    {
        // 25 frames of 10 megapixels = 250 megapixels: still allowed; one more pixel asks.
        Assert.Equal(ResourceVerdictKind.Allowed, ResourceLimits.CheckImage(Frames(25, 10_000, 1_000)).Kind);
        var oneMore = Frames(25, 10_000, 1_000);
        oneMore[0] = new PixelSize(10_001, 1_000);
        Assert.Equal(ResourceVerdictKind.Ask, ResourceLimits.CheckImage(oneMore).Kind);

        // 10 frames of 100 megapixels = 1000 megapixels: asks; above it is rejected.
        Assert.Equal(ResourceVerdictKind.Ask, ResourceLimits.CheckImage(Frames(10, 10_000, 10_000)).Kind);
        Assert.Equal(ResourceVerdictKind.Rejected, ResourceLimits.CheckImage(Frames(11, 10_000, 10_000)).Kind);
    }

    [Fact]
    public void Tiff_With500FramesOf100Megapixels_IsRejectedWithoutOverflow()
    {
        var verdict = ResourceLimits.CheckImage(Frames(500, 10_000, 10_000));
        Assert.Equal(ResourceVerdictKind.Rejected, verdict.Kind);
        Assert.Contains("50.000 Megapixel", verdict.Reason, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- PDF page count

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(ResourceLimits.AskPageCount)]
    public void PageCount_UpTo100000_IsAllowed(long pages) =>
        Assert.Equal(ResourceVerdictKind.Allowed, ResourceLimits.CheckPageCount(pages).Kind);

    [Theory]
    [InlineData(ResourceLimits.AskPageCount + 1)]
    [InlineData(ResourceLimits.MaxPageCount)]
    public void PageCount_Above100000_Asks(long pages)
    {
        var verdict = ResourceLimits.CheckPageCount(pages);
        Assert.Equal(ResourceVerdictKind.Ask, verdict.Kind);
        Assert.Contains("Arbeitsspeicher", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void PageCount_OfAMillion_EstimatesTheMeasuredMemory() =>
        Assert.Contains("2,3 GB", ResourceLimits.CheckPageCount(1_000_000).Reason, StringComparison.Ordinal);

    [Theory]
    [InlineData(ResourceLimits.MaxPageCount + 1)]
    [InlineData(int.MaxValue)]
    [InlineData(long.MaxValue)]
    [InlineData(-1)]
    [InlineData(long.MinValue)]
    public void PageCount_AboveAMillionOrNegative_IsRejected(long pages) =>
        Assert.Equal(ResourceVerdictKind.Rejected, ResourceLimits.CheckPageCount(pages).Kind);

    // ---------------------------------------------------------------- PDF page size

    [Theory]
    [InlineData(595, 842)]
    [InlineData(ResourceLimits.MinPageSide, ResourceLimits.MinPageSide)]
    [InlineData(ResourceLimits.MaxRegularPageSide, ResourceLimits.MaxRegularPageSide)]
    [InlineData(1, 14_400)]
    public void PageSize_WithinThePdfRange_IsAllowed(double width, double height) =>
        Assert.Equal(ResourceVerdictKind.Allowed, ResourceLimits.CheckPageSize(width, height).Kind);

    [Theory]
    [InlineData(14_400.01, 100)]
    [InlineData(100, 28_346)] // a 10 m roll plot
    [InlineData(ResourceLimits.MaxPageSide, ResourceLimits.MaxPageSide)]
    public void PageSize_AboveThePdfLimit_Asks(double width, double height)
    {
        var verdict = ResourceLimits.CheckPageSize(width, height);
        Assert.Equal(ResourceVerdictKind.Ask, verdict.Kind);
        Assert.Contains("14.400 pt", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.999, 100)]
    [InlineData(0.001, 0.001)]
    [InlineData(double.Epsilon, 1)]
    public void PageSize_BelowOnePoint_Asks(double width, double height) =>
        Assert.Equal(ResourceVerdictKind.Ask, ResourceLimits.CheckPageSize(width, height).Kind);

    [Theory]
    [InlineData(200_000.01, 100)]
    [InlineData(100, 1e7)]
    [InlineData(1e9, 1e9)]
    [InlineData(3e38, 3e38)]
    [InlineData(double.MaxValue, double.MaxValue)]
    public void PageSize_AboveTheMaximum_IsRejected(double width, double height)
    {
        var verdict = ResourceLimits.CheckPageSize(width, height);
        Assert.Equal(ResourceVerdictKind.Rejected, verdict.Kind);
        Assert.Contains("200.000 pt", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    [InlineData(-595, 842)]
    [InlineData(double.NaN, 100)]
    [InlineData(100, double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity, double.NegativeInfinity)]
    public void PageSize_ZeroNegativeOrNotANumber_IsRejected(double width, double height)
    {
        var verdict = ResourceLimits.CheckPageSize(width, height);
        Assert.Equal(ResourceVerdictKind.Rejected, verdict.Kind);
        Assert.Contains("ungültige Größe", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void PageSizes_TakeTheStrictestPageAndNameIt()
    {
        var sizes = new[] { new SizeD(595, 842), new SizeD(20_000, 842), new SizeD(1e9, 842), new SizeD(30_000, 842), new SizeD(2e9, 842) };
        var verdict = ResourceLimits.CheckPageSizes(sizes);
        Assert.Equal(ResourceVerdictKind.Rejected, verdict.Kind);
        Assert.StartsWith("Seite 3 ", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("Das betrifft 2 Seiten.", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void PageSizes_OfRegularPages_AreAllowed()
    {
        Assert.Equal(ResourceVerdict.Allowed, ResourceLimits.CheckPageSizes(Enumerable.Repeat(new SizeD(595, 842), 1000).ToArray()));
        Assert.Equal(ResourceVerdict.Allowed, ResourceLimits.CheckPageSizes(Array.Empty<SizeD>()));
    }

    [Fact]
    public void PageSizes_OfASinglePage_SayDieSeite()
    {
        var verdict = ResourceLimits.CheckPageSizes(new[] { new SizeD(20_000, 20_000) });
        Assert.Equal(ResourceVerdictKind.Ask, verdict.Kind);
        Assert.StartsWith("Die Seite ist 20.000 × 20.000 pt (7,06 × 7,06 m)", verdict.Reason, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- verdicts and consent

    [Fact]
    public void Combine_KeepsTheStricterVerdictAndJoinsQuestions()
    {
        var ask1 = ResourceVerdict.Ask("Eins.");
        var ask2 = ResourceVerdict.Ask("Zwei.");
        var no = ResourceVerdict.Reject("Nein.");
        Assert.Equal(ask1, ResourceVerdict.Combine(ResourceVerdict.Allowed, ask1));
        Assert.Equal(no, ResourceVerdict.Combine(ask1, no));
        Assert.Equal(no, ResourceVerdict.Combine(no, ResourceVerdict.Allowed));
        Assert.Equal("Eins. Zwei.", ResourceVerdict.Combine(ask1, ask2).Reason);
        Assert.Equal(ask1, ResourceVerdict.Combine(ask1, ask1));
        Assert.Equal(ResourceVerdict.Allowed, ResourceVerdict.Combine(ResourceVerdict.Allowed, ResourceVerdict.Allowed));
    }

    [Fact]
    public void Consent_AsksOnlyForQuestionsAndRemembersTheAnswer()
    {
        var asked = new List<string>();
        var consent = new ResourceConsent(v =>
        {
            asked.Add(v.Reason);
            return v.Reason == "Ja?";
        });

        Assert.Equal(ResourceDecision.Proceed, consent.Decide(ResourceVerdict.Allowed));
        Assert.Equal(ResourceDecision.Rejected, consent.Decide(ResourceVerdict.Reject("Zu groß.")));
        Assert.Empty(asked);

        Assert.Equal(ResourceDecision.Proceed, consent.Decide(ResourceVerdict.Ask("Ja?")));
        Assert.Equal(ResourceDecision.Declined, consent.Decide(ResourceVerdict.Ask("Nein?")));
        Assert.Equal(ResourceDecision.Proceed, consent.Decide(ResourceVerdict.Ask("Ja?"))); // a retry after the password prompt
        Assert.Equal(ResourceDecision.Declined, consent.Decide(ResourceVerdict.Ask("Nein?")));
        Assert.Equal(new[] { "Ja?", "Nein?" }, asked);
        Assert.Equal(2, consent.QuestionsAsked);
    }

    [Fact]
    public void Consent_AnswerYesKeepsRejections()
    {
        var yes = ResourceConsent.AnswerYes();
        Assert.Equal(ResourceDecision.Proceed, yes.Decide(ResourceVerdict.Ask("?")));
        Assert.Equal(ResourceDecision.Rejected, yes.Decide(ResourceVerdict.Reject("!")));
        Assert.Equal(ResourceDecision.Declined, ResourceConsent.AnswerNo().Decide(ResourceVerdict.Ask("?")));
    }

    private static PixelSize[] Frames(int count, long width, long height) =>
        Enumerable.Repeat(new PixelSize(width, height), count).ToArray();
}

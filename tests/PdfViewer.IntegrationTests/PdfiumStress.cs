using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using PDFiumCore;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Stress test of PDFium without the global lock (phase J3.4, decision 71): several threads, each with its own document
/// instance opened from the same memory buffer, extract text and render pages at the same time. Every result (a hash of
/// the text and boxes, or of the rendered pixels) is compared with a single-threaded reference run. It deliberately
/// bypasses <c>PdfiumLibrary.Sync</c>: an unsafe PDFium shows up as a crash of the test process (access violation) or
/// as results that differ from the reference. Plain static code without xUnit, so it can also run in a console host.
/// </summary>
internal static class PdfiumStress
{
    /// <summary>Outcome of a run.</summary>
    /// <param name="Operations">Text extractions and renders done concurrently.</param>
    /// <param name="Mismatches">Results that differ from the single-threaded reference.</param>
    /// <param name="Failures">Operations that threw (e.g. a page that could not be loaded).</param>
    public sealed record Result(int Threads, int Pages, int Rounds, long Operations, long Mismatches, long Failures, TimeSpan Elapsed, IReadOnlyList<string> Samples);

    private static readonly object InitGate = new();
    private static bool _initialized;

    /// <param name="render">Rendering mixed in (half of the operations); false: text extraction only.</param>
    /// <param name="serialize">
    /// A lock taken around every PDFium call (opening, every page operation, closing), as the app does with
    /// <c>PdfiumLibrary.Sync</c>; null: no lock at all (what is being tested for safety).
    /// </param>
    public static Result Run(string pdfPath, int threads, int rounds, int maxPages = int.MaxValue, bool render = true, object? serialize = null)
    {
        var bytes = File.ReadAllBytes(pdfPath);
        var buffer = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, buffer, bytes.Length);
            Init();
            var pageCount = WithDocument(buffer, bytes.Length, doc => fpdfview.FPDF_GetPageCount(doc));
            var pages = Math.Min(pageCount, maxPages);

            // Reference: every operation once, single-threaded.
            var reference = WithDocument(buffer, bytes.Length, doc =>
            {
                var map = new Dictionary<(int Page, bool Render), ulong>();
                for (var p = 0; p < pages; p++)
                {
                    map[(p, false)] = TextHash(doc, p);
                    map[(p, true)] = RenderHash(doc, p);
                }

                return map;
            });

            long operations = 0, mismatches = 0, failures = 0;
            var samples = new ConcurrentQueue<string>();
            var sw = Stopwatch.StartNew();
            var workers = Enumerable.Range(0, threads).Select(t => new Thread(() =>
            {
                var rnd = new Random(1000 + t);
                WithDocument(buffer, bytes.Length, serialize, doc =>
                {
                    for (var round = 0; round < rounds; round++)
                    {
                        // Every thread walks the pages in its own random order; text and rendering alternate by thread.
                        foreach (var p in Enumerable.Range(0, pages).OrderBy(_ => rnd.Next()))
                        {
                            var renders = render && ((p + t + round) & 1) == 1;
                            try
                            {
                                var hash = Locked(serialize, () => renders ? RenderHash(doc, p) : TextHash(doc, p));
                                Interlocked.Increment(ref operations);
                                if (hash != reference[(p, renders)])
                                {
                                    Interlocked.Increment(ref mismatches);
                                    if (samples.Count < 10)
                                    {
                                        samples.Enqueue($"thread {t} round {round} page {p} {(renders ? "render" : "text")}: {hash:X16} instead of {reference[(p, renders)]:X16}");
                                    }
                                }
                            }
#pragma warning disable CA1031 // The stress test counts every failure instead of stopping at the first.
                            catch (Exception ex)
#pragma warning restore CA1031
                            {
                                Interlocked.Increment(ref failures);
                                samples.Enqueue($"thread {t} page {p}: {ex.Message}");
                            }
                        }
                    }

                    return 0;
                });
            })
            { IsBackground = true, Name = $"PDFium stress {t}" }).ToList();

            workers.ForEach(w => w.Start());
            workers.ForEach(w => w.Join());
            return new Result(threads, pages, rounds, operations, mismatches, failures, sw.Elapsed, samples.ToList());
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void Init()
    {
        lock (InitGate)
        {
            if (!_initialized)
            {
                fpdfview.FPDF_InitLibrary();
                _initialized = true;
            }
        }
    }

    private static T Locked<T>(object? gate, Func<T> action)
    {
        if (gate is null)
        {
            return action();
        }

        lock (gate)
        {
            return action();
        }
    }

    private static T WithDocument<T>(IntPtr buffer, int length, Func<FpdfDocumentT, T> action) => WithDocument(buffer, length, null, action);

    private static T WithDocument<T>(IntPtr buffer, int length, object? serialize, Func<FpdfDocumentT, T> action)
    {
        var doc = Locked(serialize, () => fpdfview.FPDF_LoadMemDocument64(buffer, (ulong)length, null));
        if (doc is null || doc.__Instance == IntPtr.Zero)
        {
            throw new InvalidOperationException("document could not be opened");
        }

        try
        {
            return action(doc);
        }
        finally
        {
            Locked(serialize, () =>
            {
                fpdfview.FPDF_CloseDocument(doc);
                return 0;
            });
        }
    }

    /// <summary>Hash of the page text (one call for the characters) and every character's loose box.</summary>
    private static ulong TextHash(FpdfDocumentT doc, int index)
    {
        var page = fpdfview.FPDF_LoadPage(doc, index);
        try
        {
            var textPage = fpdf_text.FPDFTextLoadPage(page);
            try
            {
                var count = fpdf_text.FPDFTextCountChars(textPage);
                var hash = 14695981039346656037UL;
                if (count <= 0)
                {
                    return hash;
                }

                var text = new ushort[count + 1];
                fpdf_text.FPDFTextGetText(textPage, 0, count, ref text[0]);
                using var rect = new FS_RECTF_();
                for (var i = 0; i < count; i++)
                {
                    hash = Mix(hash, text[i]);
                    if (fpdf_text.FPDFTextGetLooseCharBox(textPage, i, rect) != 0)
                    {
                        hash = Mix(hash, (ulong)BitConverter.SingleToInt32Bits(rect.Left));
                        hash = Mix(hash, (ulong)BitConverter.SingleToInt32Bits(rect.Top));
                    }

                    hash = Mix(hash, (ulong)BitConverter.DoubleToInt64Bits(fpdf_text.FPDFTextGetFontSize(textPage, i)));
                }

                return hash;
            }
            finally
            {
                fpdf_text.FPDFTextClosePage(textPage);
            }
        }
        finally
        {
            fpdfview.FPDF_ClosePage(page);
        }
    }

    /// <summary>Hash of the page rendered at 300 × 400 pixels (glyphs, fills, images).</summary>
    private static unsafe ulong RenderHash(FpdfDocumentT doc, int index)
    {
        const int width = 300, height = 400;
        var page = fpdfview.FPDF_LoadPage(doc, index);
        var bitmap = fpdfview.FPDFBitmapCreate(width, height, 1);
        try
        {
            fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, width, height, 0xFFFFFFFF);
            fpdfview.FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, 0, 0x04);
            var stride = fpdfview.FPDFBitmapGetStride(bitmap);
            var pixels = (byte*)fpdfview.FPDFBitmapGetBuffer(bitmap);
            var hash = 14695981039346656037UL;
            for (var y = 0; y < height; y++)
            {
                var row = (ulong*)(pixels + (y * stride));
                for (var x = 0; x < width * 4 / 8; x++)
                {
                    hash = Mix(hash, row[x]);
                }
            }

            return hash;
        }
        finally
        {
            fpdfview.FPDFBitmapDestroy(bitmap);
            fpdfview.FPDF_ClosePage(page);
        }
    }

    private static ulong Mix(ulong hash, ulong value) => (hash ^ value) * 1099511628211UL;
}

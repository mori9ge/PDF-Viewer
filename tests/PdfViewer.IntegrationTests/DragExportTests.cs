using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using PdfViewer.App.Documents;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Documents;
using PdfViewer.Core.IO;
using PdfViewer.Pdfium;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Dragging pages out of the sidebar: the export PDF and the lazy FileDrop exactly as an OLE drop target (Explorer)
/// sees it through COM.
/// </summary>
public sealed class DragExportTests : IDisposable
{
    private const short CfHdrop = 15;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "PdfViewerDragTest-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Export_contains_the_dragged_pages_as_shown_with_a_readable_name()
    {
        using var sources = new PdfiumSources();
        var a = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Alpha", pages: 6)), "Bericht.pdf", null);
        var pages = new[] { new PageRef(a.Id, 4), new PageRef(a.Id, 2, 90), new PageRef(a.Id, 3) };

        var path = DragExport.Create(sources, pages, new[] { 2, 3, 4 }, "Bericht.pdf", new AppTempFolder(_root));

        Assert.Equal("Bericht_Seiten_3-5.pdf", Path.GetFileName(path));
        Assert.StartsWith(_root, path, StringComparison.OrdinalIgnoreCase);
        using var doc = PdfiumDocument.Open(path);
        Assert.Equal(3, doc.PageCount);
        Assert.StartsWith("Alpha Seite 5", doc.GetPageText(0, CancellationToken.None).Text, StringComparison.Ordinal);
        Assert.Equal(90, doc.GetPageRotation(1));
    }

    [Fact]
    public void Export_contains_the_annotations_of_the_dragged_pages()
    {
        using var sources = new PdfiumSources();
        var a = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Alpha", pages: 4)), "Bericht.pdf", null);
        var model = new PageListModel { AnnotationSource = sources };
        model.Reset(sources.PagesOf(a.Id));
        var ink = new Core.Annotations.InkAnnotation(Core.Annotations.AnnotationIds.Next(), new(0xE5, 0x39, 0x35), 2,
            new[] { (IReadOnlyList<Core.PointD>)new[] { new Core.PointD(100, 100), new Core.PointD(200, 150) } });
        model.AddAnnotations(new[] { (model[2], (Core.Annotations.Annotation)ink) });
        var store = model.Annotations;

        var path = DragExport.Create(sources, new[] { model[1], model[2] }, new[] { 1, 2 }, "Bericht.pdf", new AppTempFolder(_root), p => model.GetManagedAnnotations(store, p));

        using var doc = PdfiumDocument.Open(path);
        Assert.Empty(doc.GetImportedAnnotations(0).Items);
        var exported = Assert.Single(doc.GetImportedAnnotations(1).Inks);
        Assert.Equal(ink.Color, exported.Color);
    }

    [Fact]
    public void File_drop_is_created_only_on_the_first_com_get_data()
    {
        var created = 0;
        var file = Path.Combine(Directory.CreateDirectory(_root).FullName, "x.pdf");
        File.WriteAllText(file, "%PDF");
        var data = new PageDragData("token", new[] { 0, 2 }, () =>
        {
            created++;
            return file;
        });
        var com = (ComDataObject)new System.Windows.DataObject(data);

        // What a drop target does on DragEnter/DragOver: enumerate formats, ask whether HDROP is available.
        var formats = Enumerate(com);
        var hdrop = new FORMATETC { cfFormat = CfHdrop, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL };
        var query = com.QueryGetData(ref hdrop);
        Assert.Contains(CfHdrop, formats);
        Assert.Equal(0, query); // S_OK
        Assert.Equal(0, created);

        // On drop: GetData(HDROP) creates the file once; later requests reuse it.
        Assert.Equal(new[] { file }, GetFiles(com));
        Assert.Equal(new[] { file }, GetFiles(com));
        Assert.Equal(1, created);
        Assert.Equal(2, data.FileRequests);
    }

    [Fact]
    public void Preferred_drop_effect_is_copy_and_internal_format_needs_no_file()
    {
        var created = 0;
        var data = new PageDragData("tok", new[] { 1, 5 }, () =>
        {
            created++;
            return null;
        });
        var wpf = new System.Windows.DataObject(data);

        Assert.Equal("tok|1,5", wpf.GetData(PageDragData.Format));
        Assert.True(PageDragData.TryParse(wpf.GetData(PageDragData.Format), out var token, out var indices));
        Assert.Equal("tok", token);
        Assert.Equal(new[] { 1, 5 }, indices);
        var effect = wpf.GetData("Preferred DropEffect") as MemoryStream;
        Assert.Equal((int)System.Windows.DragDropEffects.Copy, BitConverter.ToInt32(effect!.ToArray(), 0));
        Assert.Equal(0, created);

        // A failed export is reported as "no file", not as an exception, and not retried.
        Assert.Null(wpf.GetData(System.Windows.DataFormats.FileDrop));
        Assert.Null(wpf.GetData(System.Windows.DataFormats.FileDrop));
        Assert.Equal(1, created);
    }

    private static List<short> Enumerate(ComDataObject com)
    {
        var result = new List<short>();
        var e = com.EnumFormatEtc(DATADIR.DATADIR_GET);
        var buffer = new FORMATETC[1];
        var fetched = new int[1];
        while (e.Next(1, buffer, fetched) == 0 && fetched[0] == 1)
        {
            result.Add(buffer[0].cfFormat);
        }

        return result;
    }

    /// <summary>Reads the DROPFILES structure a drop target receives.</summary>
    private static string[] GetFiles(ComDataObject com)
    {
        var format = new FORMATETC { cfFormat = CfHdrop, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL };
        com.GetData(ref format, out var medium);
        try
        {
            var p = GlobalLock(medium.unionmember);
            try
            {
                var offset = Marshal.ReadInt32(p, 0);
                var wide = Marshal.ReadInt32(p, 16) != 0;
                Assert.True(wide);
                var files = new List<string>();
                var cursor = p + offset;
                while (Marshal.PtrToStringUni(cursor) is { Length: > 0 } s)
                {
                    files.Add(s);
                    cursor += (s.Length + 1) * 2;
                }

                return files.ToArray();
            }
            finally
            {
                GlobalUnlock(medium.unionmember);
            }
        }
        finally
        {
            ReleaseStgMedium(ref medium);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr handle);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr handle);

    [DllImport("ole32.dll")]
    private static extern void ReleaseStgMedium(ref STGMEDIUM medium);
}

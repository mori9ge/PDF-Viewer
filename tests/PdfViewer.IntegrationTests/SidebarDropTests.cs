// Uses OleDropSimulator, which exists only in builds with diagnostics (debug, decision 122).
#if PDFVIEWER_DIAGNOSTICS
using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PdfViewer.App;
using PdfViewer.App.Diagnostics;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// O1.3: a real main window (off-screen) with a real document; a PNG and a JPG are dropped onto the sidebar through
/// WPF's own OLE drop target (hit test, routing, the sidebar's handlers), exactly as Explorer would deliver them. The
/// document then has two pages more, and one undo removes both.
/// </summary>
public sealed class SidebarDropTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "PdfViewerTests-" + Guid.NewGuid().ToString("N"));

    public SidebarDropTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [RequiresFact(TestRequirement.InteractiveDesktop, TestRequirement.Sandbox)]
    public void PngAndJpgDroppedOntoTheSidebar_BecomeTwoNewPages()
    {
        var pdf = Path.Combine(_dir, "drei.pdf");
        File.WriteAllBytes(pdf, TestPdfWriter.SimpleDocument("BT /F1 12 Tf 72 720 Td (Eins) Tj ET", "BT /F1 12 Tf 72 720 Td (Zwei) Tj ET", "BT /F1 12 Tf 72 720 Td (Drei) Tj ET"));
        var png = WriteImage(Path.Combine(_dir, "Foto.PNG"), new PngBitmapEncoder());
        var jpg = WriteImage(Path.Combine(_dir, "Scan.jpg"), new JpegBitmapEncoder());

        var (before, after, effect, afterUndo) = WpfHost.Run(async () =>
        {
            var window = new MainWindow
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -20000,
                Top = 0,
                Width = 1000,
                Height = 800,
                ShowActivated = false,
                PersistSettings = false,
            };
            window.Show();
            try
            {
                window.ShowSidebar(true);
                window.SetSidebarView(Core.Settings.SidebarView.Thumbnails);
                await window.OpenFileForTestAsync(pdf);
                await WpfHost.RenderAsync();
                var model = window.Canvas.Session!.Model;
                var count = model.Count;

                var thumbnails = window.Thumbnails;
                var point = thumbnails.PointToScreen(new Point(thumbnails.ActualWidth / 2, 30));
                var data = new DataObject(DataFormats.FileDrop, new[] { png, jpg });
                var (_, drop) = new OleDropSimulator(window).DragAndDrop(data, point);

                var deadline = DateTime.UtcNow.AddSeconds(20);
                while (model.Count == count && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(50);
                }

                var inserted = model.Count;
                model.Undo();
                return (count, inserted, drop, model.Count);
            }
            finally
            {
                window.DiscardAllTabsForTest();
                window.Close();
            }
        });

        Assert.Equal(3, before);
        Assert.Equal(DragDropEffects.Copy, effect);
        Assert.Equal(5, after);
        Assert.Equal(3, afterUndo);
    }

    private static string WriteImage(string path, BitmapEncoder encoder)
    {
        var pixels = Enumerable.Repeat((byte)90, 200 * 150 * 4).ToArray();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(200, 150, 96, 96, PixelFormats.Bgr32, null, pixels, 200 * 4)));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }
}
#endif

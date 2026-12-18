using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Selection;
using PdfViewer.Core.Sessions;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Dragging tabs (phase J5, decisions 84–86): reordering, tearing off, merging, Esc, single-tab windows, a busy session,
/// functions in a torn-off window and a crowded bar, with synthetic pointer positions through the same code as
/// the mouse (<c>TabStrip.PressForTest</c> → <c>TabDragOperation</c> → <c>TabDragController</c>); mouse gestures
/// themselves cannot be scripted (manual checklist in the README).
/// </summary>
internal sealed partial class UiTest
{
    private static readonly string[] TabDragSamples = { "sample-500.pdf", "rotated.pdf", "form.pdf", "watermark.pdf" };

    private async Task TabDragScenarioAsync()
    {
        var tabs = _window.TabsManager;
        var strip = _window.TabBarForTest;
        var dir = Path.GetDirectoryName(_firstPdf!)!;
        _window.CloseSearchForTest();
        _window.DiscardAllTabsForTest();
        await _window.OpenFilesHereAsync(TabDragSamples.Select(n => Path.Combine(dir, n)).Where(File.Exists).ToList());
        await WaitIdleAsync();
        string Order() => string.Join(",", tabs.Tabs.Select(t => Path.GetFileNameWithoutExtension(t.DisplayName)));
        var b = tabs.Tabs[1];
        tabs.Activate(b);
        await RenderFrameAsync();
        var slot = strip.SlotCenterForTest(1);
        var width = strip.SlotCenterForTest(2).X - slot.X; // one slot in screen pixels
        Log(string.Create(CultureInfo.InvariantCulture, $"tabdrag: {tabs.Count} tabs {Order()}, active \"{b.DisplayName}\", slot {width:F0} px"));

        // A click (no movement beyond the drag distance) is no drag.
        var click = strip.PressForTest(b, slot);
        click.Move(new PointD(slot.X + 1, slot.Y + 1));
        click.Release();
        Log($"tabdrag click: dragging {click.IsDragging}, result {click.LastResult.Outcome}, order {Order()}");

        // Right by 0.3 slots: the tab follows, nobody moves aside yet; 0.6 slots: the right neighbor slides left.
        var drag = strip.PressForTest(b, slot);
        drag.Move(new PointD(slot.X + (0.3 * width), slot.Y));
        var small = (drag.Controller.TargetIndex, Dragged: strip.ShiftForTest(b), Neighbor: strip.ShiftForTest(tabs.Tabs[2]));
        drag.Move(new PointD(slot.X + (0.6 * width), slot.Y + (12 * DpiScale())));
        await Task.Delay(200); // the neighbor's slide (150 ms)
        await RenderFrameAsync();
        CaptureWindow("35-tabdrag-reorder");
        Log(string.Create(CultureInfo.InvariantCulture,
            $"tabdrag move: 0.3 slot -> target {small.TargetIndex + 1}, dragged shift {small.Dragged:F0} DIP, neighbor {small.Neighbor:F0}; 0.6 slot (12 DIP lower) -> target {drag.Controller.TargetIndex + 1}, " +
            $"state {drag.Controller.State}, dragged shift {strip.ShiftForTest(b):F0}, neighbor {strip.ShiftForTest(tabs.Tabs[2]):F0} DIP, tab width {strip.TabWidth:F0}"));

        // Esc: everything slides back, the order is unchanged, the rest of the gesture is ignored.
        drag.Cancel();
        drag.Move(new PointD(slot.X + (2 * width), slot.Y));
        drag.Release();
        Log($"tabdrag Esc: result {drag.LastResult.Outcome} (index {drag.LastResult.Index + 1}), order {Order()}, shifts {strip.ShiftForTest(b):F0}/{strip.ShiftForTest(tabs.Tabs[2]):F0}, active \"{tabs.ActiveTab?.DisplayName}\"");

        // Right to the last slot and release: inserted there; the active tab stays active.
        drag = strip.PressForTest(b, slot);
        drag.Move(new PointD(slot.X + (0.5 * width), slot.Y));
        drag.Move(strip.SlotCenterForTest(3));
        drag.Release();
        await Task.Delay(200);
        Log($"tabdrag right: result {drag.LastResult.Outcome} {drag.LastResult.Index + 1}, order {Order()}, active \"{tabs.ActiveTab?.DisplayName}\", shift after settle {strip.ShiftForTest(b):F0}");

        // Left, past the first slot onto the menu button (clamped at the bar's start; still inside the window, so no tear-off).
        drag = strip.PressForTest(b, strip.SlotCenterForTest(3));
        drag.Move(new PointD(strip.SlotCenterForTest(0).X - (0.7 * width), slot.Y));
        var clampedShift = strip.ShiftForTest(b);
        drag.Release();
        Log(string.Create(CultureInfo.InvariantCulture,
            $"tabdrag left beyond the bar: shift {clampedShift:F0} DIP (clamped to {-3 * strip.TabWidth:F0}), result {drag.LastResult.Outcome} {drag.LastResult.Index + 1}, order {Order()}, active \"{tabs.ActiveTab?.DisplayName}\""));

        // Released at its own place after moving: nothing changes.
        drag = strip.PressForTest(b, strip.SlotCenterForTest(0));
        drag.Move(new PointD(strip.SlotCenterForTest(0).X + (0.3 * width), slot.Y));
        drag.Release();
        Log($"tabdrag back to its place: result {drag.LastResult.Outcome}, order {Order()}");
        await WaitIdleAsync();
        await TearOffScenarioAsync();
    }

    /// <summary>
    /// J5.2: tearing a tab off into a new window (state kept, window follows the pointer), the insertion marker over the
    /// source bar, Esc, releasing elsewhere, dragging a window's only tab (the window itself moves) into another window,
    /// and a tab that may not leave while its document is being saved.
    /// </summary>
    private async Task TearOffScenarioAsync()
    {
        var tabs = _window.TabsManager;
        var strip = _window.TabBarForTest;
        string Names(MainWindow w) => string.Join(",", w.TabsManager.Tabs.Select(t => Path.GetFileNameWithoutExtension(t.DisplayName)));
        var scale = DpiScale();

        // State of the tab to tear off: a rotated page (dirty, undo), zoom, page, a search with a current hit.
        var tab = tabs.Tabs.First(t => t.DisplayName == "sample-500.pdf");
        tabs.Activate(tab);
        await WaitIdleAsync();
        var session = tab.Session!;
        session.Model.Rotate(FirstPage, 90);
        Canvas.SetZoom(1.25);
        Canvas.GoToPage(7);
        await _window.SearchForTestAsync("Testdokument");
        _window.SearchForTest.Next();
        await WaitIdleAsync();
        var before = (Zoom: Canvas.Zoom, Page: Canvas.CurrentPage, Offset: Canvas.VerticalOffset, Hits: Canvas.SearchHitCount, Hit: Canvas.CurrentSearchHit);
        var index = tabs.IndexOf(tab);
        var press = strip.SlotCenterForTest(index);

        // Pulled 20 DIP below the bar: still reordering. 60 DIP: torn off into a new window under the pointer.
        var drag = strip.PressForTest(tab, press);
        drag.Move(new PointD(press.X + 10, press.Y + (20 * scale)));
        var stillReordering = drag.Controller.State;
        var torn = new PointD(press.X + 40, press.Y + (60 * scale));
        drag.Move(torn);
        var window = drag.DraggedWindow;
        await WaitIdleOfAsync(window);
        var moved = window?.TabsManager.ActiveSession;
        Log(string.Create(CultureInfo.InvariantCulture,
            $"tear off: 20 DIP below {stillReordering}, 60 DIP below {drag.Controller.State} in {drag.TearOffMilliseconds:F0} ms, new window {window is not null}, same session {ReferenceEquals(moved, session)}, disposed {session.IsDisposed}, " +
            $"source tabs {Names(_window)} (active \"{tabs.ActiveTab?.DisplayName}\"), new window tabs {(window is null ? "-" : Names(window))}"));
        if (window is null || moved is null)
        {
            drag.Cancel();
            return;
        }

        Log(string.Create(CultureInfo.InvariantCulture,
            $"tear off state: dirty {moved.IsDirty}, undo \"{moved.Model.UndoDescription}\", zoom {window.Canvas.Zoom:P0} (was {before.Zoom:P0}), page {window.Canvas.CurrentPage + 1} (was {before.Page + 1}), offset same {Math.Abs(window.Canvas.VerticalOffset - before.Offset) < 1}, " +
            $"search open {window.SearchForTest.IsOpen} \"{window.SearchBoxTextForTest}\" (popup while dragging {window.SearchPopupVisibleForTest}) hits {window.Canvas.SearchHitCount} current {window.Canvas.CurrentSearchHit} (was {before.Hits}/{before.Hit}), " +
            $"size {window.ActualWidth:F0}x{window.ActualHeight:F0} (source {_window.ActualWidth:F0}x{_window.ActualHeight:F0})"));
        Log($"tear off under the pointer: {GrabbedPointOffset(window, torn)}");
        CaptureWindowOf(window, "36-tearoff-new-window");

        // The window follows the pointer.
        var elsewhere = new PointD(torn.X + (300 * scale), torn.Y + (150 * scale));
        drag.Move(elsewhere);
        Log($"tear off follows: {GrabbedPointOffset(window, elsewhere)}, state {drag.Controller.State}");

        // Back over the source bar between the first two tabs: insertion marker there.
        var overBar = new PointD(strip.SlotCenterForTest(0).X + (0.6 * (strip.SlotCenterForTest(1).X - strip.SlotCenterForTest(0).X)), strip.SlotCenterForTest(0).Y);
        drag.Move(overBar);
        await RenderFrameAsync();
        Log($"over the source bar: state {drag.Controller.State}, target is source {ReferenceEquals(drag.Controller.TargetWindow, _window)}, insertion {drag.Controller.TargetIndex}, marker slot {strip.InsertionMarkerSlotForTest}");
        CaptureWindow("37-tearoff-marker");

        // Esc: back to its original place in the source window, the new window closes.
        drag.Cancel();
        drag.Release();
        await RenderFrameAsync();
        await RenderFrameAsync();
        Log($"Esc while torn off: result {drag.LastResult.Outcome}, source tabs {Names(_window)}, at index {tabs.IndexOf(tabs.FindTab(session)!)} (was {index}), active \"{tabs.ActiveTab?.DisplayName}\", " +
            $"new window closed {!window.IsVisible}, marker {strip.InsertionMarkerSlotForTest}, disposed {session.IsDisposed}, dirty {session.IsDirty}, windows {WindowCount()}");

        // Torn off again and released elsewhere: the new window stays.
        drag = strip.PressForTest(tabs.FindTab(session)!, strip.SlotCenterForTest(index));
        drag.Move(torn);
        drag.Move(elsewhere);
        window = drag.DraggedWindow!;
        drag.Release();
        await WaitIdleOfAsync(window);
        Log($"released elsewhere: result {drag.LastResult.Outcome}, windows {WindowCount()}, new window tabs {Names(window)}, source tabs {Names(_window)}, {GrabbedPointOffset(window, elsewhere)}, " +
            $"second tear-off {drag.TearOffMilliseconds:F0} ms ({MainWindow.LastTearOffBreakdown}), search popup after release {window.SearchPopupVisibleForTest}");
        CaptureWindowOf(window, "38-tearoff-released");

        // Its only tab dragged: the window itself moves, then joins the source window at the marker (and closes).
        var single = window.TabBarForTest;
        var start = single.SlotCenterForTest(0);
        var placementBefore = NativeWindowsBounds(window);
        drag = single.PressForTest(window.TabsManager.Tabs[0], start);
        drag.Move(new PointD(start.X + (30 * scale), start.Y + (10 * scale)));
        var movedBy = NativeWindowsBounds(window).Left - placementBefore.Left;
        Log(string.Create(CultureInfo.InvariantCulture,
            $"single tab drag: state {drag.Controller.State}, window move {drag.Controller.IsWindowMove}, dragged is its window {ReferenceEquals(drag.DraggedWindow, window)}, window moved {movedBy / scale:F0} DIP (pointer 30)"));
        drag.Move(strip.SlotCenterForTest(tabs.Count - 1) with { X = strip.SlotCenterForTest(tabs.Count - 1).X + (strip.TabWidth * scale) });
        Log($"single tab over the source bar: state {drag.Controller.State}, insertion {drag.Controller.TargetIndex}, marker {strip.InsertionMarkerSlotForTest}");
        drag.Release();
        await RenderFrameAsync();
        await RenderFrameAsync();
        Log($"single tab merged: result {drag.LastResult.Outcome} at {drag.LastResult.Index}, source tabs {Names(_window)}, active \"{tabs.ActiveTab?.DisplayName}\", moved window closed {!window.IsVisible}, windows {WindowCount()}, " +
            $"same session {ReferenceEquals(tabs.ActiveSession, session)}, disposed {session.IsDisposed}, dirty {session.IsDirty}, undo \"{session.Model.UndoDescription}\"");

        // Esc while moving a window's only tab: the window goes back where it was.
        drag = strip.PressForTest(tabs.FindTab(session)!, strip.SlotCenterForTest(tabs.IndexOf(tabs.FindTab(session)!)));
        drag.Move(torn);
        drag.Move(elsewhere);
        window = drag.DraggedWindow!;
        drag.Release();
        await WaitIdleOfAsync(window);
        single = window.TabBarForTest;
        var home = NativeWindowsBounds(window);
        drag = single.PressForTest(window.TabsManager.Tabs[0], single.SlotCenterForTest(0));
        drag.Move(new PointD(single.SlotCenterForTest(0).X + (200 * scale), single.SlotCenterForTest(0).Y + (120 * scale)));
        var away = NativeWindowsBounds(window);
        drag.Cancel();
        drag.Release();
        var back = NativeWindowsBounds(window);
        Log(string.Create(CultureInfo.InvariantCulture,
            $"Esc while moving the only tab: moved by {(away.Left - home.Left) / scale:F0}/{(away.Top - home.Top) / scale:F0} DIP, back at its place {Math.Abs(back.Left - home.Left) < 1 && Math.Abs(back.Top - home.Top) < 1}, tabs {Names(window)}"));

        // A document being saved may not leave its window: only reordering, one hint.
        var other = tabs.Tabs[0];
        other.Session!.IsSaving = true;
        var status = _window.StatusForTest;
        drag = strip.PressForTest(other, strip.SlotCenterForTest(0));
        drag.Move(new PointD(strip.SlotCenterForTest(0).X + 10, strip.SlotCenterForTest(0).Y + (80 * scale)));
        drag.Move(new PointD(strip.SlotCenterForTest(0).X + 20, strip.SlotCenterForTest(0).Y + (90 * scale)));
        Log($"busy tab pulled out: state {drag.Controller.State}, blocked {drag.Controller.DetachBlocked}, new window {drag.DraggedWindow is not null}, hint \"{(_window.StatusForTest == status ? string.Empty : _window.StatusForTest)}\"");
        drag.Release();
        other.Session.IsSaving = false;

        // Back into the source window, then clean up.
        drag = single.PressForTest(window.TabsManager.Tabs[0], single.SlotCenterForTest(0));
        drag.Move(new PointD(single.SlotCenterForTest(0).X + 20, single.SlotCenterForTest(0).Y));
        drag.Move(strip.SlotCenterForTest(0));
        drag.Release();
        await RenderFrameAsync();
        session.Model.MarkSaved();
        _window.CloseSearchForTest();
        Log($"tab drag done: windows {WindowCount()}, source tabs {Names(_window)}, session disposed {session.IsDisposed}");
        await FunctionsAfterTearOffAsync(session);
        await OverflowTabDragAsync();
    }

    /// <summary>J5.4: in the window a tab was torn off into, search, selection, highlights, undo and saving work.</summary>
    private async Task FunctionsAfterTearOffAsync(DocumentSession session)
    {
        var strip = _window.TabBarForTest;
        var tab = _window.TabsManager.FindTab(session)!;
        var press = strip.SlotCenterForTest(_window.TabsManager.IndexOf(tab));
        var drag = strip.PressForTest(tab, press);
        drag.Move(new PointD(press.X, press.Y + (80 * DpiScale())));
        drag.Move(new PointD(press.X + 200, press.Y + (200 * DpiScale())));
        var window = drag.DraggedWindow!;
        drag.Release();
        await WaitIdleOfAsync(window);

        await window.SearchForTestAsync("Seite 3 - Testdokument");
        var hits = window.Canvas.SearchHitCount;
        window.CloseSearchForTest();
        window.Canvas.GoToPage(2);
        await WaitIdleOfAsync(window);
        var text = await session.Text.GetAsync(2);
        window.Canvas.Selection.SelectLine(2, text, 0);
        var selected = await SelectionText.BuildAsync(window.Canvas.Selection, session.Text.GetAsync);
        var line = text.Lines[3].Bounds;
        var highlight = new HighlightAnnotation(AnnotationIds.Next(), AnnotationPalette.DefaultHighlight, new[] { Quad.FromRect(new RectD(line.Left, line.Top, line.Width, line.Height)) });
        var added = session.Model.AddAnnotations(new[] { (session.PageAt(2), (Annotation)highlight) });
        var status = window.StatusForTest;
        var undone = session.Model.Undo() && session.Model.GetAnnotations(session.PageAt(2)).Count == 0;
        session.Model.Redo();
        await WaitIdleOfAsync(window);
        CaptureWindowOf(window, "39-tearoff-functions");
        var copy = Path.Combine(_outDir, "tabdrag-saved.pdf");
        var saved = await window.SaveSessionAsync(session, saveAs: false, targetOverride: copy);
        Log($"functions in the torn-off window: search hits {hits}, selection \"{Shorten(selected)}\", highlight added {added} (status \"{status}\"), undo {undone}, " +
            $"saved {saved} ({new FileInfo(copy).Length / 1024} KB), dirty {session.IsDirty}, title \"{window.Title}\"");
        window.DiscardAllTabsForTest();
        window.Close();
        await RenderFrameAsync();
    }

    /// <summary>J5.4: 24 tabs (the bar scrolls): reordering scrolls along at the bar's end; tearing off and merging work at the edges.</summary>
    private async Task OverflowTabDragAsync()
    {
        var dir = Path.GetDirectoryName(_firstPdf!)!;
        var copies = Path.Combine(_outDir, "tabdrag");
        Directory.CreateDirectory(copies);
        var files = Enumerable.Range(1, 24).Select(i =>
        {
            var copy = Path.Combine(copies, $"{i:00}-rotated.pdf");
            File.Copy(Path.Combine(dir, "rotated.pdf"), copy, overwrite: true);
            return copy;
        }).ToList();
        _window.DiscardAllTabsForTest();
        await _window.OpenFilesHereAsync(files);
        await WaitIdleAsync();
        var tabs = _window.TabsManager;
        var strip = _window.TabBarForTest;
        tabs.ActivateAt(0);
        await RenderFrameAsync();
        await Task.Delay(100); // the first tab is scrolled into view
        var first = tabs.Tabs[0];
        var end = strip.ScrollEndForTest; // inside the scrolling part, at its right end

        var drag = strip.PressForTest(first, strip.SlotCenterForTest(0));
        drag.Move(new PointD(strip.SlotCenterForTest(0).X + 20, end.Y));
        var before = strip.ScrollStateForTest;
        for (var i = 0; i < 60; i++)
        {
            drag.Move(end); // resting at the end: every step scrolls on (the real gesture: a timer every 40 ms)
        }

        var target = drag.Controller.TargetIndex;
        drag.Release();
        Log($"overflow reorder: {tabs.Count} tabs, overflow {strip.IsOverflowing}, scroll before {before}, after {strip.ScrollStateForTest}, target {target + 1}, " +
            $"first tab now at {tabs.IndexOf(first) + 1}, active still \"{tabs.ActiveTab?.DisplayName}\"");

        // Torn off from the crowded bar, then back over its left end: the bar scrolls along under the marker to the start.
        await Task.Delay(100); // the active tab is scrolled into view
        var session = first.Session!;
        var press = strip.SlotCenterForTest(tabs.IndexOf(first));
        drag = strip.PressForTest(first, press);
        drag.Move(new PointD(press.X, press.Y + (80 * DpiScale())));
        var window = drag.DraggedWindow;
        var start = strip.ScrollStartForTest;
        var insertions = new List<int>();
        for (var i = 0; i < 120 && drag.Controller.TargetIndex != 0; i++)
        {
            drag.Move(start);
            insertions.Add(drag.Controller.TargetIndex);
        }

        Log($"overflow tear-off: new window {window is not null} (tab width there {window?.TabBarForTest.TabWidth:F0}), at the bar's left end {drag.Controller.State}, " +
            $"insertion {insertions.FirstOrDefault()} -> {drag.Controller.TargetIndex} after {insertions.Count} steps, marker {strip.InsertionMarkerSlotForTest}, {strip.ScrollStateForTest}");
        drag.Release();
        await RenderFrameAsync();
        Log($"overflow merge: result {drag.LastResult.Outcome} at {drag.LastResult.Index}, the tab at {tabs.IndexOf(tabs.FindTab(session)!) + 1}, tabs {tabs.Count}, windows {WindowCount()}");
        foreach (var extra in Application.Current.Windows.OfType<MainWindow>().Where(w => w != _window).ToList())
        {
            extra.DiscardAllTabsForTest();
            extra.Close();
        }

        _window.DiscardAllTabsForTest();
        await RenderFrameAsync();
        Directory.Delete(copies, recursive: true);
    }

    /// <summary>How far the grabbed point of the dragged tab lies from the pointer (screen pixels; 0/0 = exactly under it).</summary>
    private static string GrabbedPointOffset(MainWindow window, PointD pointer)
    {
        var center = window.TabBarForTest.SlotCenterForTest(0);
        return string.Create(CultureInfo.InvariantCulture, $"tab center {center.X - pointer.X:F0}/{center.Y - pointer.Y:F0} px from the pointer");
    }

    private static Core.RectD NativeWindowsBounds(Window window) => Tabs.NativeWindows.FrameBounds(window) ?? Core.RectD.Empty;

    private static async Task WaitIdleOfAsync(MainWindow? window)
    {
        for (var i = 0; i < 100 && window?.Canvas.Session is { } s && (s.Scheduler.PendingCount > 0 || s.Scheduler.RunningCount > 0); i++)
        {
            await Task.Delay(30);
        }

        await RenderFrameAsync();
    }

    private double DpiScale() => VisualTreeHelper.GetDpi(_window).DpiScaleX;

    /// <summary>Screenshot of another window's content (torn-off tabs).</summary>
    private void CaptureWindowOf(Window window, string name)
    {
        if (window.Content is not FrameworkElement root || root.ActualWidth <= 0)
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(root);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY), 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(_outDir, name + ".png"));
        encoder.Save(stream);
        Log($"captured {name} (window)");
    }
}

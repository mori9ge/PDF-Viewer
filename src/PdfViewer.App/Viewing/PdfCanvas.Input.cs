using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PdfViewer.Core.Scrolling;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Viewing;

/// <summary>Zoom gestures, keyboard navigation and DPI handling.</summary>
public sealed partial class PdfCanvas
{
    private const double WheelZoomStep = 1.1;

    /// <summary>Ctrl+wheel zooms around the pointer. Precision touchpads send pinch as Ctrl+wheel, too.</summary>
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
#if PDFVIEWER_DIAGNOSTICS
        Diagnostics.InputDiagnostics.OnEvent("PreviewMouseWheel", FormattableString.Invariant($"delta {e.Delta} modifiers {Keyboard.Modifiers}"), e.Handled);
#endif
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || _session is null)
        {
            return;
        }

        ZoomAt(Math.Pow(WheelZoomStep, e.Delta / 120.0), e.GetPosition(this));
        e.Handled = true;
    }

    /// <summary>
    /// Wheel scrolling (bubbling event, so Ctrl+wheel zoom in the preview handler has already marked it handled).
    /// The canvas handles it itself instead of leaving it to the ScrollViewer: the ScrollViewer calls
    /// <see cref="MouseWheelDown"/> once per event regardless of the delta, which made precision touchpads (many small
    /// deltas) scroll a full notch per event. Shift+wheel scrolls horizontally; the horizontal wheel (WM_MOUSEHWHEEL) has
    /// no WPF event and comes through the window hook (PdfCanvas.HorizontalScroll).
    /// </summary>
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
#if PDFVIEWER_DIAGNOSTICS
        Diagnostics.InputDiagnostics.OnEvent("MouseWheel", FormattableString.Invariant($"delta {e.Delta} modifiers {Keyboard.Modifiers}"), e.Handled);
#endif
        if (e.Handled || _session is null)
        {
            return;
        }

        HandleWheel(e.Delta, Keyboard.Modifiers);
        e.Handled = true;
    }

    /// <summary>
    /// A vertical wheel event (delta, modifier keys) as OnMouseWheel processes it (also the UI test). Shift+wheel scrolls
    /// horizontally (phase J1; before, it scrolled three times as far vertically).
    /// </summary>
    internal void HandleWheel(int delta, ModifierKeys modifiers)
    {
        if ((modifiers & ModifierKeys.Shift) != 0)
        {
            WheelScrollSteps++;
            ScrollHorizontally(HorizontalScroll.ForShiftWheel(delta, WheelSpeedPercent, SystemParameters.WheelScrollLines, _viewport.Width), ScrollSpeedCalculator.IsNotch(delta));
            return;
        }

        ScrollByWheel(delta, fast: false);
    }

    /// <summary>A horizontal wheel delta (WM_MOUSEHWHEEL, IScrollInfo.MouseWheelLeft/Right): positive scrolls to the right.</summary>
    private void ScrollHorizontallyByWheel(double delta)
    {
        WheelScrollSteps++;
        ScrollHorizontally(HorizontalScroll.ForHorizontalWheel(delta, WheelSpeedPercent, SystemParameters.WheelScrollLines, _viewport.Width), ScrollSpeedCalculator.IsNotch(delta));
    }

    /// <summary>
    /// Horizontal wheel scrolling: whole notches eased like vertically, touchpad deltas applied at once. Content that
    /// fits the viewport stays centered and does not scroll.
    /// </summary>
    private void ScrollHorizontally(double dips, bool ease)
    {
        if (HorizontalScroll.CanScroll(_layout.TotalWidth, _viewport.Width))
        {
            _wheelX.ScrollBy(dips, ease);
        }
    }

    /// <summary>Stops both wheel animations (any other offset change).</summary>
    private void StopWheel()
    {
        _wheel.Stop();
        _wheelX.Stop();
    }

    /// <summary>Main view wheel speed in percent (25..300, settings dialog).</summary>
    public double WheelSpeedPercent { get; set; } = ScrollSpeedCalculator.DefaultPercent;

    /// <summary>Eases whole wheel notches (settings dialog).</summary>
    public bool SmoothScrolling
    {
        get => _wheel.SmoothScrolling;
        set => _wheel.SmoothScrolling = _wheelX.SmoothScrolling = value;
    }

    /// <summary>Number of wheel events applied (diagnostics: detects double processing of one event).</summary>
    internal int WheelScrollSteps { get; private set; }

    /// <summary>Target offset of a running wheel animation, otherwise the current offset (UI test).</summary>
    internal double WheelTargetOffset => _wheel.IsAnimating ? _wheel.Target : _offset.Y;

    /// <summary>A wheel animation is running (UI test).</summary>
    internal bool IsWheelAnimating => _wheel.IsAnimating || _wheelX.IsAnimating;

    private double _loggedWheelNotch = double.NaN;

    private void ScrollByWheel(double delta, bool fast)
    {
        WheelScrollSteps++;
        var lines = SystemParameters.WheelScrollLines;
        var offset = ScrollSpeedCalculator.ForMainView(delta, WheelSpeedPercent, lines, _viewport.Height, fast: fast);
        var notch = ScrollSpeedCalculator.MainViewNotch(lines, _viewport.Height) * ScrollSpeedCalculator.Factor(WheelSpeedPercent, fast);
        if (Math.Abs(notch - _loggedWheelNotch) > 0.01)
        {
            _loggedWheelNotch = notch;
            AppLog.Info(LogCategory.General, string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"wheel: main view {notch:F1} DIP per notch (WheelScrollLines {lines}, speed {WheelSpeedPercent:F0} %, fast {fast})"));
        }

        _wheel.ScrollBy(offset, ScrollSpeedCalculator.IsNotch(delta));
    }

    /// <summary>
    /// Zooms by a factor keeping the document point under <paramref name="anchor"/> fixed. The next frame
    /// already shows the new zoom: existing tiles are drawn scaled (fallback), sharp tiles follow.
    /// </summary>
    internal void ZoomAt(double factor, Point anchor) => SetZoom(_zoom * factor, anchor);

    // ---------------------------------------------------------------- touch pinch / pan

    protected override void OnManipulationStarting(ManipulationStartingEventArgs e)
    {
        base.OnManipulationStarting(e);
        e.ManipulationContainer = this;
        e.Mode = ManipulationModes.Scale | ManipulationModes.Translate;
        e.Handled = true;
    }

    protected override void OnManipulationDelta(ManipulationDeltaEventArgs e)
    {
        base.OnManipulationDelta(e);
#if PDFVIEWER_DIAGNOSTICS
        Diagnostics.InputDiagnostics.OnEvent("ManipulationDelta", FormattableString.Invariant($"translation {e.DeltaManipulation.Translation} scale {e.DeltaManipulation.Scale}"), e.Handled);
#endif
        var scale = e.DeltaManipulation.Scale;
        var factor = (scale.X + scale.Y) / 2;
        if (Math.Abs(factor - 1) > 0.001)
        {
            ZoomAt(factor, e.ManipulationOrigin);
        }

        var pan = e.DeltaManipulation.Translation;
        if (pan.X != 0 || pan.Y != 0)
        {
            SetOffset(new Vector(_offset.X - pan.X, _offset.Y - pan.Y));
        }

        e.Handled = true;
    }

    // ---------------------------------------------------------------- keyboard

    /// <summary>
    /// Up/Down and PgUp/PgDn are handled by the hosting ScrollViewer through IScrollInfo; Left/Right and Home/End by
    /// <see cref="HandleScrollKey"/> (phase J1). Additional shortcuts live here.
    /// </summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (_session is null || IsFromEditor(e.OriginalSource))
        {
            return; // keys typed into a form field or text box editor are no shortcuts of the view
        }

        if (HandleFormKey(e.Key) || HandleAnnotationKey(e.Key))
        {
            e.Handled = true;
            return;
        }

        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        switch (e.Key)
        {
            case Key.F12:
                // F3 is reserved for search (next hit), so the debug overlay uses F12.
                ShowDebugOverlay = !ShowDebugOverlay;
                e.Handled = true;
                break;
            case Key.F4 when Keyboard.Modifiers == ModifierKeys.None:
                // Text diagnosis; Shift+F4 (window command) exports the character table.
                ShowTextDebug = !ShowTextDebug;
                e.Handled = true;
                break;
            case Key.D0 or Key.NumPad0 when ctrl:
                SetZoom(1.0);
                e.Handled = true;
                break;
            case Key.Space:
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                {
                    PageUp();
                }
                else
                {
                    PageDown();
                }

                e.Handled = true;
                break;
        }
    }

    // ---------------------------------------------------------------- DPI

    /// <summary>
    /// Window moved to a monitor with a different DPI (PerMonitorV2). Tile grids and render resolution
    /// depend on DPI, so cached tiles are dropped and re-rendered sharp for the new monitor. Layout and
    /// selection are in DIPs / page points and therefore stay exactly where they are.
    /// </summary>
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ApplyDpi(newDpi.DpiScaleX);
    }

    internal void ApplyDpi(double dpiScale)
    {
        if (Math.Abs(dpiScale - _dpiScale) < 1e-6)
        {
            return;
        }

        _dpiScale = dpiScale;
        _grids.Clear();
        if (_session is { } session)
        {
            session.Scheduler.CancelAll();
            session.Tiles.Clear();
        }

        InvalidateVisual();
        ScheduleUpdate();
    }

    internal double DpiScale => _dpiScale;
}

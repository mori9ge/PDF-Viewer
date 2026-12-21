using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PdfViewer.App.Settings;
using PdfViewer.App.Theme;
using PdfViewer.Core.Theming;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// The theme switch at runtime (decision 161) with real windows: resources, code-drawn controls and title bars follow, the
/// message Windows sends for a new app mode arrives, and windows are not kept alive by it.
/// </summary>
public sealed partial class ThemeSwitchTests
{
    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void Windows_controls_and_title_bars_follow_the_theme()
    {
        var results = Run(async () =>
        {
            var drawn = new DrawnControl();
            var text = new TextBlock { Text = "Text" };
            text.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.TextPrimary);
            var window = Show(new StackPanel { Children = { drawn, text } });
            var seen = new List<(Color Background, Color Text, bool? DarkTitleBar, int Redraws)>();
            foreach (var theme in new[] { EffectiveTheme.Light, EffectiveTheme.Dark, EffectiveTheme.Light })
            {
                ThemeResources.Apply(ThemePalette.Of(theme));
                await WpfHost.RenderAsync();
                seen.Add((((SolidColorBrush)window.Background).Color, ((SolidColorBrush)text.Foreground).Color, TitleBar.IsDark(window), drawn.ThemeChanges));
            }

            // Created after the switch: the theme of the moment.
            ThemeResources.Apply(ThemePalette.Dark);
            var late = Show(new Grid());
            await WpfHost.RenderAsync();
            seen.Add((((SolidColorBrush)late.Background).Color, default, TitleBar.IsDark(late), 0));
            window.Close();
            late.Close();
            return seen;
        });

        Assert.Equal(new[] { ThemePalette.Light.SurfaceBackground, ThemePalette.Dark.SurfaceBackground, ThemePalette.Light.SurfaceBackground, ThemePalette.Dark.SurfaceBackground }, results.Select(r => r.Background));
        Assert.Equal(ThemePalette.Dark.TextPrimary, results[1].Text);
        Assert.True(results[1].Redraws > results[0].Redraws && results[2].Redraws > results[1].Redraws, "the drawn control was not told");

        // Windows versions without a dark title bar answer null; all others follow.
        Assert.All(results.Zip(new[] { false, true, false, true }), r => Assert.True(r.First.DarkTitleBar is null || r.First.DarkTitleBar == r.Second, "wrong title bar"));
    }

    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void A_new_app_mode_of_windows_is_noticed_while_the_app_runs()
    {
        var (before, after, afterStop) = Run(async () =>
        {
            var appearance = SettingsService.Current.Appearance;
            var read = ThemeService.ReadSystem;
            var dark = false;
            try
            {
                SettingsService.Current.Appearance = AppearanceMode.System; // in memory only
                ThemeService.ReadSystem = () => (dark, false);
                ThemeService.Start(Dispatcher.CurrentDispatcher);
                var first = ThemeService.Current;
                dark = true;
                Assert.True(SendModeChange() > 0, "the window that receives the messages of Windows was not found");
                await WaitAsync(() => ThemeService.Current == EffectiveTheme.Dark);
                var second = ThemeService.Current;

                ThemeService.Stop();
                dark = false;
                SendModeChange();
                await Task.Delay(300);
                return (first, second, ThemeService.Current);
            }
            finally
            {
                ThemeService.Stop();
                ThemeService.ReadSystem = read;
                SettingsService.Current.Appearance = appearance;
            }
        });

        Assert.Equal(EffectiveTheme.Light, before);
        Assert.Equal(EffectiveTheme.Dark, after);
        Assert.Equal(EffectiveTheme.Dark, afterStop); // nobody listens any more
    }

    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void Closed_windows_are_released()
    {
        var alive = Run(async () =>
        {
            var references = new List<WeakReference>();
            for (var i = 0; i < 3; i++)
            {
                references.Add(ShowAndClose());
                ThemeResources.Apply(i % 2 == 0 ? ThemePalette.Dark : ThemePalette.Light);
                await WpfHost.RenderAsync();
            }

            var last = Show(new Grid()); // WPF itself remembers the last window for a while
            for (var i = 0; i < 20 && references.Exists(r => r.IsAlive); i++)
            {
                await Task.Delay(50);
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            var count = references.Count(r => r.IsAlive);
            last.Close();
            return count;
        });

        Assert.Equal(0, alive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ShowAndClose()
    {
        var window = Show(new DrawnControl());
        window.Close();
        return new WeakReference(window);
    }

    private static Window Show(UIElement content)
    {
        var window = new Window { Content = content, Width = 200, Height = 120, Left = -20000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        ThemeResources.ApplyWindow(window);
        window.Show();
        return window;
    }

    /// <summary>Every test leaves the light theme behind, which the other window tests expect.</summary>
    private static T Run<T>(Func<Task<T>> body) => WpfHost.Run(async () =>
    {
        try
        {
            return await body();
        }
        finally
        {
            ThemeResources.Apply(ThemePalette.Light);
        }
    });

    private static async Task WaitAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }
    }

    /// <summary>
    /// Sends the message of a changed app mode (WM_SETTINGCHANGE, "ImmersiveColorSet") to the hidden windows of this process
    /// only, where .NET receives broadcasts; the setting of the user is not touched. Returns the number of windows.
    /// </summary>
    private static int SendModeChange()
    {
        const int WmSettingChange = 0x001A;
        var count = 0;
        var name = new char[256];
        EnumWindows(
            (hwnd, parameter) =>
            {
                _ = GetWindowThreadProcessId(hwnd, out var process);
                if (process == Environment.ProcessId && new string(name, 0, GetClassName(hwnd, name, name.Length)).StartsWith(".NET-BroadcastEventWindow", StringComparison.Ordinal))
                {
                    _ = SendMessageTimeout(hwnd, WmSettingChange, IntPtr.Zero, "ImmersiveColorSet", 0, 5000, out _);
                    count++;
                }

                return true;
            },
            IntPtr.Zero);
        return count;
    }

    private delegate bool EnumWindowsCallback(IntPtr hwnd, IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, [Out] char[] name, int length);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, int message, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);

    private sealed class DrawnControl : FrameworkElement, IThemedDrawing
    {
        public DrawnControl() => ThemeResources.Follow(this);

        public int ThemeChanges { get; private set; }

        public void OnThemeChanged() => ThemeChanges++;
    }
}

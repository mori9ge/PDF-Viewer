using PdfViewer.App.Setup;
using Velopack;

namespace PdfViewer.App;

/// <summary>
/// Entry point of the process (decision 144). WPF would generate <c>Main</c> from <c>App.xaml</c>; the project builds
/// <c>App.xaml</c> as a page instead, so this is the only <c>Main</c> and the order of the start is visible here. Besides
/// <c>Setup\</c>, only this method calls Velopack: <c>vpk pack</c> checks that <c>VelopackApp.Run()</c> is called from the
/// entry point itself.
/// </summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // First of all (decisions 143, 144): Velopack, before the log, the single-instance pipe, the settings, the theme and
        // any window. Only for an installed program or a hook (InstallLayout); a hook process (install, update,
        // uninstall) ends inside Run(). A start without installation does not touch Velopack.
        if (AppInstallation.ShouldStartVelopack(args))
        {
            try
            {
                VelopackApp.Build()
                    .SetArgs(args)
                    // Never apply a downloaded update at the start (decision 143): a second start (double click on a PDF
                    // that only hands its file to the running window) would make Update.exe end the first instance with
                    // unsaved tabs. Updates are applied on purpose only (part 3).
                    .SetAutoApplyOnStartup(false)
                    .OnAfterInstallFastCallback(_ => InstallHooks.AfterInstall())
                    .OnAfterUpdateFastCallback(_ => InstallHooks.AfterUpdate())
                    .OnBeforeUninstallFastCallback(_ => InstallHooks.BeforeUninstall())
                    .Run();
                AppInstallation.ReadFromVelopack();
            }
#pragma warning disable CA1031 // the update machinery must never keep the viewer from starting
            catch (Exception ex)
#pragma warning restore CA1031
            {
                AppInstallation.StartFailed(ex);
            }
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}

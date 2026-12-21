using Microsoft.Win32;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Setup;

namespace PdfViewer.App.Setup;

/// <summary>
/// Velopack's install hooks (decisions 144, 149): register PDF-Viewer for .pdf after the installation and again after every
/// update, remove the entries before the uninstallation. Each hook runs in its own short process that Velopack starts with a
/// hook switch and kills after 30 s (install), 15 s (update) or 60 s (uninstall): no window, no pipe, no settings. No hook
/// ever throws; Velopack would end the process with an error code and the setup would show a warning. What is entered
/// stands in <see cref="FileAssociationPlan"/>; without an installation (a hook switch typed by hand, tests) nothing happens.
/// </summary>
internal static class InstallHooks
{
    private static bool _startedLog;

    /// <summary>After the setup installed the program, before its first start.</summary>
    public static void AfterInstall() => RunInstalled(Register);

    /// <summary>After an update, run by the new version: the same entries again, which repairs path and icon.</summary>
    public static void AfterUpdate() => RunInstalled(Register);

    /// <summary>Before the program is removed.</summary>
    public static void BeforeUninstall() => RunInstalled(Unregister);

    private static void Register()
    {
        var exe = Environment.ProcessPath;
        if (!InstallLayout.IsStableProgramPath(exe))
        {
            Report("setup: file association not registered: the program is not in the folder that stays the same over updates");
            return;
        }

        Apply(FileAssociationPlan.Register(FileAssociation.ForPdf(exe!)), Registry.CurrentUser, ShellAssociations.NotifyChanged);
    }

    private static void Unregister()
    {
        Apply(FileAssociationPlan.Unregister(FileAssociation.ForPdf(Environment.ProcessPath ?? string.Empty)), Registry.CurrentUser, ShellAssociations.NotifyChanged);
        PdfViewer.Pdfium.Sandbox.SandboxSetup.Remove(); // what the PDF worker left outside the program folder (decision 166)
    }

    /// <summary>
    /// Carries a plan out and tells the shell, also when no entry changed: after an update the same path can have a new icon.
    /// Failed steps are logged with number, kind and exception type only.
    /// </summary>
    internal static void Apply(FileAssociationPlan plan, RegistryKey root, Action notifyShell)
    {
        if (plan.Problem != FileAssociationProblem.None)
        {
            Report($"setup: file association refused: {plan.Problem}");
            return;
        }

        var result = RegistryPlanRunner.Run(root, plan.Operations);
        notifyShell();
        foreach (var failure in result.Failures)
        {
            Report($"setup: file association, step {failure.Step} of {result.Steps} ({failure.Operation}) failed: {failure.ExceptionType}");
        }
    }

    /// <summary>Runs a hook only for a real installation and swallows every error.</summary>
    internal static void RunInstalled(Action hook)
    {
        try
        {
            AppInstallation.ReadFromVelopack();
            if (AppInstallation.Current.IsInstalled)
            {
                hook();
            }
        }
#pragma warning disable CA1031 // a hook must never disturb installation, update or uninstallation
        catch (Exception ex)
        {
            try
            {
                Report($"setup: install hook failed: {ex.GetType().Name}");
            }
            catch (Exception)
            {
                // not even the log works; the installation goes on
            }
        }
#pragma warning restore CA1031
        finally
        {
            if (_startedLog)
            {
                _startedLog = false;
                AppLog.Stop(TimeSpan.FromSeconds(1)); // the process ends right after the hook
            }
        }
    }

    /// <summary>
    /// Writes a warning. A hook process has no log (it ends before the app starts one), so only an error starts it.
    /// </summary>
    private static void Report(string message)
    {
        if (AppLog.File is null)
        {
            AppLog.Start(ProcessLog.Create());
            _startedLog = true;
        }

        AppLog.Warning(LogCategory.General, message);
    }
}

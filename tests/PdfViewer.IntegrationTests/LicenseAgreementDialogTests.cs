using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using PdfViewer.App;
using PdfViewer.Core.About;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decision 156: the consent at the first start. "Zustimmen und starten" works only after the tick, the terms are shown in
/// full, the link shows the Microsoft terms, and closing without the tick is no consent.
/// </summary>
public sealed class LicenseAgreementDialogTests
{
    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void Accept_needs_the_tick()
    {
        var opened = new List<(string Folder, string Path)>();
        var result = WpfHost.Run(() =>
        {
            var before = LicenseAgreementDialog.TermsOpener;
            LicenseAgreementDialog.TermsOpener = (_, folder, path) => opened.Add((folder, path));
            var dialog = LicenseAgreementDialog.CreateForTest();
            try
            {
                PlaceOffScreen(dialog);
                dialog.Show();
                dialog.UpdateLayout();
                var enabledBefore = dialog.AcceptButton.IsEnabled;

                // A click on the disabled button (e.g. by automation) is no consent either.
                dialog.AcceptButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                var acceptedWithoutTick = dialog.Accepted;

                dialog.MicrosoftTermsLink.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent));
                dialog.ConsentBox.IsChecked = true;
                var enabledAfter = dialog.AcceptButton.IsEnabled;
                dialog.ConsentBox.IsChecked = false;
                var enabledUnticked = dialog.AcceptButton.IsEnabled;
                dialog.ConsentBox.IsChecked = true;
                dialog.AcceptButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                return Task.FromResult((
                    EnabledBefore: enabledBefore,
                    AcceptedWithoutTick: acceptedWithoutTick,
                    EnabledAfter: enabledAfter,
                    EnabledUnticked: enabledUnticked,
                    Accepted: dialog.Accepted,
                    Closed: !dialog.IsVisible,
                    Terms: dialog.TermsView.Text,
                    Taskbar: dialog.ShowInTaskbar));
            }
            finally
            {
                dialog.Close();
                LicenseAgreementDialog.TermsOpener = before;
            }
        });

        Assert.False(result.EnabledBefore, "accept enabled without the tick");
        Assert.False(result.AcceptedWithoutTick);
        Assert.True(result.EnabledAfter, "accept disabled after the tick");
        Assert.False(result.EnabledUnticked, "accept enabled after the tick was removed");
        Assert.True(result.Accepted);
        Assert.True(result.Closed);
        Assert.Equal(LicenseAgreement.Text, result.Terms);
        Assert.True(result.Taskbar, "a dialog without owner must be in the taskbar");
        Assert.Equal(new[] { (AppInfo.LicensesFolder, LicenseAgreement.MicrosoftTermsPath) }, opened);
    }

    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void Closing_is_no_consent()
    {
        var accepted = WpfHost.Run(() =>
        {
            var dialog = LicenseAgreementDialog.CreateForTest();
            PlaceOffScreen(dialog);
            dialog.Show();
            dialog.ConsentBox.IsChecked = true; // ticked, but closed instead of "Zustimmen und starten"
            dialog.Close();
            return Task.FromResult(dialog.Accepted);
        });

        Assert.False(accepted);
    }

    private static void PlaceOffScreen(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.ShowActivated = false;
    }
}

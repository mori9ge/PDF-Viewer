using System.Windows;
using PdfViewer.App;

namespace PdfViewer.IntegrationTests;

/// <summary>"Passwort anzeigen" in the dialog "Mit Passwort schützen" (decision 135), in a real window off the screen.</summary>
public class NewPasswordDialogTests
{
    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void Showing_and_hiding_keeps_both_rows_and_their_input()
    {
        var (shown, hidden) = InDialog(dialog =>
        {
            dialog.TypeForTest("geheim-1", "geheim-1");
            dialog.ShowPasswordForTest(true);
            var first = dialog.StateForTest("geheim-1", "geheim-1");
            dialog.ShowPasswordForTest(false);
            return (first, dialog.StateForTest("geheim-1", "geheim-1"));
        });

        Assert.Equal((false, true, true, true), shown);
        Assert.Equal((true, false, true, true), hidden);
    }

    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void Input_typed_while_shown_counts_after_hiding()
    {
        var hidden = InDialog(dialog =>
        {
            dialog.TypeForTest("alt", "alt");
            dialog.ShowPasswordForTest(true);
            dialog.TypeForTest("neu-2", "neu-2");
            dialog.ShowPasswordForTest(false);
            return dialog.StateForTest("neu-2", "neu-2");
        });

        Assert.Equal((true, false, true, true), hidden);
    }

    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void The_confirmation_is_needed_also_while_shown()
    {
        var (different, equal) = InDialog(dialog =>
        {
            dialog.ShowPasswordForTest(true);
            return (dialog.TypeForTest("abc", "abd"), dialog.TypeForTest("abc", "abc"));
        });

        Assert.False(different.OkEnabled);
        Assert.Equal("Die beiden Passwörter stimmen nicht überein.", different.Message);
        Assert.Equal((true, string.Empty), equal);
    }

    private static T InDialog<T>(Func<NewPasswordDialog, T> body) => WpfHost.Run(async () =>
    {
        var dialog = new NewPasswordDialog("test.pdf")
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = 0,
            ShowActivated = false,
        };
        dialog.Show();
        try
        {
            await WpfHost.RenderAsync();
            return body(dialog);
        }
        finally
        {
            dialog.Close();
        }
    });
}

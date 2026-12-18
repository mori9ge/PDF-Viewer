using PdfViewer.Core.Documents;
using PdfViewer.Core.Settings;
using Xunit;

namespace PdfViewer.Tests;

public class DropRouterTests
{
    private static readonly DropContext Open = new(HasDocument: true);

    [Theory]
    [InlineData("a.png")]
    [InlineData("a.PNG")]
    [InlineData("a.jpg")]
    [InlineData("a.JPG")]
    [InlineData("a.jpeg")]
    [InlineData("a.JpEg")]
    [InlineData("a.bmp")]
    [InlineData("a.tif")]
    [InlineData("a.TIFF")]
    [InlineData("a.gif")]
    [InlineData("a.pdf")]
    [InlineData("a.PDF")]
    public void Sidebar_InsertsImagesAndPdfs_RegardlessOfCase(string file)
    {
        var d = DropRouter.Route(DropArea.Sidebar, new[] { @"C:\x\" + file }, Open);

        Assert.Equal(DropAction.InsertPages, d.Action);
        Assert.True(d.IsAllowed);
        Assert.Single(d.Accepted);
        Assert.Empty(d.Rejected);
        Assert.False(d.SwitchToThumbnails);
    }

    [Fact]
    public void Sidebar_MixedList_InsertsSupportedInNaturalOrder_AndReportsTheRest()
    {
        var d = DropRouter.Route(DropArea.Sidebar, new[] { "Scan 10.jpg", "notiz.txt", "Scan 2.PNG", "anhang.pdf", "x.docx" }, Open);

        Assert.Equal(DropAction.InsertPages, d.Action);
        Assert.Equal(new[] { "anhang.pdf", "Scan 2.PNG", "Scan 10.jpg" }, d.Accepted);
        Assert.Equal(new[] { "notiz.txt", "x.docx" }, d.Rejected);
        Assert.Equal(new[] { "anhang.pdf" }, d.Pdfs);
        Assert.Equal(new[] { "Scan 2.PNG", "Scan 10.jpg" }, d.Images);
        Assert.Equal("Ignoriert (nicht unterstützt): notiz.txt, x.docx", DropRouter.Hint(d));
    }

    [Theory]
    [InlineData(DropArea.Sidebar)]
    [InlineData(DropArea.MainView)]
    [InlineData(DropArea.TabBar)]
    public void UnknownTypesOnly_AreRefusedEverywhere(DropArea area)
    {
        var d = DropRouter.Route(area, new[] { "a.txt", "b", "c.pdf.lnk" }, Open);

        Assert.Equal(DropAction.None, d.Action);
        Assert.Equal(DropRefusal.NothingSupported, d.Refusal);
        Assert.Equal(3, d.Rejected.Count);
        Assert.NotNull(DropRouter.Hint(d));
    }

    [Fact]
    public void Sidebar_WithoutDocument_IsNotAllowed()
    {
        var d = DropRouter.Route(DropArea.Sidebar, new[] { "a.png" }, new DropContext(HasDocument: false));

        Assert.False(d.IsAllowed);
        Assert.Equal(DropRefusal.NoDocument, d.Refusal);
        Assert.Contains("Dokument öffnen", DropRouter.Hint(d), StringComparison.Ordinal);
    }

    [Fact]
    public void Sidebar_WhileSaving_IsNotAllowed()
    {
        var d = DropRouter.Route(DropArea.Sidebar, new[] { "a.png" }, Open with { IsBusy = true });

        Assert.Equal(DropRefusal.Busy, d.Refusal);
        Assert.Empty(d.Accepted);
    }

    [Fact]
    public void Sidebar_WithUsageRestriction_IsNotAllowed()
    {
        var d = DropRouter.Route(DropArea.Sidebar, new[] { "a.pdf" }, Open with { IsRestricted = true });

        Assert.Equal(DropRefusal.Restricted, d.Refusal);
    }

    [Fact]
    public void Sidebar_InOutlineMode_InsertsAndSwitchesToThumbnails()
    {
        var d = DropRouter.Route(DropArea.Sidebar, new[] { "a.png", "b.jpg" }, Open with { SidebarShowsOutline = true });

        Assert.Equal(DropAction.InsertPages, d.Action);
        Assert.True(d.SwitchToThumbnails);
        Assert.Equal(2, d.Accepted.Count);
    }

    [Fact]
    public void MainView_OpensPdfsAndImagesAsDocuments()
    {
        var d = DropRouter.Route(DropArea.MainView, new[] { "b.png", "a.pdf", "c.txt" }, Open);

        Assert.Equal(DropAction.OpenDocuments, d.Action);
        Assert.Equal(new[] { "a.pdf" }, d.Pdfs);
        Assert.Equal(new[] { "b.png" }, d.Images);
        Assert.Equal(new[] { "c.txt" }, d.Rejected);
        Assert.False(d.InNewWindow);
        Assert.False(d.SwitchToThumbnails);
    }

    [Fact]
    public void MainView_FollowsTheNewWindowSetting_OnlyWhenTheWindowShowsADocument()
    {
        var withDocument = DropRouter.Route(DropArea.MainView, new[] { "a.pdf" }, Open with { OpenTarget = OpenTarget.NewWindow });
        var empty = DropRouter.Route(DropArea.MainView, new[] { "a.pdf" }, new DropContext(HasDocument: false, OpenTarget: OpenTarget.NewWindow));

        Assert.True(withDocument.InNewWindow);
        Assert.False(empty.InNewWindow);
    }

    [Fact]
    public void MainView_IsAllowedWithoutDocumentAndWhileSaving()
    {
        var d = DropRouter.Route(DropArea.MainView, new[] { "a.jpg" }, new DropContext(HasDocument: true, IsBusy: true, IsRestricted: true));

        Assert.Equal(DropAction.OpenDocuments, d.Action);
        Assert.Equal(new[] { "a.jpg" }, d.Images);
    }

    [Fact]
    public void TabBar_AlwaysOpensHere_EvenWithTheNewWindowSetting()
    {
        var d = DropRouter.Route(DropArea.TabBar, new[] { "a.pdf", "b.gif" }, Open with { OpenTarget = OpenTarget.NewWindow });

        Assert.Equal(DropAction.OpenDocuments, d.Action);
        Assert.False(d.InNewWindow);
        Assert.Equal(new[] { "a.pdf" }, d.Pdfs);
        Assert.Equal(new[] { "b.gif" }, d.Images);
    }

    [Fact]
    public void EmptyAndBlankEntries_AreIgnored()
    {
        var d = DropRouter.Route(DropArea.Sidebar, new[] { string.Empty, "  ", "a.png" }, Open);

        Assert.Equal(new[] { "a.png" }, d.Accepted);
        Assert.Empty(d.Rejected);
        Assert.Null(DropRouter.Hint(d));
    }
}

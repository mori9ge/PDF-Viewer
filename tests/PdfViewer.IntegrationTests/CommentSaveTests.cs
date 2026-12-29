using System.IO;
using PdfViewer.App.Documents;
using PdfViewer.App.Tabs;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Security;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;
using Xunit.Abstractions;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Comments in real files (decisions 181 to 183), read and written like the app does it, in workers: the text comes back character by
/// character, and what other programs wrote (<c>comments.pdf</c> of the sample script) stays as it was, unless the user changes it.
/// </summary>
[Collection(SandboxTestGroup.Name)]
public sealed class CommentSaveTests(ITestOutputHelper output) : IDisposable
{
    private const string Text = "Prüfen: § 5 Abs. 2, „Zitat“ – 5 €\nZweite Zeile\n\n  eingerückt,\tTabulator 😀 Ж ";
    private static readonly int[] First = { 0 };
    private readonly string _folder = Directory.CreateTempSubdirectory("PdfViewer-comments-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Copy(string name = "a.pdf")
    {
        var path = Path.Combine(_folder, name);
        File.Copy(SampleScript.Get(SampleScript.Comments), path, overwrite: true);
        return path;
    }

    private static DocumentSession Open(string path, string? password = null) => SessionFactory.Create(path, password, TestConsent.NoQuestions()).Session!;

    /// <summary>Reads the annotations of all pages, like showing them does.</summary>
    private static void Show(DocumentSession session)
    {
        foreach (var page in session.Model.Pages)
        {
            session.Model.AnnotationSource!.GetImported(AnnotationStore.Key(page));
        }
    }

    private async Task<IReadOnlyList<IReadOnlyList<AnnotationDump.Entry>>> SaveAsync(DocumentSession session, string name = "b.pdf")
    {
        await session.WhenFormModelsLoadedAsync();
        var path = Path.Combine(_folder, name);
        await DocumentSaver.SaveAsync(session, path, false, null, CancellationToken.None);
        return AnnotationDump.Read(File.ReadAllBytes(path));
    }

    private static HighlightAnnotation NewComment(string text, RectD? rect = null) =>
        new(AnnotationIds.Next(), AnnotationPalette.DefaultHighlight, new[] { Quad.FromRect(rect ?? new RectD(72, 600, 200, 14)) }) { Comment = text };

    private static Annotation Find(DocumentSession session, int page, string comment) =>
        session.Model.GetAnnotations(session.Model[page]).Items.Single(a => a.Comment.StartsWith(comment, StringComparison.Ordinal));

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_comment_comes_back_character_by_character()
    {
        using var session = Open(Copy());
        Show(session);
        session.Model.AddAnnotations(new[] { (session.Model[0], (Annotation)NewComment(Text)), (session.Model[1], NewComment("Nur ASCII")) });
        var written = await SaveAsync(session);
        Assert.Equal(Text.Replace('\n', '\r'), written[0][^1].Contents);
        Assert.NotNull(written[0][^1].Dict["/AP"]); // viewers that make no appearance show the mark as well

        // The session goes on with the saved file; another one opens it afresh.
        Assert.Equal(Text, Find(session, 0, "Prüfen: § 5 Abs. 2, „").Comment);
        using var again = Open(Path.Combine(_folder, "b.pdf"));
        Show(again);
        var read = Assert.IsType<HighlightAnnotation>(Find(again, 0, "Prüfen: § 5 Abs. 2, „"));
        Assert.Equal((Text, false), (read.Comment, read.IsReadOnly));
        Assert.Equal(72, read.Bounds.Left, 2);
        Assert.Equal(600, read.Bounds.Top, 2);
    }

    /// <summary>Formats, name and date (decision 185): read again by the worker, and as every program finds them in the file.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Formats_name_and_date_come_back()
    {
        var now = new DateTimeOffset(2026, 12, 27, 14, 5, 9, TimeSpan.Zero);
        var content = CommentContent.Create("Prüfen: § 5 <x> & „y“ 😀\n  Zeile 2", new[] { new CommentRun(6, CommentStyle.Bold), new CommentRun(2, 0), new CommentRun(3, CommentStyle.Italic | CommentStyle.Underline) });
        using var session = Open(Copy());
        Show(session);
        session.Model.AddAnnotations(new[] { (session.Model[0], CommentPolicy.Write(NewComment(string.Empty), content, "Max Österreich", now)) });
        var changed = Find(session, 0, "Zeichnung");
        session.Model.ReplaceAnnotation(session.Model[0], CommentPolicy.Write(changed, CommentContent.Create("Fett", new[] { new CommentRun(4, CommentStyle.Bold) }), "Max Österreich", now), "x");
        var written = (await SaveAsync(session))[0];
        Assert.Equal(("Max Österreich", "D:20261227140509Z", "D:20261227140509Z"), (AnnotationDump.Text(written[^1].Dict["/T"]), AnnotationDump.Text(written[^1].Dict["/M"]), AnnotationDump.Text(written[^1].Dict["/CreationDate"])));
        Assert.Contains("font-weight:bold", AnnotationDump.Text(written[^1].Dict["/RC"]), StringComparison.Ordinal);

        using var again = Open(Path.Combine(_folder, "b.pdf"));
        Show(again);
        var read = Find(again, 0, "Prüfen: § 5 <x>");
        Assert.Equal((content, "Max Österreich", now), (read.CommentContent, read.Author, read.Modified));
        var drawing = Find(again, 0, "Fett");
        Assert.Equal((CommentStyle.Bold, "Erika Beispiel", now), (Assert.Single(drawing.CommentContent.Runs).Style, drawing.Author, drawing.Modified));

        // Without formats again: the formatted version in the file must not keep them.
        again.Model.ReplaceAnnotation(again.Model[0], CommentPolicy.Write(read, CommentContent.Plain(content.Text), string.Empty, now), "x");
        Assert.DoesNotContain("bold", AnnotationDump.Text((await SaveAsync(again, "c.pdf"))[0][^1].Dict["/RC"]), StringComparison.Ordinal);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void Comments_of_other_programs_are_read_with_what_can_be_done_with_them()
    {
        using var session = Open(Copy());
        Show(session);
        var items = session.Model.GetAnnotations(session.Model[0]).Items;
        Assert.Equal(
            new[]
            {
                (typeof(HighlightAnnotation), "Prüfen: § 5 Absatz 2\nZweite Zeile mit ÄÖÜ", false),
                (typeof(ForeignComment), "Notiz mit ß", true),
                (typeof(ForeignComment), "Unterstrichen: bitte belegen", true),
                (typeof(ForeignComment), "Rechteck um die Abbildung", true),
                (typeof(HighlightAnnotation), "Gesperrter Kommentar", true),
                (typeof(InkAnnotation), "Zeichnung mit Kommentar", false),
            },
            items.Select(a => (a.GetType(), a.Comment, a.IsReadOnly)));
        var underline = Assert.IsType<ForeignComment>(items[2]);
        Assert.Equal((2, false), (underline.Quads.Count, underline.HasIcon));
        Assert.True(Assert.IsType<ForeignComment>(items[1]).HasIcon);
        Assert.Equal(("Erika Beispiel", new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero)), (items[0].Author, items[0].Modified));
        var reply = Assert.Single(items[0].Thread.Replies);
        Assert.Equal(("Antwort auf den ersten Kommentar", "Max Beispiel", null, false), (reply.Content.Text, reply.Author, reply.Modified, items[0].Thread.Status.IsResolved));
        Assert.All(items.Skip(1), i => Assert.Equal(CommentThread.Empty, i.Thread));
        Assert.False(items[0].CommentContent.IsFormatted); // its formatted version says something else

        // The rotated page: the mark lies on its text, which stands upright beside the CropBox in page coordinates.
        var mark = Assert.IsType<HighlightAnnotation>(Assert.Single(session.Model.GetAnnotations(session.Model[1]).Items));
        var text = session.Sources.GetPageText(session.Model[1], CancellationToken.None);
        Assert.True(mark.Bounds.Inflate(2, 2).Contains(text.Lines[0].Bounds.Center), $"{mark.Bounds} {text.Lines[0].Bounds}");
    }

    /// <summary>The list of all comments reads pages that were never shown (decision 188): the same as showing them, and nothing changes in the file.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Reading_all_pages_in_the_background_is_like_showing_them()
    {
        var original = AnnotationDump.Read(File.ReadAllBytes(Copy()));
        using var shown = Open(Path.Combine(_folder, "a.pdf"));
        Show(shown);
        using var session = Open(Path.Combine(_folder, "a.pdf"));
        Assert.Equal(2, CommentList.Build(session.Model.Pages, session.Sources.TryGetImported).Unread.Count);
        foreach (var page in session.Model.Pages)
        {
            await session.ReadAnnotationsAsync(AnnotationStore.Key(page), CancellationToken.None);
        }

        var list = CommentList.Build(session.Model.Pages, session.Sources.TryGetImported);
        Assert.Empty(list.Unread);
        Assert.Equal(
            CommentList.Build(shown.Model.Pages, shown.Sources.TryGetImported).Entries.Select(e => (e.Page, e.Comment.Comment, e.Comment.Author, e.Comment.FileIndex, e.Comment.Thread.Replies.Length)),
            list.Entries.Select(e => (e.Page, e.Comment.Comment, e.Comment.Author, e.Comment.FileIndex, e.Comment.Thread.Replies.Length)));
        Assert.Equal(7, list.Entries.Count);
        for (var page = 0; page < 2; page++)
        {
            SandboxedDocumentTests.AssertTile(shown.Sources.Get(shown.Model[page].SourceId).Document, session.Sources.Get(session.Model[page].SourceId).Document, page, 0, null); // nothing is drawn twice
        }

        var written = await SaveAsync(session);
        Assert.Equal(original.SelectMany(p => p).Select(e => e.Text), written.SelectMany(p => p).Select(e => e.Text));
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.ReadAnnotationsAsync(AnnotationStore.Key(session.Model[0]), stop.Token));
    }

    /// <summary>The core of decision 183, for every way pages are written.</summary>
    [RequiresTheory(TestRequirement.Sandbox)]
    [InlineData("shown")]
    [InlineData("own comment")]
    [InlineData("rotated")]
    [InlineData("moved")]
    [InlineData("other file")]
    [InlineData("twice")]
    public async Task What_other_programs_wrote_stays_as_it_was(string how)
    {
        var original = AnnotationDump.Read(File.ReadAllBytes(Copy()));
        using var session = Open(Path.Combine(_folder, "a.pdf"));
        Show(session);
        var model = session.Model;
        var pageOf = new[] { 0, 1 };
        switch (how)
        {
            case "own comment":
                model.AddAnnotations(new[] { (model[0], (Annotation)NewComment(Text)), (model[1], NewComment(Text)) });
                break;
            case "rotated":
                model.Rotate(new[] { 0, 1 }, 90);
                break;
            case "moved":
                model.Move(new[] { 1 }, 0);
                pageOf = new[] { 1, 0 };
                break;
            case "other file":
                var other = session.Sources.Add(SandboxedDocument.TryOpen(WriteText(), null, TestConsent.NoQuestions()).Document!, "text.pdf", null);
                model.Insert(session.Sources.PagesOf(other.Id).Take(1).ToList(), 1);
                pageOf = new[] { 0, 2 };
                break;
            case "twice": // saved again from what was saved
                await SaveAsync(session, "zwischen.pdf");
                Show(session);
                model.AddAnnotations(new[] { (model[0], (Annotation)NewComment("zweite Runde")) });
                break;
        }

        var written = await SaveAsync(session);
        for (var i = 0; i < pageOf.Length; i++)
        {
            var (before, after) = (original[i], written[pageOf[i]]);
            if (how == "other file" && i == 0)
            {
                // Recombined pages are imported: the pop-up window (a position, no text) goes, because PDFium loses its parent.
                Assert.DoesNotContain(after, e => e.Subtype == "Popup");
                Assert.Equal(before.Where(e => e.Subtype != "Popup").Select(e => (e.Subtype, e.Contents, AnnotationDump.Text(e.Dict["/T"]))), after.Select(e => (e.Subtype, e.Contents, AnnotationDump.Text(e.Dict["/T"]))));
                Assert.Equal("annotation 0", after[1].Text.Split('\n').Single(l => l.StartsWith("/IRT=", StringComparison.Ordinal))[5..]);
                continue;
            }

            Assert.True(after.Count - before.Count is 0 or 1, $"{before.Count} -> {after.Count}");
            for (var k = 0; k < before.Count; k++)
            {
                Assert.Equal(before[k].Text, after[k].Text);
            }
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_changed_comment_of_another_program_changes_nothing_else()
    {
        var original = AnnotationDump.Read(File.ReadAllBytes(Copy()))[0];
        using var session = Open(Path.Combine(_folder, "a.pdf"));
        Show(session);
        var mark = Find(session, 0, "Prüfen");
        Assert.True(session.Model.ReplaceAnnotation(session.Model[0], CommentPolicy.Write(mark, CommentContent.Plain("Erledigt: § 6\nDanke"), "Max Beispiel", DateTimeOffset.UtcNow), "Kommentar geändert"));
        var written = (await SaveAsync(session))[0];
        Assert.Equal(original.Count, written.Count);
        Assert.Equal(original.Skip(1).Select(e => e.Text), written.Skip(1).Select(e => e.Text));
        Assert.Equal("Erledigt: § 6\rDanke", written[0].Contents);
        var formatted = AnnotationDump.Text(written[0].Dict["/RC"]);
        Assert.Contains("Erledigt: § 6", formatted, StringComparison.Ordinal);
        Assert.DoesNotContain("Formatierter", formatted, StringComparison.Ordinal);
        Assert.NotEqual(AnnotationDump.Text(original[0].Dict["/M"]), AnnotationDump.Text(written[0].Dict["/M"]));
        Assert.Equal(Without(original[0]), Without(written[0]));

        static IEnumerable<string> Without(AnnotationDump.Entry entry) =>
            entry.Text.Split('\n').Where(l => l.Contains('=', StringComparison.Ordinal) && l.TrimStart('/').Split('=')[0] is not ("Contents" or "RC" or "M"));
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Another_color_keeps_the_comment_and_its_author()
    {
        using var session = Open(Copy());
        Show(session);
        session.Model.SetAnnotationColor(session.Model[0], Find(session, 0, "Prüfen").Id, new AnnotationColor(255, 0, 0));
        var written = (await SaveAsync(session))[0][0];
        Assert.Equal(("Prüfen: § 5 Absatz 2\rZweite Zeile mit ÄÖÜ", "Erika Beispiel"), (written.Contents, AnnotationDump.Text(written.Dict["/T"])));
        Show(session);
        Assert.Equal(new AnnotationColor(255, 0, 0), Find(session, 0, "Prüfen").Color);
    }

    /// <summary>A deleted comment takes its pop-up window and its answers along: they would hang on nothing.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_deleted_comment_goes_with_its_window_and_nothing_else()
    {
        var original = AnnotationDump.Read(File.ReadAllBytes(Copy()))[0];
        using var session = Open(Path.Combine(_folder, "a.pdf"));
        Show(session);
        session.Model.RemoveAnnotation(session.Model[0], Find(session, 0, "Prüfen").Id);
        session.Model.RemoveAnnotation(session.Model[0], Find(session, 0, "Zeichnung").Id);
        var written = (await SaveAsync(session))[0];
        Assert.Equal(original.Where((_, i) => i is not (0 or 1 or 2 or 7)).Select(e => (e.Subtype, e.Contents)), written.Select(e => (e.Subtype, e.Contents)));
    }

    /// <summary>Copies of a page can share their annotations in the new file: each still has every one exactly once.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Copies_of_a_page_have_the_same_comments_once()
    {
        using var session = Open(Copy());
        Show(session);
        var model = session.Model;
        model.AddAnnotations(new[] { (model[0], (Annotation)NewComment(Text)) });
        model.RemoveAnnotation(model[0], Find(session, 0, "Zeichnung").Id);
        model.ReplaceAnnotation(model[0], Find(session, 0, "Prüfen: § 5 Absatz") with { Comment = "geändert" }, "x");
        model.Insert(new[] { model[0], model[0] with { Rotation = 90 } }, 2);
        var written = await SaveAsync(session);
        Assert.Equal(4, written.Count);
        foreach (var page in new[] { 0, 2, 3 })
        {
            output.WriteLine($"{page}: {string.Join(", ", written[page].Select(e => e.Subtype))}");
            Assert.Equal(11, written[page].Count); // 12, without the window and the drawing, with the new one
            Assert.Single(written[page], e => e.Contents == Text.Replace('\n', '\r'));
            Assert.Single(written[page], e => e.Contents == "geändert");
            Assert.DoesNotContain(written[page], e => e.Subtype == "Ink");
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Extracted_pages_take_their_comments_along()
    {
        using var session = Open(Copy());
        Show(session);
        session.Model.AddAnnotations(new[] { (session.Model[1], (Annotation)NewComment(Text)) });
        session.Model.Delete(First);
        var page = Assert.Single(await SaveAsync(session));
        Assert.Equal(new[] { "Kommentar auf der gedrehten Seite", Text.Replace('\n', '\r') }, page.Select(e => e.Contents));
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Comments_in_a_protected_file()
    {
        var path = Path.Combine(_folder, "geschuetzt.pdf");
        File.WriteAllBytes(path, PasswordOpenTests.Encrypt(File.ReadAllBytes(SampleScript.Get(SampleScript.Comments)), PasswordOpenTests.Method.Aes256, "öffnen", "besitzer"));
        using (var session = Open(path, "besitzer"))
        {
            await session.WhenFormModelsLoadedAsync();
            Show(session);
            session.Model.AddAnnotations(new[] { (session.Model[0], (Annotation)NewComment(Text)) });
            session.Model.ReplaceAnnotation(session.Model[0], Find(session, 0, "Prüfen: § 5 Absatz") with { Comment = "geändert §" }, "x");
            await DocumentSaver.SaveAsync(session, path, false, null, CancellationToken.None, OutputSecurity.For(ProtectionVerdict.SaveProtected, session.ProtectionPassword));
        }

        Assert.Equal(PdfOpenError.PasswordRequired, PdfiumDocument.TryOpen(path).Error?.Error);
        using var again = Open(path, "besitzer");
        Show(again);
        Assert.Equal(Text, Find(again, 0, "Prüfen: § 5 Abs. 2, „").Comment);
        Assert.IsType<HighlightAnnotation>(Find(again, 0, "geändert §"));
        Assert.Equal(7, again.Model.GetAnnotations(again.Model[0]).Comments.Count);
    }

    // ---------------------------------------------------------------- answers and status (decision 187)

    private static readonly DateTimeOffset Now = new(2026, 12, 27, 14, 5, 9, TimeSpan.Zero);

    private static string LineOf(AnnotationDump.Entry entry, string key) =>
        entry.Text.Split('\n').SingleOrDefault(l => l.StartsWith(key + "=", StringComparison.Ordinal))?[(key.Length + 1)..] ?? string.Empty;

    private static void SetThread(DocumentSession session, int page, string comment, Func<CommentThread, CommentThread> change)
    {
        var annotation = Find(session, page, comment);
        Assert.True(session.Model.ReplaceAnnotation(session.Model[page], annotation with { Thread = change(annotation.Thread) }, "x"));
    }

    /// <summary>On a new comment, one of another program, a sticky note that is read-only, a locked one: written as references, the rest untouched.</summary>
    [RequiresTheory(TestRequirement.Sandbox)]
    [InlineData(false)]
    [InlineData(true)] // recombined pages are written by importing them
    public async Task Answers_and_status_come_back_and_change_nothing_else(bool recombined)
    {
        var original = AnnotationDump.Read(File.ReadAllBytes(Copy()))[0];
        using var session = Open(Path.Combine(_folder, "a.pdf"));
        Show(session);
        session.Model.AddAnnotations(new[] { (session.Model[0], (Annotation)NewComment("Eigener")) });
        var bold = CommentContent.Create("Fett § 5\nZeile 2", new[] { new CommentRun(4, CommentStyle.Bold) });
        foreach (var comment in new[] { "Eigener", "Prüfen", "Notiz", "Gesperrter" })
        {
            SetThread(session, 0, comment, t => t.Add(bold, "Max Beispiel", Now).Add(CommentContent.Plain("zweite"), string.Empty, Now.AddMinutes(1)).WithStatus(true, "Max Beispiel", Now.AddMinutes(2)));
        }

        SetThread(session, 1, "Kommentar auf der gedrehten", t => t.Add(CommentContent.Plain("Seite 2"), "Max Beispiel", Now));
        if (recombined)
        {
            session.Model.Insert(new[] { session.Model[1] }, 2);
        }

        var written = await SaveAsync(session);
        var before = original.Where(e => !recombined || e.Subtype != "Popup").ToList();
        for (var k = 0; k < before.Count; k++)
        {
            Assert.True(recombined ? before[k].Contents == written[0][k].Contents : before[k].Text == written[0][k].Text, $"annotation {k} changed: {written[0][k].Text}");
        }

        // The own comment, then three annotations for each of the four comments.
        Assert.Equal(before.Count + 1 + 12, written[0].Count);
        foreach (var comment in new[] { "Eigener", "Prüfen: § 5", "Notiz", "Gesperrter" })
        {
            var parent = written[0].ToList().FindIndex(e => e.Contents.StartsWith(comment, StringComparison.Ordinal));
            var answers = written[0].Where(e => LineOf(e, "/IRT") == $"annotation {parent}" && LineOf(e, "/F") == "30").ToList();
            Assert.Equal(new[] { "Fett § 5\rZeile 2", "zweite", "Gelöst" }, answers.Select(a => a.Contents));
            Assert.Equal(("(Completed)", "(Review)", "(Max Beispiel)"), (LineOf(answers[2], "/State"), LineOf(answers[2], "/StateModel"), LineOf(answers[2], "/T")));
        }

        using var again = Open(Path.Combine(_folder, "b.pdf"));
        Show(again);
        foreach (var comment in new[] { "Eigener", "Prüfen", "Notiz", "Gesperrter" })
        {
            var thread = Find(again, 0, comment).Thread;
            Assert.Equal((bold, "Max Beispiel", Now), (thread.Replies[^2].Content, thread.Replies[^2].Author, thread.Replies[^2].Modified));
            Assert.Equal(("zweite", string.Empty), (thread.Replies[^1].Content.Text, thread.Replies[^1].Author));
            Assert.Equal(comment == "Prüfen" ? 3 : 2, thread.Replies.Length);
            Assert.Equal(new CommentStatus(true, "Max Beispiel", Now.AddMinutes(2)), thread.Status);
        }

        Assert.Equal(7, again.Model.GetAnnotations(again.Model[0]).Comments.Count);
        Assert.All(Enumerable.Range(1, recombined ? 2 : 1), p => Assert.Equal("Seite 2", Assert.Single(Find(again, p, "Kommentar auf").Thread.Replies).Content.Text));

        // Settled the other way, one answer changed, one removed.
        SetThread(again, 0, "Notiz", t => t.WithStatus(false, "Max Beispiel", Now.AddMinutes(3)).Change(t.Replies[0].Id, CommentContent.Plain("geändert"), "Anderer", Now.AddMinutes(4)).Remove(t.Replies[1].Id));
        SetThread(again, 0, "Eigener", t => t.Change(t.Replies[0].Id, CommentContent.Plain("später geändert"), string.Empty, Now.AddDays(1)));
        var last = await SaveAsync(again, "c.pdf");
        Assert.Equal(written[0].Count, last[0].Count); // one less, one status more
        Show(again);
        var end = Find(again, 0, "Notiz").Thread;
        Assert.Equal(("geändert", "Max Beispiel", false), (Assert.Single(end.Replies).Content.Text, end.Replies[0].Author, end.Status.IsResolved));
        Assert.Equal(2, end.StatusEntries.Length);
        Assert.Equal(new[] { "später geändert", "zweite" }, Find(again, 0, "Eigener").Thread.Replies.Select(r => r.Content.Text)); // the order stays

        // The comment goes with everything that hangs on it.
        again.Model.RemoveAnnotation(again.Model[0], Find(again, 0, "Eigener").Id);
        var without = await SaveAsync(again, "d.pdf");
        Assert.Equal(last[0].Count - 4, without[0].Count);
        Assert.DoesNotContain(without[0], e => LineOf(e, "/IRT") == "missing");
    }

    /// <summary>A file may hold its annotations directly in the page: a reference needs an object to name.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task An_annotation_that_is_no_object_of_its_own_can_be_answered()
    {
        var page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Annots [ << /Type /Annot /Subtype /Text /Rect [10 10 30 30] /Contents (Direkt) /T (Erika Beispiel) >> ] >>";
        var objects = new[] { "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>", page };
        var pdf = new System.Text.StringBuilder("%PDF-1.7\n");
        var offsets = objects.Select((o, i) =>
        {
            var at = pdf.Length;
            pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{o}\nendobj\n");
            return at;
        }).ToList();
        var xref = pdf.Length;
        pdf.Append("xref\n0 4\n0000000000 65535 f \n").Append(string.Concat(offsets.Select(o => $"{o:D10} 00000 n \n"))).Append(System.Globalization.CultureInfo.InvariantCulture, $"trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        var path = Path.Combine(_folder, "direkt.pdf");
        File.WriteAllText(path, pdf.ToString());
        using var session = Open(path);
        Show(session);
        SetThread(session, 0, "Direkt", t => t.Add(CommentContent.Plain("Antwort"), "Max Beispiel", Now));
        var written = Assert.Single(await SaveAsync(session));
        Assert.Equal("annotation 0", LineOf(written[1], "/IRT"));
        Show(session);
        Assert.Equal("Antwort", Assert.Single(Find(session, 0, "Direkt").Thread.Replies).Content.Text);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Answers_in_a_protected_file()
    {
        var path = Path.Combine(_folder, "geschuetzt.pdf");
        File.WriteAllBytes(path, PasswordOpenTests.Encrypt(File.ReadAllBytes(SampleScript.Get(SampleScript.Comments)), PasswordOpenTests.Method.Aes256, "öffnen", "besitzer"));
        using (var session = Open(path, "besitzer"))
        {
            await session.WhenFormModelsLoadedAsync();
            Show(session);
            SetThread(session, 0, "Prüfen", t => t.Add(CommentContent.Plain("Geheime Antwort"), "Max Beispiel", Now).WithStatus(true, string.Empty, Now));
            await DocumentSaver.SaveAsync(session, path, false, null, CancellationToken.None, OutputSecurity.For(ProtectionVerdict.SaveProtected, session.ProtectionPassword));
        }

        Assert.Equal(PdfOpenError.PasswordRequired, PdfiumDocument.TryOpen(path).Error?.Error);
        using var again = Open(path, "besitzer");
        Show(again);
        var thread = Find(again, 0, "Prüfen").Thread;
        Assert.Equal(("Geheime Antwort", true), (thread.Replies[^1].Content.Text, thread.Status.IsResolved));
    }

    /// <summary>A comment changes nothing on the paper: neither its text nor a sign is part of the page.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public void A_comment_is_not_printed()
    {
        using var session = Open(Path.Combine(WriteText()));
        var plain = Print(session, NewComment(string.Empty));
        session.Model.Undo();
        Assert.True(plain.AsSpan().SequenceEqual(Print(session, NewComment(Text))), "the comment is visible on the paper");
        session.Model.Undo();
        Assert.False(plain.AsSpan().SequenceEqual(Print(session, null)), "the mark is missing on the paper");

        static byte[] Print(DocumentSession session, Annotation? annotation)
        {
            if (annotation is not null)
            {
                session.Model.AddAnnotations(new[] { (session.Model[0], annotation) });
            }

            using var print = new PdfiumAssembler(session.Sources).PreparePrint(session.Model.Pages.Take(1).ToList(), session.ExportOptions(flattenForms: true), null, CancellationToken.None);
            return PrintTestHelpers.Band(print, 0, 595, 842, 0, 0, 842, annotations: true, grayscale: false);
        }
    }

    private string WriteText()
    {
        var path = Path.Combine(_folder, "text.pdf");
        File.WriteAllBytes(path, PdfiumSourcesTests.CreateTextPdf("Haupt", pages: 2));
        return path;
    }
}

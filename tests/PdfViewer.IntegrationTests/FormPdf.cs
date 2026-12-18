using System.Globalization;
using System.IO;
using System.Text;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Builds small AcroForm PDFs (plain PDF 1.7, classic cross-reference table, every widget with an appearance stream)
/// for the form tests. The same forms are written by <c>samples/New-SamplePdfs.ps1</c> as <c>form.pdf</c> and
/// <c>form-two-pages.pdf</c>. Non-ASCII option labels use octal escapes (PDFDocEncoding), so this file stays ASCII.
/// </summary>
internal static class FormPdf
{
    /// <summary>
    /// Page 1: text (single line, multi-line, comb with MaxLen 5, MaxLen 4, password, read-only with value), checkbox,
    /// radio group with NoToggleToOff, radio group without it, combo box, editable combo box, multi-select list box,
    /// signature field, push button. Page 2 (/Rotate 90): one text field with /MK /R 90.
    /// </summary>
    public static byte[] CreateForm()
    {
        var b = new Builder();
        var helv = b.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var zadb = b.Add("<< /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats >>");
        var dr = $"<< /Font << /Helv {helv} 0 R /ZaDb {zadb} 0 R >> >>";
        var page1 = b.Reserve();
        var page2 = b.Reserve();
        var pages = b.Reserve();
        var fields = new List<int>();
        var annots1 = new List<int>();
        var annots2 = new List<int>();

        int Text(string name, double[] rect, int flags, string extra = "", string value = "", int page = 1)
        {
            var p = page == 1 ? page1 : page2;
            var ap = b.AddStream(FieldAp(rect, value, dr), $"/Type /XObject /Subtype /Form /BBox [0 0 {W(rect)} {H(rect)}] /Resources {dr}");
            var id = b.Add($"<< /Type /Annot /Subtype /Widget /FT /Tx /T ({name}) /Ff {flags} /Rect {R(rect)} /P {p} 0 R /F 4 /DA (/Helv 0 Tf 0 g) /V ({value}) /DV ({value}) /MK << /BC [0.5 0.5 0.5] /BG [1 1 1] >> /AP << /N {ap} 0 R >> {extra} >>");
            fields.Add(id);
            (page == 1 ? annots1 : annots2).Add(id);
            return id;
        }

        Text("name", new double[] { 160, 760, 420, 780 }, 0);
        Text("notes", new double[] { 160, 680, 420, 750 }, 4096);
        Text("zip", new double[] { 160, 650, 260, 670 }, 1 << 24, "/MaxLen 5");
        Text("code", new double[] { 160, 620, 260, 640 }, 0, "/MaxLen 4");
        Text("secret", new double[] { 160, 590, 420, 610 }, 1 << 13);
        Text("fixed", new double[] { 160, 560, 420, 580 }, 1, value: "fest");

        // Checkbox
        {
            var rect = new double[] { 160, 530, 174, 544 };
            var on = b.AddStream(CheckAp(rect, "4", dr), $"/Type /XObject /Subtype /Form /BBox [0 0 14 14] /Resources {dr}");
            var off = b.AddStream(BoxAp(rect), "/Type /XObject /Subtype /Form /BBox [0 0 14 14]");
            var id = b.Add($"<< /Type /Annot /Subtype /Widget /FT /Btn /T (agree) /Ff 0 /Rect {R(rect)} /P {page1} 0 R /F 4 /DA (/ZaDb 0 Tf 0 g) /V /Off /DV /Off /AS /Off /MK << /BC [0.5 0.5 0.5] /BG [1 1 1] /CA (4) >> /AP << /N << /Ja {on} 0 R /Off {off} 0 R >> >> >>");
            fields.Add(id);
            annots1.Add(id);
        }

        void Radio(string name, int flags, double y, params string[] states)
        {
            var parent = b.Reserve();
            var kids = new List<int>();
            for (var i = 0; i < states.Length; i++)
            {
                var rect = new double[] { 160 + (i * 60), y, 174 + (i * 60), y + 14 };
                var on = b.AddStream(CheckAp(rect, "l", dr), $"/Type /XObject /Subtype /Form /BBox [0 0 14 14] /Resources {dr}");
                var off = b.AddStream(BoxAp(rect), "/Type /XObject /Subtype /Form /BBox [0 0 14 14]");
                var kid = b.Add($"<< /Type /Annot /Subtype /Widget /Parent {parent} 0 R /Rect {R(rect)} /P {page1} 0 R /F 4 /AS /Off /MK << /BC [0.5 0.5 0.5] /BG [1 1 1] /CA (l) >> /AP << /N << /{states[i]} {on} 0 R /Off {off} 0 R >> >> >>");
                kids.Add(kid);
                annots1.Add(kid);
            }

            b.Set(parent, $"<< /FT /Btn /T ({name}) /Ff {flags} /V /Off /DV /Off /DA (/ZaDb 0 Tf 0 g) /Kids [{string.Join(" ", kids.Select(k => $"{k} 0 R"))}] >>");
            fields.Add(parent);
        }

        Radio("color", (1 << 15) | (1 << 14), 500, "rot", "gruen", "blau");
        Radio("size", 1 << 15, 470, "S", "M", "L");

        int Choice(string name, double[] rect, int flags, string options, string value)
        {
            var ap = b.AddStream(FieldAp(rect, value, dr), $"/Type /XObject /Subtype /Form /BBox [0 0 {W(rect)} {H(rect)}] /Resources {dr}");
            var id = b.Add($"<< /Type /Annot /Subtype /Widget /FT /Ch /T ({name}) /Ff {flags} /Opt [{options}] /Rect {R(rect)} /P {page1} 0 R /F 4 /DA (/Helv 0 Tf 0 g) /V ({value}) /DV ({value}) /MK << /BC [0.5 0.5 0.5] /BG [1 1 1] >> /AP << /N {ap} 0 R >> >>");
            fields.Add(id);
            annots1.Add(id);
            return id;
        }

        Choice("country", new double[] { 160, 440, 420, 460 }, 1 << 17, @"(Deutschland) (\326sterreich) (Schweiz)", "Deutschland");
        Choice("city", new double[] { 160, 410, 420, 430 }, (1 << 17) | (1 << 18), @"(Berlin) (Hamburg) (M\374nchen)", "");
        Choice("langs", new double[] { 160, 330, 420, 400 }, 1 << 21, @"(Deutsch) (Englisch) (Franz\366sisch) (Spanisch) (Italienisch)", "");

        // Signature (no appearance) and push button
        {
            var rect = new double[] { 160, 280, 420, 320 };
            var id = b.Add($"<< /Type /Annot /Subtype /Widget /FT /Sig /T (signature) /Rect {R(rect)} /P {page1} 0 R /F 4 /MK << /BC [0.5 0.5 0.5] >> >>");
            fields.Add(id);
            annots1.Add(id);
            rect = new double[] { 160, 250, 240, 270 };
            var ap = b.AddStream(ButtonAp(rect, dr), $"/Type /XObject /Subtype /Form /BBox [0 0 80 20] /Resources {dr}");
            id = b.Add($"<< /Type /Annot /Subtype /Widget /FT /Btn /T (ok) /Ff {1 << 16} /Rect {R(rect)} /P {page1} 0 R /F 4 /DA (/Helv 0 Tf 0 g) /MK << /BC [0.3 0.3 0.3] /BG [0.85 0.85 0.85] /CA (OK) >> /AP << /N {ap} 0 R >> >>");
            fields.Add(id);
            annots1.Add(id);
        }

        // Page 2, displayed rotated by 90 degrees: the field is tall in user space, upright on screen (/MK /R 90).
        Text("rotated", new double[] { 100, 300, 130, 600 }, 0, "/MK << /BC [0.5 0.5 0.5] /BG [1 1 1] /R 90 >>", page: 2);

        var labels1 = new StringBuilder("BT /F1 16 Tf 72 800 Td (Formular) Tj ET\n");
        foreach (var (y, label) in new[]
        {
            (766, "Name"), (736, "Bemerkungen"), (656, "PLZ (Kamm)"), (626, "Code (max. 4)"), (596, "Passwort"),
            (566, "Nur lesen"), (534, "Einverstanden"), (504, "Farbe"), (474, @"Gr\366\337e"), (446, "Land"),
            (416, "Stadt"), (386, "Sprachen"), (300, "Unterschrift"), (256, "Knopf"),
        })
        {
            labels1.Append(CultureInfo.InvariantCulture, $"BT /F1 10 Tf 72 {y} Td ({label}) Tj ET\n");
        }

        var content1 = b.AddStream(labels1.ToString(), string.Empty);
        var content2 = b.AddStream("BT /F1 14 Tf 0 1 -1 0 80 300 Tm (Gedrehte Seite) Tj ET\n", string.Empty);
        var res = $"<< /Font << /F1 {helv} 0 R >> >>";
        b.Set(page1, $"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 595 842] /Resources {res} /Contents {content1} 0 R /Annots [{Refs(annots1)}] >>");
        b.Set(page2, $"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 595 842] /Rotate 90 /Resources {res} /Contents {content2} 0 R /Annots [{Refs(annots2)}] >>");
        b.Set(pages, $"<< /Type /Pages /Kids [{page1} 0 R {page2} 0 R] /Count 2 >>");
        var acroForm = b.Add($"<< /Fields [{Refs(fields)}] /DR {dr} /DA (/Helv 0 Tf 0 g) >>");
        var catalog = b.Add($"<< /Type /Catalog /Pages {pages} 0 R /AcroForm {acroForm} 0 R >>");
        return b.Build(catalog);
    }

    /// <summary>Two text fields on each of two pages (tab order across the page break).</summary>
    public static byte[] CreateTwoPages() => CreateTextPages(new[] { new[] { "p1a", "p1b" }, new[] { "p2a", "p2b" } });

    /// <summary>A text-only form: pages with the given field names, two per row from top to bottom.</summary>
    public static byte[] CreateTextPages(IReadOnlyList<IReadOnlyList<string>> pageFields, string extraCatalog = "", string extraAcroForm = "")
    {
        var b = new Builder();
        var helv = b.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var dr = $"<< /Font << /Helv {helv} 0 R >> >>";
        var pages = b.Reserve();
        var pageIds = new List<int>();
        var fields = new List<int>();
        for (var p = 0; p < pageFields.Count; p++)
        {
            var page = b.Reserve();
            pageIds.Add(page);
            var annots = new List<int>();
            var text = new StringBuilder().Append(CultureInfo.InvariantCulture, $"BT /F1 14 Tf 72 800 Td (Seite {p + 1}) Tj ET\n");
            for (var i = 0; i < pageFields[p].Count; i++)
            {
                var y = 740 - (i * 40);
                var rect = new double[] { 160, y, 420, y + 20 };
                var ap = b.AddStream(FieldAp(rect, string.Empty, dr), $"/Type /XObject /Subtype /Form /BBox [0 0 260 20] /Resources {dr}");
                var id = b.Add($"<< /Type /Annot /Subtype /Widget /FT /Tx /T ({pageFields[p][i]}) /Rect {R(rect)} /P {page} 0 R /F 4 /DA (/Helv 12 Tf 0 g) /MK << /BC [0.5 0.5 0.5] /BG [1 1 1] >> /AP << /N {ap} 0 R >> >>");
                annots.Add(id);
                fields.Add(id);
                text.Append(CultureInfo.InvariantCulture, $"BT /F1 10 Tf 72 {y + 6} Td ({pageFields[p][i]}) Tj ET\n");
            }

            var content = b.AddStream(text.ToString(), string.Empty);
            b.Set(page, $"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 {helv} 0 R >> >> /Contents {content} 0 R /Annots [{Refs(annots)}] >>");
        }

        b.Set(pages, $"<< /Type /Pages /Kids [{Refs(pageIds)}] /Count {pageIds.Count} >>");
        var acroForm = b.Add($"<< /Fields [{Refs(fields)}] /DR {dr} /DA (/Helv 0 Tf 0 g) {extraAcroForm} >>");
        var catalog = b.Add($"<< /Type /Catalog /Pages {pages} 0 R /AcroForm {acroForm} 0 R {extraCatalog} >>");
        return b.Build(catalog);
    }

    /// <summary>A dynamic XFA form (AcroForm with /XFA, catalog /NeedsRendering true) with one AcroForm field.</summary>
    public static byte[] CreateXfa() =>
        CreateTextPages(new[] { new[] { "xfa" } }, "/NeedsRendering true", "/XFA [(xdp:xdp) 99 0 R]");

    /// <summary>One page of text, no AcroForm.</summary>
    public static byte[] CreateWithoutFields()
    {
        var b = new Builder();
        var helv = b.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var pages = b.Reserve();
        var content = b.AddStream("BT /F1 14 Tf 72 760 Td (Ohne Formularfelder) Tj ET", string.Empty);
        var page = b.Add($"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 {helv} 0 R >> >> /Contents {content} 0 R >>");
        b.Set(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        return b.Build(b.Add($"<< /Type /Catalog /Pages {pages} 0 R >>"));
    }

    private static string Refs(IEnumerable<int> ids) => string.Join(" ", ids.Select(i => $"{i} 0 R"));

    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private static string R(double[] r) => $"[{N(r[0])} {N(r[1])} {N(r[2])} {N(r[3])}]";

    private static string W(double[] r) => N(r[2] - r[0]);

    private static string H(double[] r) => N(r[3] - r[1]);

    private static string FieldAp(double[] r, string value, string dr)
    {
        _ = dr;
        var w = r[2] - r[0];
        var h = r[3] - r[1];
        var text = value.Length == 0 ? string.Empty : $"BT /Helv 10 Tf 0 g 2 {N((h - 7) / 2)} Td ({value}) Tj ET ";
        return $"1 g 0 0 {N(w)} {N(h)} re f 0.5 G 1 w 0.5 0.5 {N(w - 1)} {N(h - 1)} re S /Tx BMC q {text}Q EMC";
    }

    private static string BoxAp(double[] r) => $"1 g 0 0 {N(r[2] - r[0])} {N(r[3] - r[1])} re f 0.5 G 1 w 0.5 0.5 {N(r[2] - r[0] - 1)} {N(r[3] - r[1] - 1)} re S";

    private static string CheckAp(double[] r, string glyph, string dr)
    {
        _ = dr;
        return $"{BoxAp(r)} q BT 0 g /ZaDb 10 Tf 2.5 3 Td ({glyph}) Tj ET Q";
    }

    private static string ButtonAp(double[] r, string dr)
    {
        _ = dr;
        return $"0.85 g 0 0 {N(r[2] - r[0])} {N(r[3] - r[1])} re f 0.3 G 0.5 0.5 {N(r[2] - r[0] - 1)} {N(r[3] - r[1] - 1)} re S BT 0 g /Helv 10 Tf 32 6 Td (OK) Tj ET";
    }

    /// <summary>Minimal object writer with a classic cross-reference table.</summary>
    private sealed class Builder
    {
        private readonly List<byte[]?> _objects = new();

        public int Reserve()
        {
            _objects.Add(null);
            return _objects.Count;
        }

        public int Add(string dict)
        {
            var id = Reserve();
            Set(id, dict);
            return id;
        }

        public void Set(int id, string dict) => _objects[id - 1] = Encoding.Latin1.GetBytes(dict);

        public int AddStream(string content, string dict)
        {
            var data = Encoding.Latin1.GetBytes(content);
            var head = Encoding.Latin1.GetBytes($"<< {dict} /Length {data.Length} >>\nstream\n");
            var tail = Encoding.Latin1.GetBytes("\nendstream");
            var id = Reserve();
            _objects[id - 1] = head.Concat(data).Concat(tail).ToArray();
            return id;
        }

        public byte[] Build(int catalog)
        {
            using var pdf = new MemoryStream();
            void Write(string s) => pdf.Write(Encoding.Latin1.GetBytes(s));
            Write("%PDF-1.7\n%âãÏÓ\n");
            var offsets = new long[_objects.Count];
            for (var i = 0; i < _objects.Count; i++)
            {
                offsets[i] = pdf.Position;
                Write($"{i + 1} 0 obj\n");
                pdf.Write(_objects[i] ?? Encoding.ASCII.GetBytes("null"));
                Write("\nendobj\n");
            }

            var xref = pdf.Position;
            Write($"xref\n0 {_objects.Count + 1}\n0000000000 65535 f \n");
            foreach (var offset in offsets)
            {
                Write(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            }

            Write($"trailer\n<< /Size {_objects.Count + 1} /Root {catalog} 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            return pdf.ToArray();
        }
    }
}

// A writer of .xlsx workbooks: sheets, styles, tables and scatter charts, written straight into the zip as bytes, with no
// library and no spreadsheet program. It knows nothing of instruments; Excel.cs fills it.

using System.Buffers;
using System.IO.Compression;
using System.Text;

namespace AdHocScope.Files;

/// <summary>How a cell looks. Colours: 0xRRGGBB.</summary>
internal readonly record struct Look(
    int Size = 10, bool Bold = false, uint Color = 0x1F2937, uint? Fill = null, string? Format = null,
    string? Align = null, uint? Under = null, int Indent = 0)
{
    public Look() : this(10) { }
}

/// <summary>A line of a chart: its name and the cells of its points, as 'Sheet'!$A$2:$A$9. NameAt: the cell the name is
/// in, where the line is to follow it.</summary>
internal sealed record Trace(string Name, string X, string Y, uint Color, double Width = 1.25, string? NameAt = null);

/// <summary>A scatter chart of lines on a dark screen, over the cells from ( Column, Row ) to ( ToColumn, ToRow ),
/// counted from 0.</summary>
internal sealed record Chart(
    string Title, string XTitle, string YTitle, List<Trace> Traces, int Column, int Row, int ToColumn, int ToRow,
    double? XMin = null, double? XMax = null, bool Legend = true, bool YLabels = true, double? XStep = null, string? XFormat = null);

internal sealed partial class Workbook
{
    public const int Rows = 1_048_576;

    internal sealed partial class Sheet
    {
        public required string Name;
        public bool Grid = true;
        public bool Hidden;
        public int Frozen; // rows at the top that stay
        public uint? Tab;
        public List<(int Column, double Width)> Widths = [];
        public List<string> Merged = [];
        public List<(string Range, string[] Columns, string Style)> Tables = [];
        public List<Chart> Charts = [];
        public Action<Cells> Fill = _ => { }; // the cells, row by row from the top
    }

    readonly List<Sheet> sheets = [];
    readonly List<Look> looks = [new Look()];
    readonly Dictionary<Look, int> known = new() { [new Look()] = 0 };
    public string Title = "";

    public Sheet Add(string name)
    {
        var sheet = new Sheet { Name = name };
        sheets.Add(sheet);
        return sheet;
    }

    /// <summary>The number of a look, for the cells.</summary>
    public int Style(Look look)
    {
        if (known.TryGetValue(look, out var n))
            return n;
        looks.Add(look);
        return known[look] = looks.Count - 1;
    }

    /// <summary>A, B, ... Z, AA: of a column counted from 0.</summary>
    public static string Letters(int column) =>
        column < 26 ? ((char)('A' + column)).ToString() : Letters(column / 26 - 1) + (char)('A' + column % 26);

    public static string Ref(string sheet, int column, int firstRow, int lastRow) =>
        $"'{sheet.Replace("'", "''")}'!${Letters(column)}${firstRow}:${Letters(column)}${lastRow}";

    public static string Escape(string text)
    {
        var made = new StringBuilder(text.Length);
        foreach (var c in text)
            made.Append(c switch
            {
                '&' => "&amp;", '<' => "&lt;", '>' => "&gt;", '"' => "&quot;",
                < ' ' when c is not ('\t' or '\n') => "",
                _ => c.ToString(),
            });
        return made.ToString();
    }

    // ------------------------------------------------------------------------------------------- the cells

    /// <summary>The cells of one sheet, as bytes on their way into the zip.</summary>
    internal sealed class Cells(Stream to) : IDisposable
    {
        readonly byte[] buffer = ArrayPool<byte>.Shared.Rent(1 << 16);
        int filled, column, row;
        bool open;

        /// <summary>The next row; number: from 1; height: in points, 0 - as usual.</summary>
        public void Row(int number, double height = 0)
        {
            if ((number & 4095) == 0)
                Busy.Halt(); // a workbook of millions of rows takes seconds
            Close();
            row = number;
            Raw("<row r=\""u8);
            Number(number);
            if (height > 0)
            {
                Raw("\" customHeight=\"1\" ht=\""u8);
                Number(height);
            }

            Raw("\">"u8);
            open = true;
            column = 0;
        }

        /// <summary>A text; at: the column from 0, -1 - the next one.</summary>
        public void Text(string text, int style = 0, int at = -1)
        {
            Cell(at, style);
            Raw(" t=\"inlineStr\"><is><t xml:space=\"preserve\">"u8);
            Write(Escape(text));
            Raw("</t></is></c>"u8);
        }

        /// <summary>A number; NaN - an empty cell of this look.</summary>
        public void Value(double value, int style = 0, int at = -1)
        {
            Cell(at, style);
            if (!double.IsFinite(value))
            {
                Raw("/>"u8);
                return;
            }

            Raw("><v>"u8);
            Number(value);
            Raw("</v></c>"u8);
        }

        /// <summary>A float as short as it was, not as the double nearest to it.</summary>
        public void Value(float value, int style = 0, int at = -1)
        {
            Cell(at, style);
            if (!float.IsFinite(value))
            {
                Raw("/>"u8);
                return;
            }

            Raw("><v>"u8);
            Room(32);
            value.TryFormat(buffer.AsSpan(filled), out var n, default, System.Globalization.CultureInfo.InvariantCulture);
            filled += n;
            Raw("</v></c>"u8);
        }

        public void Blank(int style, int at = -1)
        {
            Cell(at, style);
            Raw("/>"u8);
        }

        void Cell(int at, int style)
        {
            Raw("<c"u8);
            if (at >= 0 && at != column)
            {
                Raw(" r=\""u8);
                Write(Letters(at));
                // the row number of a reference is the one of the row that is open
                Number(row);
                Raw("\""u8);
                column = at;
            }

            column++;
            if (style != 0)
            {
                Raw(" s=\""u8);
                Number(style);
                Raw("\""u8);
            }
        }

        void Close()
        {
            if (open)
                Raw("</row>"u8);
            open = false;
        }

        void Number(double value)
        {
            Room(32);
            value.TryFormat(buffer.AsSpan(filled), out var n, default, System.Globalization.CultureInfo.InvariantCulture);
            filled += n;
        }

        void Room(int bytes)
        {
            if (filled + bytes <= buffer.Length)
                return;
            to.Write(buffer, 0, filled);
            filled = 0;
        }

        public void Raw(ReadOnlySpan<byte> bytes)
        {
            Room(bytes.Length);
            bytes.CopyTo(buffer.AsSpan(filled));
            filled += bytes.Length;
        }

        public void Write(string text)
        {
            var most = Encoding.UTF8.GetMaxByteCount(text.Length);
            if (most > buffer.Length)
            {
                Room(buffer.Length);
                to.Write(Encoding.UTF8.GetBytes(text));
                return;
            }

            Room(most);
            filled += Encoding.UTF8.GetBytes(text, buffer.AsSpan(filled));
        }

        public void Dispose()
        {
            Close();
            Raw("</sheetData>"u8);
            to.Write(buffer, 0, filled);
            filled = 0;
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    // ------------------------------------------------------------------------------------------- the parts

    const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";
    const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    const string Links = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    const string Package = "http://schemas.openxmlformats.org/package/2006/relationships";
    const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    const string Kind = "application/vnd.openxmlformats-officedocument.";

    public void Save(Stream to)
    {
        using var zip = new ZipArchive(to, ZipArchiveMode.Create, leaveOpen: true);
        void Part(string name, string text)
        {
            using var part = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
            part.Write(Encoding.UTF8.GetBytes(Head + text));
        }

        static string Relations(IEnumerable<(string Type, string Target)> list) =>
            $"<Relationships xmlns=\"{Package}\">" +
            string.Concat(list.Select((r, i) => $"<Relationship Id=\"rId{i + 1}\" Type=\"{Links}/{r.Type}\" Target=\"{r.Target}\"/>")) +
            "</Relationships>";

        var types = new StringBuilder("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                                      "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                                      "<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
        void Type(string name, string type) => types.Append($"<Override PartName=\"/{name}\" ContentType=\"{type}\"/>");

        int tables = 0, drawings = 0, charts = 0;
        for (var n = 0; n < sheets.Count; n++)
        {
            var sheet = sheets[n];
            var links = new List<(string, string)>();
            var drawing = 0;
            if (sheet.Charts.Count > 0)
            {
                drawing = ++drawings;
                links.Add(("drawing", $"../drawings/drawing{drawing}.xml"));
                var anchors = new StringBuilder($"<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\" xmlns:a=\"{Drawing}\">");
                var inside = new List<(string, string)>();
                foreach (var chart in sheet.Charts)
                {
                    var number = ++charts;
                    inside.Add(("chart", $"../charts/chart{number}.xml"));
                    anchors.Append(
                        $"<xdr:twoCellAnchor><xdr:from><xdr:col>{chart.Column}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{chart.Row}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>" +
                        $"<xdr:to><xdr:col>{chart.ToColumn}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{chart.ToRow}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>" +
                        $"<xdr:graphicFrame macro=\"\"><xdr:nvGraphicFramePr><xdr:cNvPr id=\"{inside.Count + 1}\" name=\"Chart {inside.Count}\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>" +
                        "<xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></xdr:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\">" +
                        $"<c:chart xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:r=\"{Links}\" r:id=\"rId{inside.Count}\"/>" +
                        "</a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor>");
                    Part($"xl/charts/chart{number}.xml", Drawn(chart));
                    Type($"xl/charts/chart{number}.xml", Kind + "drawingml.chart+xml");
                }

                Part($"xl/drawings/drawing{drawing}.xml", anchors.Append("</xdr:wsDr>").ToString());
                Part($"xl/drawings/_rels/drawing{drawing}.xml.rels", Relations(inside));
                Type($"xl/drawings/drawing{drawing}.xml", Kind + "drawing+xml");
            }

            var parts = new List<int>();
            foreach (var (range, columns, style) in sheet.Tables)
            {
                var number = ++tables;
                links.Add(("table", $"../tables/table{number}.xml"));
                parts.Add(links.Count);
                Part($"xl/tables/table{number}.xml",
                    $"<table xmlns=\"{Main}\" id=\"{number}\" name=\"Table{number}\" displayName=\"Table{number}\" ref=\"{range}\" totalsRowShown=\"0\">" +
                    $"<autoFilter ref=\"{range}\"/><tableColumns count=\"{columns.Length}\">" +
                    string.Concat(columns.Select((c, i) => $"<tableColumn id=\"{i + 1}\" name=\"{Escape(c)}\"/>")) +
                    $"</tableColumns><tableStyleInfo name=\"{style}\" showRowStripes=\"1\"/></table>");
                Type($"xl/tables/table{number}.xml", Kind + "spreadsheetml.table+xml");
            }

            Fetching(n, ref tables, links, parts, Part, Type, zip);

            // the sheet itself, last: its cells stream
            using (var part = zip.CreateEntry($"xl/worksheets/sheet{n + 1}.xml", CompressionLevel.Fastest).Open())
            {
                var start = new StringBuilder($"{Head}<worksheet xmlns=\"{Main}\" xmlns:r=\"{Links}\"><sheetPr>");
                if (sheet.Tab is { } tab)
                    start.Append($"<tabColor rgb=\"FF{tab:X6}\"/>");
                start.Append("<pageSetUpPr fitToPage=\"1\"/></sheetPr><sheetViews><sheetView workbookViewId=\"0\"");
                if (!sheet.Grid)
                    start.Append(" showGridLines=\"0\"");
                start.Append('>');
                if (sheet.Frozen > 0)
                    start.Append($"<pane ySplit=\"{sheet.Frozen}\" topLeftCell=\"A{sheet.Frozen + 1}\" activePane=\"bottomLeft\" state=\"frozen\"/>");
                start.Append("</sheetView></sheetViews><sheetFormatPr defaultRowHeight=\"15\"/>");
                if (sheet.Widths.Count > 0)
                    start.Append("<cols>").AppendJoin("", sheet.Widths.Select(w =>
                        FormattableString.Invariant($"<col min=\"{w.Column + 1}\" max=\"{w.Column + 1}\" width=\"{w.Width}\" customWidth=\"1\"/>"))).Append("</cols>");
                start.Append("<sheetData>");
                part.Write(Encoding.UTF8.GetBytes(start.ToString()));
                using (var cells = new Cells(part))
                    sheet.Fill(cells);
                var end = new StringBuilder();
                if (sheet.Merged.Count > 0)
                    end.Append($"<mergeCells count=\"{sheet.Merged.Count}\">").AppendJoin("", sheet.Merged.Select(m => $"<mergeCell ref=\"{m}\"/>")).Append("</mergeCells>");
                end.Append("<pageMargins left=\"0.4\" right=\"0.4\" top=\"0.5\" bottom=\"0.5\" header=\"0.2\" footer=\"0.2\"/>" +
                           "<pageSetup paperSize=\"9\" orientation=\"landscape\" fitToHeight=\"0\"/>");
                if (drawing > 0)
                    end.Append("<drawing r:id=\"rId1\"/>");
                if (parts.Count > 0)
                    end.Append($"<tableParts count=\"{parts.Count}\">").AppendJoin("", parts.Select(id => $"<tablePart r:id=\"rId{id}\"/>")).Append("</tableParts>");
                part.Write(Encoding.UTF8.GetBytes(end.Append("</worksheet>").ToString()));
            }

            Type($"xl/worksheets/sheet{n + 1}.xml", Kind + "spreadsheetml.worksheet+xml");
            if (links.Count > 0)
                Part($"xl/worksheets/_rels/sheet{n + 1}.xml.rels", Relations(links));
        }

        Part("xl/styles.xml", Styles());
        Type("xl/styles.xml", Kind + "spreadsheetml.styles+xml");
        Part("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Links}\"><bookViews><workbookView/></bookViews><sheets>" +
                                string.Concat(sheets.Select((s, i) =>
                                    $"<sheet name=\"{Escape(s.Name)}\" sheetId=\"{i + 1}\"{(s.Hidden ? " state=\"hidden\"" : "")} r:id=\"rId{i + 1}\"/>")) +
                                "</sheets>" + Named() + "</workbook>");
        Type("xl/workbook.xml", Kind + "spreadsheetml.sheet.main+xml");
        Part("xl/_rels/workbook.xml.rels", Relations(sheets.Select((_, i) => ("worksheet", $"worksheets/sheet{i + 1}.xml")).Append(("styles", "styles.xml")).Concat(Fed())));
        Mashup(Part, Type, zip);
        Part("docProps/core.xml", "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">" +
                                  $"<dc:title>{Escape(Title)}</dc:title><dc:creator>AdHocScope</dc:creator></cp:coreProperties>");
        Type("docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml");
        Part("_rels/.rels", $"<Relationships xmlns=\"{Package}\"><Relationship Id=\"rId1\" Type=\"{Links}/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                            $"<Relationship Id=\"rId2\" Type=\"{Package}/metadata/core-properties\" Target=\"docProps/core.xml\"/></Relationships>");
        Part("[Content_Types].xml", types.Append("</Types>").ToString());
    }

    string Styles()
    {
        var formats = looks.Where(l => l.Format != null).Select(l => l.Format!).Distinct().ToList();
        var fills = looks.Where(l => l.Fill != null).Select(l => l.Fill!.Value).Distinct().ToList();
        var lines = looks.Where(l => l.Under != null).Select(l => l.Under!.Value).Distinct().ToList();
        var fonts = looks.Select(l => (l.Size, l.Bold, l.Color)).Distinct().ToList();

        var made = new StringBuilder($"<styleSheet xmlns=\"{Main}\">");
        made.Append($"<numFmts count=\"{formats.Count}\">")
            .AppendJoin("", formats.Select((f, i) => $"<numFmt numFmtId=\"{164 + i}\" formatCode=\"{Escape(f)}\"/>")).Append("</numFmts>");
        made.Append($"<fonts count=\"{fonts.Count}\">").AppendJoin("", fonts.Select(f =>
            $"<font>{(f.Bold ? "<b/>" : "")}<sz val=\"{f.Size}\"/><color rgb=\"FF{f.Color:X6}\"/><name val=\"Segoe UI\"/><family val=\"2\"/></font>")).Append("</fonts>");
        made.Append($"<fills count=\"{fills.Count + 2}\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>")
            .AppendJoin("", fills.Select(f => $"<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF{f:X6}\"/></patternFill></fill>")).Append("</fills>");
        made.Append($"<borders count=\"{lines.Count + 1}\"><border/>")
            .AppendJoin("", lines.Select(c => $"<border><bottom style=\"medium\"><color rgb=\"FF{c:X6}\"/></bottom></border>")).Append("</borders>");
        made.Append("<cellStyleXfs count=\"1\"><xf/></cellStyleXfs>");
        made.Append($"<cellXfs count=\"{looks.Count}\">");
        foreach (var l in looks)
        {
            var format = l.Format == null ? 0 : 164 + formats.IndexOf(l.Format);
            var fill = l.Fill is { } f ? 2 + fills.IndexOf(f) : 0;
            var border = l.Under is { } u ? 1 + lines.IndexOf(u) : 0;
            made.Append($"<xf numFmtId=\"{format}\" fontId=\"{fonts.IndexOf((l.Size, l.Bold, l.Color))}\" fillId=\"{fill}\" borderId=\"{border}\" xfId=\"0\"" +
                        " applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\">" +
                        $"<alignment vertical=\"center\"{(l.Align != null ? $" horizontal=\"{l.Align}\"" : "")}{(l.Indent > 0 ? $" indent=\"{l.Indent}\"" : "")}/></xf>");
        }

        return made.Append("</cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>").Append(Differential()).Append("</styleSheet>").ToString();
    }

    // ------------------------------------------------------------------------------------------- the charts

    static string Solid(uint color) => $"<a:solidFill><a:srgbClr val=\"{color:X6}\"/></a:solidFill>";

    static string TextOf(int size, uint color, bool bold = false) =>
        $"<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"{size * 100}\" b=\"{(bold ? 1 : 0)}\">{Solid(color)}<a:latin typeface=\"Segoe UI\"/></a:defRPr></a:pPr><a:endParaRPr lang=\"en-US\"/></a:p></c:txPr>";

    static string Caption(string text, int size, uint color) =>
        $"<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"{size * 100}\" b=\"1\">{Solid(color)}</a:defRPr></a:pPr>" +
        $"<a:r><a:rPr lang=\"en-US\" sz=\"{size * 100}\" b=\"1\">{Solid(color)}<a:latin typeface=\"Segoe UI\"/></a:rPr><a:t>{Escape(text)}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title>";

    const uint Screen = 0x0B1220, Graticule = 0x243049, Legend = 0xCBD5E1, Soft = 0x8494AD;

    static string Axis(int id, int other, string position, string title, double? min, double? max, bool labels, bool grid, double? step = null, string? format = null) =>
        $"<c:valAx><c:axId val=\"{id}\"/><c:scaling><c:orientation val=\"minMax\"/>" +
        (max is { } h ? FormattableString.Invariant($"<c:max val=\"{h}\"/>") : "") +
        (min is { } l ? FormattableString.Invariant($"<c:min val=\"{l}\"/>") : "") +
        $"</c:scaling><c:delete val=\"0\"/><c:axPos val=\"{position}\"/>" +
        (grid ? $"<c:majorGridlines><c:spPr><a:ln w=\"6350\">{Solid(Graticule)}</a:ln></c:spPr></c:majorGridlines>" : "") +
        (title.Length > 0 ? Caption(title, 9, Soft) : "") +
        $"<c:numFmt formatCode=\"{Escape(format ?? "General")}\" sourceLinked=\"0\"/><c:majorTickMark val=\"none\"/><c:minorTickMark val=\"none\"/>" +
        $"<c:tickLblPos val=\"{(labels ? "low" : "none")}\"/><c:spPr><a:ln w=\"9525\">{Solid(Graticule)}</a:ln></c:spPr>" +
        TextOf(9, Soft) + $"<c:crossAx val=\"{other}\"/><c:crosses val=\"autoZero\"/><c:crossBetween val=\"midCat\"/>" +
        (step is { } u ? FormattableString.Invariant($"<c:majorUnit val=\"{u}\"/>") : "") + "</c:valAx>";

    static string Drawn(Chart chart)
    {
        var made = new StringBuilder($"<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"{Drawing}\" xmlns:r=\"{Links}\">" +
                                     "<c:roundedCorners val=\"0\"/><c:chart>");
        made.Append(Caption(chart.Title, 12, 0xF1F5F9)).Append("<c:autoTitleDeleted val=\"0\"/><c:plotArea><c:layout/>" +
                                                               "<c:scatterChart><c:scatterStyle val=\"lineMarker\"/><c:varyColors val=\"0\"/>");
        for (var i = 0; i < chart.Traces.Count; i++)
        {
            var t = chart.Traces[i];
            var named = t.NameAt is { } cell ? $"<c:strRef><c:f>{Escape(cell)}</c:f></c:strRef>" : $"<c:v>{Escape(t.Name)}</c:v>";
            made.Append($"<c:ser><c:idx val=\"{i}\"/><c:order val=\"{i}\"/><c:tx>{named}</c:tx>" +
                        $"<c:spPr><a:ln w=\"{(int)(t.Width * 12700)}\" cap=\"rnd\">{Solid(t.Color)}<a:round/></a:ln></c:spPr><c:marker><c:symbol val=\"none\"/></c:marker>" +
                        $"<c:xVal><c:numRef><c:f>{Escape(t.X)}</c:f></c:numRef></c:xVal><c:yVal><c:numRef><c:f>{Escape(t.Y)}</c:f></c:numRef></c:yVal><c:smooth val=\"0\"/></c:ser>");
        }

        made.Append("<c:axId val=\"1\"/><c:axId val=\"2\"/></c:scatterChart>")
            .Append(Axis(1, 2, "b", chart.XTitle, chart.XMin, chart.XMax, true, true, chart.XStep, chart.XFormat))
            .Append(Axis(2, 1, "l", chart.YTitle, null, null, chart.YLabels, true))
            .Append($"<c:spPr>{Solid(Screen)}<a:ln w=\"9525\">{Solid(Graticule)}</a:ln></c:spPr></c:plotArea>");
        if (chart.Legend)
            made.Append("<c:legend><c:legendPos val=\"t\"/><c:overlay val=\"0\"/>").Append(TextOf(9, Legend)).Append("</c:legend>");
        made.Append("<c:plotVisOnly val=\"0\"/><c:dispBlanksAs val=\"gap\"/></c:chart>" +
                    $"<c:spPr>{Solid(Screen)}<a:ln><a:noFill/></a:ln></c:spPr></c:chartSpace>");
        return made.ToString();
    }
}

// Tables of a workbook that Power Query fills, by itself and again every few minutes: the query inside the file ( the
// DataMashup part, [MS-QDEFF] ), a connection to it and a query table. The cells hold what was there as the file was
// made, so it reads before the first refresh.

using System.IO.Compression;
using System.Text;

namespace AdHocScope.Files;

internal sealed partial class Workbook
{
    /// <summary>A table a query fills. Name: of the query and of the table. Formula: in the language of Power Query.
    /// At ( Column counted from 0, the row of its headings from 1 ). Count: the rows under them, a table with none has one empty. Every: minutes.
    /// Formats: the number format of each column, null - none; the rows a refresh adds are written by it too.</summary>
    internal sealed record Fetched(string Name, string Formula, int Column, int Row, string[] Columns, int Count, string Style, bool Filter, int Every, string?[]? Formats = null);

    internal sealed partial class Sheet
    {
        public List<Fetched> Queries = [];
    }

    // the queries of the workbook in the order of their connections, and the sheet of each, from 0
    readonly List<(Fetched Of, int Sheet)> queried = [];

    // the number formats of the columns of the query tables, in the order of their dxf
    readonly List<string> columnFormats = [];

    string Formatted(string? format)
    {
        if (format == null)
            return "";
        var at = columnFormats.IndexOf(format);
        if (at < 0)
        {
            at = columnFormats.Count;
            columnFormats.Add(format);
        }

        return $" dataDxfId=\"{at}\"";
    }

    /// <summary>The differential formats of the styles part.</summary>
    string Differential() => columnFormats.Count == 0 ? "" : $"<dxfs count=\"{columnFormats.Count}\">" +
        string.Concat(columnFormats.Select((f, i) => $"<dxf><numFmt numFmtId=\"{1000 + i}\" formatCode=\"{Escape(f)}\"/></dxf>")) + "</dxfs>";

    static string Range(Fetched q) => $"{Letters(q.Column)}{q.Row}:{Letters(q.Column + q.Columns.Length - 1)}{q.Row + Math.Max(1, q.Count)}";

    /// <summary>The table and the query table of every query of a sheet.</summary>
    void Fetching(int at, ref int tables, List<(string, string)> links, List<int> parts, Action<string, string> part, Action<string, string> type, ZipArchive zip)
    {
        foreach (var q in sheets[at].Queries)
        {
            queried.Add((q, at));
            var id = queried.Count;
            var number = ++tables;
            links.Add(("table", $"../tables/table{number}.xml"));
            parts.Add(links.Count);
            var range = Range(q);
            part($"xl/tables/table{number}.xml",
                $"<table xmlns=\"{Main}\" id=\"{number}\" name=\"{q.Name}\" displayName=\"{q.Name}\" ref=\"{range}\" tableType=\"queryTable\"" +
                " totalsRowShown=\"0\">" +
                (q.Filter ? $"<autoFilter ref=\"{range}\"/>" : "") +
                $"<tableColumns count=\"{q.Columns.Length}\">" +
                string.Concat(q.Columns.Select((c, i) => $"<tableColumn id=\"{i + 1}\" uniqueName=\"{i + 1}\" name=\"{Escape(c)}\" queryTableFieldId=\"{i + 1}\"{Formatted(q.Formats?[i])}/>")) +
                $"</tableColumns><tableStyleInfo name=\"{q.Style}\" showRowStripes=\"{(q.Filter ? 1 : 0)}\"/></table>");
            type($"xl/tables/table{number}.xml", Kind + "spreadsheetml.table+xml");
            part($"xl/tables/_rels/table{number}.xml.rels",
                $"<Relationships xmlns=\"{Package}\"><Relationship Id=\"rId1\" Type=\"{Links}/queryTable\" Target=\"../queryTables/queryTable{id}.xml\"/></Relationships>");
            // the widths and the looks stay the workbook's own at a refresh
            part($"xl/queryTables/queryTable{id}.xml",
                $"<queryTable xmlns=\"{Main}\" name=\"ExternalData_{id}\" connectionId=\"{id}\" adjustColumnWidth=\"0\" refreshOnLoad=\"1\" autoFormatId=\"16\" " +
                "applyNumberFormats=\"0\" applyBorderFormats=\"0\" applyFontFormats=\"0\" applyPatternFormats=\"0\" applyAlignmentFormats=\"0\" applyWidthHeightFormats=\"0\">" +
                $"<queryTableRefresh nextId=\"{q.Columns.Length + 1}\"><queryTableFields count=\"{q.Columns.Length}\">" +
                string.Concat(q.Columns.Select((c, i) => $"<queryTableField id=\"{i + 1}\" name=\"{Escape(c)}\" tableColumnId=\"{i + 1}\"/>")) +
                "</queryTableFields></queryTableRefresh></queryTable>");
            type($"xl/queryTables/queryTable{id}.xml", Kind + "spreadsheetml.queryTable+xml");
        }
    }

    /// <summary>The names Excel keeps the places of its query tables by.</summary>
    string Named() => queried.Count == 0 ? "" : "<definedNames>" + string.Concat(queried.Select((q, i) =>
    {
        var at = $"${Letters(q.Of.Column)}${q.Of.Row}:${Letters(q.Of.Column + q.Of.Columns.Length - 1)}${q.Of.Row + Math.Max(1, q.Of.Count)}";
        return $"<definedName name=\"ExternalData_{i + 1}\" localSheetId=\"{q.Sheet}\" hidden=\"1\">{Escape($"'{sheets[q.Sheet].Name}'!{at}")}</definedName>";
    })) + "</definedNames>";

    /// <summary>What the workbook itself refers to for its queries.</summary>
    IEnumerable<(string, string)> Fed() => queried.Count == 0 ? [] : [("connections", "connections.xml"), ("customXml", "../customXml/item1.xml")];

    /// <summary>The connections, and the queries themselves.</summary>
    void Mashup(Action<string, string> part, Action<string, string> type, ZipArchive zip)
    {
        if (queried.Count == 0)
            return;
        part("xl/connections.xml", $"<connections xmlns=\"{Main}\">" + string.Concat(queried.Select((q, i) =>
            $"<connection id=\"{i + 1}\" keepAlive=\"1\" name=\"Query - {q.Of.Name}\" description=\"Connection to the '{q.Of.Name}' query in the workbook.\" " +
            $"type=\"5\" refreshedVersion=\"8\" interval=\"{q.Of.Every}\" background=\"1\" refreshOnLoad=\"1\" saveData=\"1\">" +
            $"<dbPr connection=\"Provider=Microsoft.Mashup.OleDb.1;Data Source=$Workbook$;Location={q.Of.Name};Extended Properties=&quot;&quot;\" " +
            $"command=\"SELECT * FROM [{q.Of.Name}]\"/></connection>")) + "</connections>");
        type("xl/connections.xml", Kind + "spreadsheetml.connections+xml");

        part("customXml/itemProps1.xml",
            "<ds:datastoreItem ds:itemID=\"{6E0B8F4A-1C2D-4B7E-9A53-2D8C7F1E40B9}\" xmlns:ds=\"http://schemas.openxmlformats.org/officeDocument/2006/customXml\">" +
            "<ds:schemaRefs><ds:schemaRef ds:uri=\"http://schemas.microsoft.com/DataMashup\"/></ds:schemaRefs></ds:datastoreItem>");
        type("customXml/itemProps1.xml", Kind + "customXmlProperties+xml");
        part("customXml/_rels/item1.xml.rels",
            $"<Relationships xmlns=\"{Package}\"><Relationship Id=\"rId1\" Type=\"{Links}/customXmlProps\" Target=\"itemProps1.xml\"/></Relationships>");

        // the DataMashup item: XML in UTF-16, as Excel writes it, around the stream of [MS-QDEFF] in base64
        var text = "<?xml version=\"1.0\" encoding=\"utf-16\"?><DataMashup xmlns=\"http://schemas.microsoft.com/DataMashup\">" +
                   Convert.ToBase64String(Queries()) + "</DataMashup>";
        using var item = zip.CreateEntry("customXml/item1.xml", CompressionLevel.Fastest).Open();
        item.Write(Encoding.Unicode.GetPreamble());
        item.Write(Encoding.Unicode.GetBytes(text));
    }

    /// <summary>The stream of [MS-QDEFF]: version 0; then, each behind its length: the package of the formulas, the
    /// permissions, the metadata, the permission bindings ( none: the permissions are the ones Excel begins with ).</summary>
    byte[] Queries()
    {
        const string xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";
        const string schemas = "xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"";

        var package = new MemoryStream();
        using (var zip = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Put(string name, string content)
            {
                using var part = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                part.Write(Encoding.UTF8.GetBytes(content));
            }

            Put("Config/Package.xml", $"{xml}<Package {schemas}>" +
                                      "<Version>2.72.0.0</Version><MinVersion>2.21.0.0</MinVersion><Culture>en-US</Culture></Package>");
            Put("[Content_Types].xml", $"{xml}<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                                       "<Default Extension=\"xml\" ContentType=\"text/xml\" /><Default Extension=\"m\" ContentType=\"application/x-ms-m\" /></Types>");
            var section = new StringBuilder("section Section1;\n");
            foreach (var (q, _) in queried)
                section.Append($"\nshared {q.Name} = {q.Formula.TrimEnd()};\n");
            Put("Formulas/Section1.m", section.ToString());
        }

        // these two XML begin with the byte order mark, as Excel's own do
        static byte[] Marked(string text) => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)];
        var permissions = Marked($"{xml}<PermissionList {schemas}><CanEvaluateFuturePackages>false</CanEvaluateFuturePackages>" +
                                 "<FirewallEnabled>true</FirewallEnabled></PermissionList>");

        var items = new StringBuilder($"{xml}<LocalPackageMetadataFile {schemas}><Items>" +
                                      "<Item><ItemLocation><ItemType>AllFormulas</ItemType><ItemPath /></ItemLocation><StableEntries /></Item>");
        foreach (var (q, _) in queried)
            items.Append($"<Item><ItemLocation><ItemType>Formula</ItemType><ItemPath>Section1/{q.Name}</ItemPath></ItemLocation><StableEntries>" +
                         "<Entry Type=\"IsPrivate\" Value=\"l0\" /><Entry Type=\"FillEnabled\" Value=\"l1\" /><Entry Type=\"FillObjectType\" Value=\"sTable\" />" +
                         $"<Entry Type=\"FillTarget\" Value=\"s{q.Name}\" /><Entry Type=\"ResultType\" Value=\"sTable\" />" +
                         "<Entry Type=\"NameUpdatedAfterFill\" Value=\"l0\" /></StableEntries></Item>");
        var metadata = Marked(items.Append("</Items></LocalPackageMetadataFile>").ToString());

        var made = new MemoryStream();
        var output = new BinaryWriter(made); // little endian
        output.Write(0);
        output.Write((int)package.Length);
        output.Write(package.ToArray());
        output.Write(permissions.Length);
        output.Write(permissions);
        // the metadata: version 0, the XML behind its length, then its binary content - an empty zip
        ReadOnlySpan<byte> empty = [0x50, 0x4B, 5, 6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        output.Write(4 + 4 + metadata.Length + 4 + empty.Length);
        output.Write(0);
        output.Write(metadata.Length);
        output.Write(metadata);
        output.Write(empty.Length);
        output.Write(empty);
        output.Write(0);
        return made.ToArray();
    }
}

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace UhbTool.Core;

/// <summary>Writes a plain .xlsx file with a coloured header, filters and a frozen first row.</summary>
public static class Workbook
{
    private const string XmlHead = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";
    private const string SheetSpace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string PackageSpace = "http://schemas.openxmlformats.org/package/2006";
    private const string LinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PartType = "application/vnd.openxmlformats-officedocument.spreadsheetml";

    public static void Save(string path, IReadOnlyList<Sheet> sheets, bool rightToLeft)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        using (var zip = new ZipArchive(File.Create(temp), ZipArchiveMode.Create))
        {
            void Add(string name, string content)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(XmlHead + content);
            }

            Add("[Content_Types].xml", ContentTypes(sheets.Count));
            Add("_rels/.rels", Links([("officeDocument", "xl/workbook.xml")]));
            Add("xl/_rels/workbook.xml.rels", Links(
                [.. sheets.Select((_, i) => ("worksheet", $"worksheets/sheet{i + 1}.xml")), ("styles", "styles.xml")]));
            Add("xl/workbook.xml", SheetList(sheets));
            Add("xl/styles.xml", Styles(rightToLeft ? "right" : "left"));
            foreach (var (index, sheet) in sheets.Index())
                Add($"xl/worksheets/sheet{index + 1}.xml", SheetContent(sheet, rightToLeft, isSelected: index == 0));
        }
        File.Move(temp, path, overwrite: true);
    }

    private static string ContentTypes(int sheetCount)
    {
        var sheets = Enumerable.Range(1, sheetCount)
            .Select(n => $"<Override PartName=\"/xl/worksheets/sheet{n}.xml\" ContentType=\"{PartType}.worksheet+xml\"/>");
        return $"""
            <Types xmlns="{PackageSpace}/content-types">
            <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
            <Default Extension="xml" ContentType="application/xml"/>
            <Override PartName="/xl/workbook.xml" ContentType="{PartType}.sheet.main+xml"/>
            <Override PartName="/xl/styles.xml" ContentType="{PartType}.styles+xml"/>
            {string.Concat(sheets)}
            </Types>
            """;
    }

    /// <summary>Links are numbered rId1, rId2 and so on, in the order given.</summary>
    private static string Links(IEnumerable<(string Type, string Target)> links)
    {
        var items = links.Select((link, i) => $"<Relationship Id=\"rId{i + 1}\" Type=\"{LinkType}/{link.Type}\" Target=\"{link.Target}\"/>");
        return $"<Relationships xmlns=\"{PackageSpace}/relationships\">{string.Concat(items)}</Relationships>";
    }

    private static string SheetList(IReadOnlyList<Sheet> sheets)
    {
        var items = sheets.Select((sheet, i) => $"<sheet name=\"{Escape(sheet.Name)}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>");
        return $"<workbook xmlns=\"{SheetSpace}\" xmlns:r=\"{LinkType}\"><sheets>{string.Concat(items)}</sheets></workbook>";
    }

    /// <param name="side">One side for every cell; otherwise Excel puts Latin text at the far edge of an Arabic column.</param>
    private static string Styles(string side) => $"""
        <styleSheet xmlns="{SheetSpace}">
        <numFmts count="1"><numFmt numFmtId="164" formatCode="yyyy\-mm\-dd\ hh:mm"/></numFmts>
        <fonts count="4">
        <font><sz val="11"/><name val="Segoe UI"/></font>
        <font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Segoe UI"/></font>
        <font><b/><sz val="11"/><color rgb="FF2E6B3F"/><name val="Segoe UI"/></font>
        <font><b/><sz val="11"/><color rgb="FFB3261E"/><name val="Segoe UI"/></font>
        </fonts>
        <fills count="3">
        <fill><patternFill patternType="none"/></fill>
        <fill><patternFill patternType="gray125"/></fill>
        <fill><patternFill patternType="solid"><fgColor rgb="FF8C321E"/></patternFill></fill>
        </fills>
        <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
        <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
        <cellXfs count="5">
        {CellFormat(side, "top", wrap: true)}
        {CellFormat(side, "center", font: 1, fill: 2)}
        {CellFormat(side, "top", number: 164)}
        {CellFormat(side, "top", font: 2)}
        {CellFormat(side, "top", font: 3)}
        </cellXfs>
        </styleSheet>
        """;

    private static string CellFormat(string side, string vertical, int number = 0, int font = 0, int fill = 0, bool wrap = false) =>
        $"<xf numFmtId=\"{number}\" fontId=\"{font}\" fillId=\"{fill}\" borderId=\"0\" xfId=\"0\" "
        + "applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyAlignment=\"1\">"
        + $"<alignment horizontal=\"{side}\" vertical=\"{vertical}\"{(wrap ? " wrapText=\"1\"" : "")}/></xf>";

    private static string SheetContent(Sheet sheet, bool rightToLeft, bool isSelected)
    {
        var view = (rightToLeft ? " rightToLeft=\"1\"" : "") + (isSelected ? " tabSelected=\"1\"" : "");
        var xml = new StringBuilder($"""
            <worksheet xmlns="{SheetSpace}">
            <sheetViews><sheetView{view} workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>
            <cols>
            """);
        foreach (var (index, column) in sheet.Columns.Index())
            xml.Append($"<col min=\"{index + 1}\" max=\"{index + 1}\" width=\"{column.Width}\" customWidth=\"1\"/>");

        xml.Append("</cols><sheetData>");
        AppendRow(xml, 1, sheet.Columns.Select(c => new Cell(c.Title, CellStyle.Header)));
        foreach (var (index, row) in sheet.Rows.Index()) AppendRow(xml, index + 2, row);

        var lastCell = $"{Letter(sheet.Columns.Count - 1)}{sheet.Rows.Count + 1}";
        return xml.Append($"</sheetData><autoFilter ref=\"A1:{lastCell}\"/></worksheet>").ToString();
    }

    private static void AppendRow(StringBuilder xml, int number, IEnumerable<Cell> cells)
    {
        xml.Append($"<row r=\"{number}\">");
        foreach (var (index, cell) in cells.Index())
        {
            var start = $"<c r=\"{Letter(index)}{number}\" s=\"{(int)cell.Style}\"";
            xml.Append(cell.Value switch
            {
                string text => $"{start} t=\"inlineStr\"><is><t xml:space=\"preserve\">{Escape(text)}</t></is></c>",
                DateTime date => $"{start}><v>{date.ToOADate().ToString("R", CultureInfo.InvariantCulture)}</v></c>",
                var value => $"{start}><v>{Convert.ToString(value, CultureInfo.InvariantCulture)}</v></c>",
            });
        }
        xml.Append("</row>");
    }

    /// <summary>The column's letter. 26 columns are plenty here.</summary>
    private static char Letter(int column) => (char)('A' + column);

    private static string Escape(string text) => new string(text.Where(XmlConvert.IsXmlChar).ToArray())
        .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}

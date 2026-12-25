using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace UhbTool.Core;

/// <summary>The numbers are positions in the cell formats of the style sheet below.</summary>
public enum CellStyle { Normal = 0, Header = 1, Date = 2, Good = 3, Bad = 4 }

/// <param name="Value">Text, a number or a date.</param>
public sealed record Cell(object Value, CellStyle Style = CellStyle.Normal)
{
    // The style is given so that this does not pick the record's copy constructor, which would convert again without end.
    public static implicit operator Cell(string value) => new(value, CellStyle.Normal);
    public static implicit operator Cell(int value) => new(value, CellStyle.Normal);
    public static implicit operator Cell(double value) => new(value, CellStyle.Normal);
    public static implicit operator Cell(DateTime value) => new(value, CellStyle.Date);
}

public sealed record Sheet(string Name, IReadOnlyList<(string Title, int Width)> Columns, IReadOnlyList<IReadOnlyList<Cell>> Rows);

/// <summary>Writes a plain .xlsx file with a coloured header, filters and a frozen first row.</summary>
public static class Workbook
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";
    private const string Office = "application/vnd.openxmlformats-officedocument.spreadsheetml.";

    // One side for every cell; otherwise Excel puts Latin text at the far edge of an Arabic column.
    private static string Styles(string side) => Head + $"""
        <styleSheet xmlns="{Main}">
        <numFmts count="1"><numFmt numFmtId="164" formatCode="yyyy\-mm\-dd\ hh:mm"/></numFmts>
        <fonts count="4"><font><sz val="11"/><name val="Segoe UI"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Segoe UI"/></font><font><b/><sz val="11"/><color rgb="FF2E6B3F"/><name val="Segoe UI"/></font><font><b/><sz val="11"/><color rgb="FFB3261E"/><name val="Segoe UI"/></font></fonts>
        <fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF8C321E"/></patternFill></fill></fills>
        <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
        <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
        <cellXfs count="5">
        <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment horizontal="{side}" vertical="top" wrapText="1"/></xf>
        <xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1" applyAlignment="1"><alignment horizontal="{side}" vertical="center"/></xf>
        <xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyAlignment="1"><alignment horizontal="{side}" vertical="top"/></xf>
        <xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment horizontal="{side}" vertical="top"/></xf>
        <xf numFmtId="0" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment horizontal="{side}" vertical="top"/></xf>
        </cellXfs>
        </styleSheet>
        """;

    public static void Save(string path, IReadOnlyList<Sheet> sheets, bool rightToLeft)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        using (var zip = new ZipArchive(File.Create(temp), ZipArchiveMode.Create))
        {
            void Add(string name, string content) { using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); w.Write(content); }
            var numbers = Enumerable.Range(1, sheets.Count).ToList();

            Add("[Content_Types].xml", Head + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>"
                + $"<Override PartName=\"/xl/workbook.xml\" ContentType=\"{Office}sheet.main+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"{Office}styles+xml\"/>"
                + string.Concat(numbers.Select(n => $"<Override PartName=\"/xl/worksheets/sheet{n}.xml\" ContentType=\"{Office}worksheet+xml\"/>")) + "</Types>");
            Add("_rels/.rels", Relationships($"<Relationship Id=\"rId1\" Type=\"{Rel}/officeDocument\" Target=\"xl/workbook.xml\"/>"));
            Add("xl/_rels/workbook.xml.rels", Relationships(string.Concat(numbers.Select(n => $"<Relationship Id=\"rId{n}\" Type=\"{Rel}/worksheet\" Target=\"worksheets/sheet{n}.xml\"/>"))
                + $"<Relationship Id=\"rId{sheets.Count + 1}\" Type=\"{Rel}/styles\" Target=\"styles.xml\"/>"));
            Add("xl/workbook.xml", Head + $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Rel}\"><sheets>" + string.Concat(numbers.Select(n => $"<sheet name=\"{Escape(sheets[n - 1].Name)}\" sheetId=\"{n}\" r:id=\"rId{n}\"/>")) + "</sheets></workbook>");
            Add("xl/styles.xml", Styles(rightToLeft ? "right" : "left"));
            foreach (var n in numbers) Add($"xl/worksheets/sheet{n}.xml", SheetXml(sheets[n - 1], rightToLeft, first: n == 1));
        }
        File.Move(temp, path, overwrite: true);
    }

    private static string Relationships(string content) => Head + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" + content + "</Relationships>";

    private static string SheetXml(Sheet sheet, bool rightToLeft, bool first)
    {
        var xml = new StringBuilder(Head).Append($"<worksheet xmlns=\"{Main}\"><sheetViews><sheetView{(rightToLeft ? " rightToLeft=\"1\"" : "")}{(first ? " tabSelected=\"1\"" : "")} workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews><cols>");
        for (var c = 0; c < sheet.Columns.Count; c++) xml.Append($"<col min=\"{c + 1}\" max=\"{c + 1}\" width=\"{sheet.Columns[c].Width}\" customWidth=\"1\"/>");
        xml.Append("</cols><sheetData>");
        AppendRow(xml, 1, sheet.Columns.Select(c => new Cell(c.Title, CellStyle.Header)));
        for (var r = 0; r < sheet.Rows.Count; r++) AppendRow(xml, r + 2, sheet.Rows[r]);
        return xml.Append($"</sheetData><autoFilter ref=\"A1:{Column(sheet.Columns.Count - 1)}{sheet.Rows.Count + 1}\"/></worksheet>").ToString();
    }

    private static void AppendRow(StringBuilder xml, int number, IEnumerable<Cell> cells)
    {
        xml.Append($"<row r=\"{number}\">");
        foreach (var (index, cell) in cells.Index())
        {
            var start = $"<c r=\"{Column(index)}{number}\" s=\"{(int)cell.Style}\"";
            xml.Append(cell.Value switch
            {
                string text => $"{start} t=\"inlineStr\"><is><t xml:space=\"preserve\">{Escape(text)}</t></is></c>",
                DateTime date => $"{start}><v>{date.ToOADate().ToString("R", CultureInfo.InvariantCulture)}</v></c>",
                _ => $"{start}><v>{Convert.ToString(cell.Value, CultureInfo.InvariantCulture)}</v></c>",
            });
        }
        xml.Append("</row>");
    }

    private static string Column(int index) => ((char)('A' + index)).ToString(); // 26 columns are plenty here

    private static string Escape(string text) => new string(text.Where(XmlConvert.IsXmlChar).ToArray())
        .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}

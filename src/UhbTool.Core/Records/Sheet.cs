namespace UhbTool.Core;

/// <summary>The numbers are positions in the cell formats of <see cref="Workbook"/>'s style sheet.</summary>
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

/// <param name="Width">In characters.</param>
public sealed record Column(string Title, int Width);

public sealed record Sheet(string Name, IReadOnlyList<Column> Columns, IReadOnlyList<IReadOnlyList<Cell>> Rows);

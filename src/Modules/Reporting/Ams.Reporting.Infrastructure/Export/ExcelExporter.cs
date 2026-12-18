using Ams.Reporting.Application;
using Ams.Reporting.Domain;
using ClosedXML.Excel;
using ClosedXML.Excel.Drawings;

namespace Ams.Reporting.Infrastructure.Export;

/// <summary>An .xlsx workbook: a title block, a filtered table with typed cells, frozen header and a totals row.</summary>
internal sealed class ExcelExporter : IReportExporter
{
    public string Format => "xlsx";

    public string ContentType => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public int MaxRows => 100_000;

    public byte[] Render(ReportDocument d)
    {
        using var book = new XLWorkbook();
        var sheet = book.Worksheets.Add(SheetName(d.Title));
        sheet.Cell(1, 1).Value = d.Title;
        sheet.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        sheet.Cell(2, 1).Value = $"{d.Organisation} · generated {d.GeneratedAtUtc:yyyy-MM-dd HH:mm} UTC{(d.PreparedBy is null ? "" : " by " + d.PreparedBy)}";
        sheet.Cell(3, 1).Value = d.Filters.Count > 0 ? string.Join(" · ", d.Filters) : "No filters";
        if (d.Truncated)
        {
            sheet.Cell(4, 1).Value = $"Only the first {d.Rows.Count:#,##0} rows are included. Narrow the filters to see the rest.";
            sheet.Cell(4, 1).Style.Font.SetFontColor(XLColor.DarkRed);
        }

        const int headerRow = 6;
        for (var c = 0; c < d.Columns.Count; c++)
        {
            sheet.Cell(headerRow, c + 1).Value = d.Columns[c].Header;
        }

        var r = headerRow + 1;
        foreach (var row in d.Rows)
        {
            for (var c = 0; c < d.Columns.Count; c++)
            {
                Write(sheet.Cell(r, c + 1), Cells.Value(row, d.Columns[c]), d.Columns[c].Kind);
            }

            r++;
        }

        var lastRow = Math.Max(r - 1, headerRow);
        var range = sheet.Range(headerRow, 1, lastRow, d.Columns.Count);
        var table = range.CreateTable("Report");
        table.Theme = XLTableTheme.TableStyleLight9;
        if (d.Columns.Any(c => c.Sum) && d.Rows.Count > 0)
        {
            table.ShowTotalsRow = true;
            foreach (var column in d.Columns.Where(c => c.Sum))
            {
                table.Field(column.Header).TotalsRowFunction = XLTotalsRowFunction.Sum;
            }

            table.Field(0).TotalsRowLabel = "Total";
        }

        sheet.SheetView.FreezeRows(headerRow);
        for (var c = 0; c < d.Columns.Count; c++)
        {
            var col = sheet.Column(c + 1);
            col.Style.NumberFormat.Format = NumberFormat(d.Columns[c].Kind) ?? col.Style.NumberFormat.Format;
        }

        sheet.Columns(1, d.Columns.Count).AdjustToContents(headerRow, Math.Min(lastRow, headerRow + 500), 8, 60);
        AddLogo(sheet, d);
        using var stream = new MemoryStream();
        book.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// The company logo in the title block, over the last report column, at most 56 px high. Excel files take PNG
    /// and JPEG pictures only, so an SVG logo is left out here (PDF exports show it).
    /// </summary>
    private static void AddLogo(IXLWorksheet sheet, ReportDocument d)
    {
        if (d.Logo is not { } logo || logo.ContentType is not ("image/png" or "image/jpeg"))
        {
            return;
        }

        try
        {
            var picture = sheet.AddPicture(new MemoryStream(logo.Content), logo.ContentType == "image/png" ? XLPictureFormat.Png : XLPictureFormat.Jpeg, "CompanyLogo");
            const int maxHeight = 56, maxWidth = 180;
            var scale = Math.Min(1.0, Math.Min((double)maxHeight / Math.Max(picture.OriginalHeight, 1), (double)maxWidth / Math.Max(picture.OriginalWidth, 1)));
            picture.MoveTo(sheet.Cell(1, Math.Max(d.Columns.Count, 4)))
                .WithSize(Math.Max(1, (int)(picture.OriginalWidth * scale)), Math.Max(1, (int)(picture.OriginalHeight * scale)));
        }
        catch (ArgumentException)
        {
            // A picture Excel cannot read is left out; the report itself is still written.
        }
    }

    private static string SheetName(string title)
    {
        var clean = new string(title.Where(ch => !"[]:*?/\\".Contains(ch, StringComparison.Ordinal)).ToArray());
        return clean.Length > 31 ? clean[..31] : clean;
    }

    private static string? NumberFormat(ColumnKind kind) => kind switch
    {
        ColumnKind.Money => "#,##0.00",
        ColumnKind.Number => "#,##0",
        ColumnKind.Decimal => "#,##0.0",
        ColumnKind.Percent => "0.0\"%\"",
        ColumnKind.Date => "yyyy-mm-dd",
        ColumnKind.DateTime => "yyyy-mm-dd hh:mm",
        _ => null,
    };

    private static void Write(IXLCell cell, object? value, ColumnKind kind)
    {
        switch (value)
        {
            case null:
                break;
            case DateTime dt:
                cell.Value = dt;
                break;
            case bool b:
                cell.Value = b ? "Yes" : "No";
                break;
            case decimal or int or long or short or double or float:
                cell.Value = Cells.Number(value) ?? 0m;
                break;
            default:
                // Text is written as text, so a value such as "=1+1" is never treated as a formula.
                cell.SetValue(Cells.Text(value, kind));
                break;
        }
    }
}

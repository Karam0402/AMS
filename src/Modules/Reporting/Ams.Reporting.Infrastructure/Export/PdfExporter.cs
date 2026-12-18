using Ams.Reporting.Application;
using Ams.Reporting.Domain;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Ams.Reporting.Infrastructure.Export;

/// <summary>A printable PDF: title block, a table whose header repeats on every page, a totals row, and page numbers.</summary>
internal sealed class PdfExporter : IReportExporter
{
    static PdfExporter()
    {
        // Community licence: free for organisations under USD 1M annual revenue (see docs/phase-7.md).
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public string Format => "pdf";

    public string ContentType => "application/pdf";

    public int MaxRows => 10_000;

    private static float Weight(ColumnKind kind) => kind switch
    {
        ColumnKind.Bool => 1.1f,
        ColumnKind.Number or ColumnKind.Percent or ColumnKind.Decimal => 1.3f,
        ColumnKind.Date => 1.6f,
        ColumnKind.DateTime or ColumnKind.Money => 2f,
        _ => 2.6f,
    };

    /// <summary>Wide enough for the longest word of the header, so headers never break mid-word.</summary>
    /// <summary>Codes such as AST-2026-00001 or WO-2026-00003 get room for the whole code on one line.</summary>
    private static float Weight(ReportColumn c) =>
        Math.Max(
            IsCode(c.Key) ? 3.2f : Weight(c.Kind),
            c.Header.Split(' ').Max(w => w.Length) * 0.22f + 0.4f);

    private static bool IsCode(string key) =>
        key.EndsWith("Tag", StringComparison.Ordinal) || key.EndsWith("No", StringComparison.Ordinal) || key.EndsWith("Code", StringComparison.Ordinal) || key == "SerialNumber";

    public byte[] Render(ReportDocument d)
    {
        if (d.Logo is null)
        {
            return Render(d, withLogo: false);
        }

        try
        {
            return Render(d, withLogo: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A logo the PDF engine cannot draw must not stop the report: print it without the logo.
            return Render(d, withLogo: false);
        }
    }

    private static byte[] Render(ReportDocument d, bool withLogo)
    {
        var totals = Cells.Totals(d);
        var accent = Color.FromHex("#0F766E");
        return Document.Create(doc => doc.Page(page =>
        {
            // Very wide reports go on A3 so the text stays readable; A3 prints scaled to A4 if needed.
            var wide = d.Columns.Count > 14;
            page.Size(wide ? PageSizes.A3.Landscape() : d.Landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
            page.Margin(24);
            page.DefaultTextStyle(t => t.FontSize(wide ? 7.5f : d.Columns.Count > 9 ? 7.5f : 8.5f));

            // Title block on the left, the company logo (when set) on the right, on every page.
            page.Header().PaddingBottom(8).Row(row =>
            {
                row.RelativeItem().Column(col =>
                {
                    col.Item().Text(d.Title).FontSize(16).SemiBold().FontColor(accent);
                    col.Item().Text($"{d.Organisation} · generated {d.GeneratedAtUtc:yyyy-MM-dd HH:mm} UTC{(d.PreparedBy is null ? "" : " by " + d.PreparedBy)}").FontColor(Colors.Grey.Darken1);
                    col.Item().Text(d.Filters.Count > 0 ? string.Join(" · ", d.Filters) : "No filters").FontColor(Colors.Grey.Darken1);
                    if (d.Truncated)
                    {
                        col.Item().Text($"Only the first {d.Rows.Count:#,##0} rows are included. Export to Excel or narrow the filters for the rest.").FontColor(Colors.Red.Darken2);
                    }
                });

                if (withLogo && d.Logo is { } logo)
                {
                    var box = row.ConstantItem(140).PaddingLeft(12).AlignRight().AlignTop().Height(42);
                    if (logo.ContentType == "image/svg+xml")
                    {
                        box.Svg(System.Text.Encoding.UTF8.GetString(logo.Content)).FitArea();
                    }
                    else
                    {
                        box.Image(logo.Content).FitArea();
                    }
                }
            });

            page.Content().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    foreach (var c in d.Columns)
                    {
                        cols.RelativeColumn(Weight(c));
                    }
                });

                table.Header(h =>
                {
                    foreach (var c in d.Columns)
                    {
                        var cell = h.Cell().Background(Colors.Grey.Lighten3).BorderBottom(1).BorderColor(Colors.Grey.Lighten1).PaddingVertical(4).PaddingHorizontal(3);
                        (Cells.IsNumeric(c.Kind) ? cell.AlignRight() : cell).Text(c.Header).SemiBold();
                    }
                });

                var i = 0;
                foreach (var row in d.Rows)
                {
                    var shade = i++ % 2 == 1;
                    foreach (var c in d.Columns)
                    {
                        var cell = table.Cell().Background(shade ? Colors.Grey.Lighten5 : Colors.White).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).PaddingVertical(3).PaddingHorizontal(3);
                        (Cells.IsNumeric(c.Kind) ? cell.AlignRight() : cell).Text(Cells.Text(Cells.Value(row, c), c.Kind));
                    }
                }

                if (totals.Count > 0 && d.Rows.Count > 0)
                {
                    var first = true;
                    foreach (var c in d.Columns)
                    {
                        var cell = table.Cell().BorderTop(1).BorderColor(Colors.Grey.Darken1).PaddingVertical(4).PaddingHorizontal(3);
                        var text = totals.TryGetValue(c.Key, out var sum) ? Cells.Text(sum, c.Kind) : first ? "Total" : "";
                        (Cells.IsNumeric(c.Kind) ? cell.AlignRight() : cell).Text(text).SemiBold();
                        first = false;
                    }
                }
            });

            page.Footer().AlignRight().Text(t =>
            {
                t.Span("Page ").FontColor(Colors.Grey.Darken1);
                t.CurrentPageNumber();
                t.Span(" of ").FontColor(Colors.Grey.Darken1);
                t.TotalPages();
            });
        })).GeneratePdf();
    }
}

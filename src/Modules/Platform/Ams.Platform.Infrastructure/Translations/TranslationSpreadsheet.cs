using Ams.Platform.Application.Translations;
using Ams.SharedKernel.Results;
using ClosedXML.Excel;

namespace Ams.Platform.Infrastructure.Translations;

/// <summary>
/// The Translation Manager's Excel file: one sheet with Key, English and the language's text (for the organisation's
/// file, also the global text, for reference). Translators fill in the language column and import the file back;
/// only Key and that column are read.
/// </summary>
internal sealed class TranslationSpreadsheet : ITranslationSpreadsheet
{
    private const string KeyHeader = "Key";
    private const string TextHeader = "Translation";

    public byte[] Write(string language, string languageName, TranslationScope scope, IReadOnlyList<TranslationRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        using var book = new XLWorkbook();
        var sheet = book.Worksheets.Add("Translations");
        var headers = scope == TranslationScope.Global
            ? new[] { KeyHeader, "English", TextHeader }
            : new[] { KeyHeader, "English", "Global text", TextHeader };
        for (var c = 0; c < headers.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = headers[c];
        }

        var r = 2;
        foreach (var row in rows)
        {
            sheet.Cell(r, 1).Value = row.TextKey;
            sheet.Cell(r, 2).Value = row.EnglishText ?? string.Empty;
            if (scope == TranslationScope.Global)
            {
                sheet.Cell(r, 3).Value = row.GlobalText ?? string.Empty;
            }
            else
            {
                sheet.Cell(r, 3).Value = row.GlobalText ?? string.Empty;
                sheet.Cell(r, 4).Value = row.OrganisationText ?? string.Empty;
            }

            r++;
        }

        var last = Math.Max(r - 1, 1);
        var table = sheet.Range(1, 1, last, headers.Length).CreateTable("Translations");
        table.Theme = XLTableTheme.TableStyleLight9;
        sheet.Column(1).Width = 40;
        for (var c = 2; c <= headers.Length; c++)
        {
            sheet.Column(c).Width = 50;
            sheet.Column(c).Style.Alignment.WrapText = true;
        }

        // Only the translation column is meant to be edited: grey the reference columns.
        sheet.Range(2, 1, last, headers.Length - 1).Style.Font.SetFontColor(XLColor.DimGray);
        sheet.Cell(1, headers.Length).Value = $"{TextHeader} ({languageName}, {language})";
        sheet.SheetView.FreezeRows(1);

        using var stream = new MemoryStream();
        book.SaveAs(stream);
        return stream.ToArray();
    }

    public Result<IReadOnlyList<TranslationItem>> Read(Stream content)
    {
        XLWorkbook book;
        try
        {
            book = new XLWorkbook(content);
        }
        catch (Exception ex) when (ex is InvalidDataException or FileFormatException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return Error.Validation("INVALID_FILE", "The file is not an Excel workbook (.xlsx).");
        }

        using (book)
        {
            var sheet = book.Worksheets.FirstOrDefault();
            if (sheet is null)
            {
                return Error.Validation("INVALID_FILE", "The workbook has no sheet.");
            }

            var header = sheet.Row(1);
            int keyColumn = 0, textColumn = 0;
            var lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
            for (var c = 1; c <= lastColumn; c++)
            {
                var name = header.Cell(c).GetString().Trim();
                if (name.Equals(KeyHeader, StringComparison.OrdinalIgnoreCase))
                {
                    keyColumn = c;
                }
                else if (name.StartsWith(TextHeader, StringComparison.OrdinalIgnoreCase))
                {
                    textColumn = c;
                }
            }

            if (keyColumn == 0 || textColumn == 0)
            {
                return Error.Validation("INVALID_FILE", "The first row must have a Key column and a Translation column. Export a file from this screen and fill that in.");
            }

            var items = new List<TranslationItem>();
            var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;
            for (var r = 2; r <= lastRow; r++)
            {
                var key = sheet.Cell(r, keyColumn).GetString().Trim();
                if (key.Length == 0)
                {
                    continue;
                }

                items.Add(new TranslationItem(key, sheet.Cell(r, textColumn).GetString()));
            }

            return Result<IReadOnlyList<TranslationItem>>.Success(items);
        }
    }
}

using ClosedXML.Excel;

namespace Checkout.Services;

public static class ExcelHelper
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    // Chặn chuỗi bắt đầu bằng '=' bị hiểu là công thức
    private static string Safe(string? s) =>
        string.IsNullOrEmpty(s) ? "" : (s[0] == '=' ? "'" + s : s);

    public static byte[] Build(string sheetName, string[] headers, IEnumerable<object?[]> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(sheetName);

        for (var c = 0; c < headers.Length; c++)
        {
            var h = ws.Cell(1, c + 1);
            h.Value = headers[c];
            h.Style.Font.Bold = true;
            h.Style.Fill.BackgroundColor = XLColor.FromHtml("#E5E1F7");
        }

        var r = 2;
        foreach (var row in rows)
        {
            for (var c = 0; c < row.Length; c++)
            {
                var cell = ws.Cell(r, c + 1);
                switch (row[c])
                {
                    case null: break;
                    case decimal d: cell.Value = d; cell.Style.NumberFormat.Format = "#,##0"; break;
                    case int i: cell.Value = i; break;
                    case DateTime dt: cell.Value = dt.ToString("dd/MM/yyyy HH:mm"); break;
                    case string s: cell.Value = Safe(s); break;
                    default: cell.Value = Safe(row[c]!.ToString()); break;
                }
            }
            r++;
        }

        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
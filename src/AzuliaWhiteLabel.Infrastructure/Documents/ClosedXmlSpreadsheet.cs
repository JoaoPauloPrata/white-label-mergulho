using AzuliaWhiteLabel.Application.Reports;
using ClosedXML.Excel;

namespace AzuliaWhiteLabel.Infrastructure.Documents;

/// <summary>.xlsx with ClosedXML (MIT): bold header, frozen first row, columns fitted to the content.</summary>
internal sealed class ClosedXmlSpreadsheet : ISpreadsheet
{
    public byte[] Write(string sheet, IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        using var workbook = new XLWorkbook();
        // Sheet names: up to 31 characters, without : \ / ? * [ ].
        var name = new string(sheet.Where(c => !":\\/?*[]".Contains(c)).Take(31).ToArray());
        var ws = workbook.Worksheets.Add(string.IsNullOrWhiteSpace(name) ? "Planilha" : name);
        for (var c = 0; c < columns.Count; c++) ws.Cell(1, c + 1).Value = columns[c];
        ws.Row(1).Style.Font.Bold = true;
        for (var r = 0; r < rows.Count; r++)
            for (var c = 0; c < rows[r].Count; c++)
                ws.Cell(r + 2, c + 1).Value = rows[r][c];
        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(1, Math.Min(rows.Count + 1, 500));

        using var buffer = new MemoryStream();
        workbook.SaveAs(buffer);
        return buffer.ToArray();
    }
}

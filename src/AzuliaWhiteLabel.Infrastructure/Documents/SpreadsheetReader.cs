using System.Text;
using AzuliaWhiteLabel.Application.Students;
using ClosedXML.Excel;

namespace AzuliaWhiteLabel.Infrastructure.Documents;

/// <summary>.xlsx through ClosedXML and .csv (separator ; or , detected from the header, quotes supported).</summary>
internal sealed class SpreadsheetReader : ISpreadsheetReader
{
    public IReadOnlyList<IReadOnlyList<string>>? Read(Stream content, string fileName)
    {
        try
        {
            var extension = Path.GetExtension(fileName).ToLowerInvariant();
            return extension switch
            {
                ".xlsx" => ReadXlsx(content),
                ".csv" => ReadCsv(content),
                _ => null
            };
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static List<IReadOnlyList<string>> ReadXlsx(Stream content)
    {
        using var workbook = new XLWorkbook(content);
        var sheet = workbook.Worksheets.First();
        var range = sheet.RangeUsed();
        if (range is null) return [];
        var columns = range.ColumnCount();
        return range.Rows().Select(row => (IReadOnlyList<string>)Enumerable.Range(1, columns).Select(c =>
        {
            var cell = row.Cell(c);
            return cell.DataType == XLDataType.DateTime ? cell.GetDateTime().ToString("yyyy-MM-dd") : cell.GetFormattedString();
        }).ToList()).ToList();
    }

    private static List<IReadOnlyList<string>> ReadCsv(Stream content)
    {
        using var reader = new StreamReader(content, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var text = reader.ReadToEnd();
        var firstLine = text.Split('\n', 2)[0];
        var separator = firstLine.Count(c => c == ';') >= firstLine.Count(c => c == ',') ? ';' : ',';

        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == separator) { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\n')
            {
                row.Add(field.ToString().TrimEnd('\r'));
                field.Clear();
                rows.Add(row);
                row = [];
            }
            else field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString().TrimEnd('\r'));
            rows.Add(row);
        }
        return rows;
    }
}

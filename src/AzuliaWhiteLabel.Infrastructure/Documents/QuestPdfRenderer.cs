using System.Globalization;
using AzuliaWhiteLabel.Application.Documents;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AzuliaWhiteLabel.Infrastructure.Documents;

/// <summary>
/// The product layout of every PDF (task 019): header with logo and product name, title, fields, tables, notes,
/// signature and footer. The tenant changes only the text blocks, the logo and the accent color.
/// QuestPDF Community license (free for companies under US$ 1M yearly revenue; see docs/revisao-execucao-autonoma.md).
/// </summary>
internal sealed class QuestPdfRenderer : IPdfRenderer
{
    private const string DefaultAccent = "#262626";

    static QuestPdfRenderer() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] Render(DocumentContent content, DocumentTemplate template, DocumentBrand brand)
    {
        var accent = brand.PrimaryColor ?? DefaultAccent;
        var issued = DateTime.UtcNow.AddHours(-3).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        return Document.Create(document => document.Page(page =>
        {
            page.Size(content.Landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
            page.Margin(32);
            page.DefaultTextStyle(x => x.FontSize(10).FontColor(Colors.Grey.Darken4));

            page.Header().Column(header =>
            {
                header.Item().Row(row =>
                {
                    if (brand.Logo is { Length: > 0 } logo)
                        row.ConstantItem(120).Height(40).Image(logo).FitArea();
                    row.RelativeItem().AlignRight().AlignMiddle().Text(brand.ProductName).FontSize(12).SemiBold();
                });
                header.Item().PaddingTop(6).LineHorizontal(2).LineColor(accent);
                if (template.Header is { Length: > 0 } text) header.Item().PaddingTop(4).Text(text).FontSize(9);
            });

            page.Content().PaddingVertical(12).Column(column =>
            {
                column.Spacing(10);
                column.Item().Text(content.Title).FontSize(18).SemiBold().FontColor(accent);
                if (content.Subtitle is { Length: > 0 } subtitle) column.Item().Text(subtitle).FontSize(12);

                if (content.Fields.Count > 0)
                    column.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c => { c.ConstantColumn(140); c.RelativeColumn(); });
                        foreach (var field in content.Fields)
                        {
                            table.Cell().PaddingVertical(2).Text(field.Label).SemiBold();
                            table.Cell().PaddingVertical(2).Text(field.Value);
                        }
                    });

                foreach (var data in content.Tables)
                {
                    column.Item().PaddingTop(6).Text(data.Title).FontSize(12).SemiBold();
                    column.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c => { foreach (var _ in data.Columns) c.RelativeColumn(); });
                        table.Header(h =>
                        {
                            foreach (var title in data.Columns)
                                h.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text(title).SemiBold();
                        });
                        foreach (var row in data.Rows)
                            foreach (var cell in row)
                                table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(cell);
                    });
                }

                if (content.Notes is { Length: > 0 } notes)
                {
                    column.Item().PaddingTop(6).Text("Observações").FontSize(12).SemiBold();
                    column.Item().Text(notes);
                }

                if (template.SignatureName is { Length: > 0 } signer)
                    column.Item().PaddingTop(30).AlignCenter().Width(240).Column(signature =>
                    {
                        signature.Item().LineHorizontal(0.75f);
                        signature.Item().AlignCenter().Text(signer).SemiBold();
                        if (template.SignatureRole is { Length: > 0 } role) signature.Item().AlignCenter().Text(role).FontSize(9);
                    });
            });

            page.Footer().Row(row =>
            {
                row.RelativeItem().Text(template.Footer ?? string.Empty).FontSize(8);
                row.ConstantItem(160).AlignRight().Text(text =>
                {
                    text.DefaultTextStyle(x => x.FontSize(8));
                    text.Span($"Emitido em {issued} · ");
                    text.CurrentPageNumber();
                    text.Span("/");
                    text.TotalPages();
                });
            });
        })).GeneratePdf();
    }
}

using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Application.Documents;

public enum DocumentKind
{
    Evaluation,
    Certificate,
    AttendanceReport,
    Report
}

/// <summary>
/// What a tenant may customize in a PDF (task 019): text blocks over the product layout. Texts accept the vocabulary
/// markers (task 018). Null fields use the default of the product.
/// </summary>
public sealed record DocumentTemplate(
    string? Title, string? Header, string? Footer, string? SignatureName, string? SignatureRole, bool ShowLogo = true)
{
    public static readonly Error Invalid = Error.Validation("Document.TemplateInvalid");

    public static DocumentTemplate DefaultFor(DocumentKind kind) => kind switch
    {
        DocumentKind.Evaluation => new("{Term:evaluation} pedagógic{g:evaluation|o|a}", null, null, null, null),
        DocumentKind.Certificate => new("Certificado", null, null, null, null),
        // General reports (051): the title comes from each report.
        DocumentKind.Report => new(null, null, null, null, null),
        _ => new("Relatório de frequência", null, null, null, null)
    };

    public Result Validate()
    {
        bool Ok(string? value, int max) => value is null || (value.Length <= max && value.IndexOfAny(['<', '>']) < 0);
        return Ok(Title, 120) && Ok(Header, 500) && Ok(Footer, 500) && Ok(SignatureName, 120) && Ok(SignatureRole, 120)
            ? Result.Success()
            : Result.Failure(Invalid);
    }

    /// <summary>Fields left empty fall back to the default.</summary>
    public DocumentTemplate Over(DocumentTemplate fallback) => new(
        string.IsNullOrWhiteSpace(Title) ? fallback.Title : Title,
        string.IsNullOrWhiteSpace(Header) ? fallback.Header : Header,
        string.IsNullOrWhiteSpace(Footer) ? fallback.Footer : Footer,
        string.IsNullOrWhiteSpace(SignatureName) ? fallback.SignatureName : SignatureName,
        string.IsNullOrWhiteSpace(SignatureRole) ? fallback.SignatureRole : SignatureRole,
        ShowLogo);
}

public interface IDocumentTemplateStore
{
    /// <summary>The saved template of the request tenant, or null (default).</summary>
    Task<DocumentTemplate?> GetAsync(DocumentKind kind, CancellationToken ct);
    Task SaveAsync(DocumentKind kind, DocumentTemplate template, CancellationToken ct);
    Task ResetAsync(DocumentKind kind, CancellationToken ct);
}

/// <summary>Brand applied to every PDF: name, primary color and logo of the tenant.</summary>
public sealed record DocumentBrand(string ProductName, string? PrimaryColor, byte[]? Logo);

/// <summary>A labeled value of the document body.</summary>
public sealed record DocumentField(string Label, string Value);

/// <summary>A table of the document body.</summary>
public sealed record DocumentTable(string Title, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>Content of a PDF, already rendered with the tenant vocabulary.</summary>
public sealed record DocumentContent(
    string Title, string? Subtitle, IReadOnlyList<DocumentField> Fields, IReadOnlyList<DocumentTable> Tables, string? Notes,
    bool Landscape = false);

/// <summary>Renders PDFs (QuestPDF in the Infrastructure).</summary>
public interface IPdfRenderer
{
    byte[] Render(DocumentContent content, DocumentTemplate template, DocumentBrand brand);
}

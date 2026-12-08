using System.Reflection;
using System.Text.Json;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Api.Http;

/// <summary>
/// PT-BR text for each error code, loaded from Resources/ErrorMessages.pt-BR.json.
/// Code stays in English; only the text the user reads lives here.
/// </summary>
public sealed class ErrorMessageCatalog
{
    private const string ResourceName = "ErrorMessages.pt-BR.json";

    private readonly IReadOnlyDictionary<string, string> _messages;

    private ErrorMessageCatalog(IReadOnlyDictionary<string, string> messages) => _messages = messages;

    public IReadOnlyCollection<string> Codes => (IReadOnlyCollection<string>)_messages.Keys;

    public static ErrorMessageCatalog Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{ResourceName}' not found.");

        var messages = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidOperationException($"Embedded resource '{ResourceName}' is empty.");

        return new ErrorMessageCatalog(messages);
    }

    public string? TryResolve(string code) => _messages.GetValueOrDefault(code);

    /// <summary>Message for <paramref name="code"/>, or the generic one when the catalog has no entry.</summary>
    public string Resolve(string code) => TryResolve(code) ?? _messages[GeneralErrors.Unexpected.Code];
}

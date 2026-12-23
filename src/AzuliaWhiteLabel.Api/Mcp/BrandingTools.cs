using System.ComponentModel;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace AzuliaWhiteLabel.Api.Mcp;

/// <summary>
/// Brand customization (task 151). The API saves the whole brand in one PUT, where a missing field means "back to the
/// default"; these tools read the current brand first and change only what was asked, so setting a color never wipes
/// the module labels or the vocabulary.
/// </summary>
[McpServerToolType]
internal sealed class BrandingTools(ApiLoopback api, SafeImageDownloader downloader)
{
    private const string Assets = "logo, favicon or loginImage";

    [McpServerTool(Name = "get_branding", ReadOnly = true, Title = "Ver a marca")]
    [Description("Current brand of this client: product name, colors (primary, accent, sidebar background and text), "
        + "corner radius, font and allowed fonts, image URLs, module labels and vocabulary terms (with the defaults and "
        + "what was overridden). Read this before changing the brand. For the ideal size of each image, see get_brand_asset_specs.")]
    public async Task<string> GetBranding(CancellationToken ct)
        => (await api.GetJsonAsync("/api/tenant", null, ct))["branding"]!.ToJsonString(ApiLoopback.OutputJson);

    [McpServerTool(Name = "update_brand_identity", Idempotent = true, Title = "Alterar identidade e cores")]
    [Description("Changes the visual identity. Omit a parameter to keep it; pass an empty string to go back to the "
        + "default. Colors are #RRGGBB. The API refuses colors without enough contrast and says why: the primary needs "
        + "3:1 over white, the sidebar text 4.5:1 over the sidebar background. Text over primary/accent is computed.")]
    public Task<string> UpdateBrandIdentity(
        [Description("Name shown in titles and at the top of the menu (up to 60 characters).")] string? productName = null,
        [Description("Buttons, links and focus. #RRGGBB.")] string? primaryColor = null,
        [Description("Secondary elements. #RRGGBB.")] string? accentColor = null,
        [Description("Sidebar background. #RRGGBB.")] string? sidebarColor = null,
        [Description("Sidebar text and icons. #RRGGBB. Empty: white or black, whichever contrasts more.")] string? sidebarTextColor = null,
        [Description("Corners: square, medium or rounded.")] string? radius = null,
        [Description("One of the allowed fonts listed by get_branding.")] string? font = null,
        CancellationToken ct = default)
        => SaveAsync(body =>
        {
            Set(body, "productName", productName);
            Set(body, "primaryColor", primaryColor);
            Set(body, "accentColor", accentColor);
            Set(body, "sidebarColor", sidebarColor);
            Set(body, "sidebarForeground", sidebarTextColor);
            Set(body, "radius", radius);
            Set(body, "font", font);
        }, ct);

    [McpServerTool(Name = "set_module_labels", Idempotent = true, Title = "Renomear módulos")]
    [Description("Renames modules in the menu and titles. Keys: dashboard, students, schedule, evaluations, library, "
        + "team, wall, settings, integrations. Only the given keys change; an empty label goes back "
        + "to the default. Up to 40 characters.")]
    public Task<string> SetModuleLabels(
        [Description("Module key → label, e.g. {\"students\": \"Tripulantes\"}.")] Dictionary<string, string> labels,
        CancellationToken ct = default)
        => SaveAsync(body =>
        {
            var current = body["moduleLabels"]!.AsObject();
            foreach (var (key, label) in labels)
            {
                if (string.IsNullOrWhiteSpace(label)) current.Remove(key);
                else current[key] = label.Trim();
            }
        }, ct);

    [McpServerTool(Name = "set_terms", Idempotent = true, Title = "Alterar vocabulário")]
    [Description("Changes the words the platform uses (menus, buttons, messages, PDFs), with singular, plural and "
        + "grammatical gender for agreement (\"Nova turma\" / \"Novo grupo\"). Keys: student, classGroup, level, lesson, "
        + "teacher, coordinator, manager, school, location, audience, evaluation, competency, guardian. Only the given "
        + "keys change; null goes back to the default.")]
    public Task<string> SetTerms(
        [Description("Term key → term, or null to reset, e.g. {\"classGroup\": {\"singular\": \"grupo\", "
            + "\"plural\": \"grupos\", \"gender\": \"masculine\"}}.")] Dictionary<string, TermInput?> terms,
        CancellationToken ct = default)
        => SaveAsync(body =>
        {
            var current = body["terms"]!.AsObject();
            foreach (var (key, term) in terms)
            {
                if (term is null) current.Remove(key);
                else current[key] = new JsonObject
                {
                    ["singular"] = term.Singular, ["plural"] = term.Plural, ["gender"] = term.Gender
                };
            }
        }, ct);

    [McpServerTool(Name = "get_brand_asset_specs", ReadOnly = true, Title = "Ver formatos ideais das imagens da marca")]
    [Description("Ideal format of each brand image (logo, favicon, loginImage): where it appears in the platform, shape "
        + "and aspect ratio, recommended and minimum pixels, accepted formats, maximum and target file size, background, "
        + "tips, and a ready prompt to create the image with an image generator (filled with the current brand colors). "
        + "Use it to tell the user what to prepare, or to create or adapt the image before upload_brand_asset.")]
    public async Task<string> GetBrandAssetSpecs(
        [Description("logo, favicon or loginImage. Omit for all.")] string? asset = null,
        CancellationToken ct = default)
    {
        IEnumerable<BrandAssetGuide.Spec> specs = BrandAssetGuide.All;
        if (!string.IsNullOrWhiteSpace(asset))
            specs = [BrandAssetGuide.Find(asset) ?? throw new McpException($"Imagem desconhecida. Use {Assets}.")];

        var branding = (await api.GetJsonAsync("/api/tenant", null, ct))["branding"]!;
        var theme = branding["theme"]!;
        string Color(string key) => theme[key]?.GetValue<string>() ?? "the brand color";

        return new JsonObject
        {
            ["brandColors"] = new JsonObject
            {
                ["primary"] = Color("primary"), ["accent"] = Color("accent"), ["sidebar"] = Color("sidebar")
            },
            ["currentImages"] = branding["assets"]?.DeepClone(),
            ["specs"] = new JsonArray(specs.Select(s => (JsonNode)new JsonObject
            {
                ["asset"] = s.Asset,
                ["whereItAppears"] = s.WhereItAppears,
                ["shape"] = s.Shape,
                ["recommendedPixels"] = s.RecommendedPixels,
                ["minimumPixels"] = s.MinimumPixels,
                ["formats"] = new JsonArray(s.Formats.Select(f => (JsonNode)f).ToArray()),
                ["maxFileSize"] = $"{s.MaxBytes / (1024 * 1024)} MB",
                ["targetFileSize"] = s.TargetFileSize,
                ["background"] = s.Background,
                ["tips"] = new JsonArray(s.Tips.Select(t => (JsonNode)t).ToArray()),
                ["generationPrompt"] = s.GenerationPrompt
                    .Replace("{primary}", Color("primary")).Replace("{accent}", Color("accent"))
                    .Replace("{sidebar}", Color("sidebar"))
                    .Replace("{subject}", "a swimming or diving school scene that fits the client")
            }).ToArray())
        }.ToJsonString(ApiLoopback.OutputJson);
    }

    [McpServerTool(Name = "upload_brand_asset", Title = "Enviar logo ou imagem da marca")]
    [Description("Uploads the logo, the favicon (browser tab icon) or the login screen image. PNG, JPEG or WebP (the "
        + "favicon also accepts ICO), up to 2 MB (login image: 5 MB). Give a public https URL or the file in base64. "
        + "Check get_brand_asset_specs first for the ideal shape and size; the answer reviews the uploaded size.")]
    public async Task<string> UploadBrandAsset(
        [Description(Assets)] string asset,
        [Description("Public https URL of the image.")] string? imageUrl = null,
        [Description("The image file encoded in base64 (alternative to imageUrl).")] string? imageBase64 = null,
        [Description("File name with extension, when sending base64 (e.g. logo.png).")] string? fileName = null,
        CancellationToken ct = default)
    {
        byte[] bytes;
        string name;
        if (!string.IsNullOrWhiteSpace(imageUrl))
        {
            (bytes, name) = await downloader.DownloadAsync(imageUrl, ct);
        }
        else if (!string.IsNullOrWhiteSpace(imageBase64))
        {
            try
            {
                bytes = Convert.FromBase64String(imageBase64.Contains(',') ? imageBase64[(imageBase64.IndexOf(',') + 1)..] : imageBase64);
            }
            catch (FormatException)
            {
                throw new McpException("imageBase64 não é um base64 válido.");
            }
            if (bytes.Length > SafeImageDownloader.MaxBytes) throw new McpException("Imagem grande demais (até 6 MB).");
            name = string.IsNullOrWhiteSpace(fileName) ? "image" : Path.GetFileName(fileName);
        }
        else
        {
            throw new McpException("Informe imageUrl ou imageBase64.");
        }

        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", name);

        (await api.SendAsync(HttpMethod.Put, $"/api/tenant/branding/assets/{Uri.EscapeDataString(asset)}", form, null, ct))
            .EnsureSuccess();
        var review = BrandAssetGuide.Review(asset, bytes);
        return $"Imagem '{asset}' enviada. " + (review is null ? "" : review + " ") + await AssetsAsync(ct);
    }

    [McpServerTool(Name = "remove_brand_asset", Destructive = true, Idempotent = true, Title = "Remover imagem da marca")]
    [Description("Removes the logo, the favicon or the login image (the default is shown again).")]
    public async Task<string> RemoveBrandAsset([Description(Assets)] string asset, CancellationToken ct = default)
    {
        (await api.SendAsync(HttpMethod.Delete, $"/api/tenant/branding/assets/{Uri.EscapeDataString(asset)}", null, null, ct))
            .EnsureSuccess();
        return $"Imagem '{asset}' removida. " + await AssetsAsync(ct);
    }

    /// <summary>Reads the brand, rebuilds the full PUT body from what is stored, applies the change and saves.</summary>
    private async Task<string> SaveAsync(Action<JsonObject> change, CancellationToken ct)
    {
        var branding = (await api.GetJsonAsync("/api/tenant", null, ct))["branding"]!;
        var theme = branding["theme"]!;
        var overrides = branding["overrides"]!;

        var body = new JsonObject
        {
            ["productName"] = overrides["productName"]?.DeepClone(),
            ["primaryColor"] = theme["primary"]?.DeepClone(),
            ["accentColor"] = theme["accent"]?.DeepClone(),
            ["sidebarColor"] = theme["sidebar"]?.DeepClone(),
            ["sidebarForeground"] = overrides["sidebarForeground"]?.DeepClone(),
            ["radius"] = theme["radius"]?.DeepClone(),
            ["font"] = theme["font"]?.DeepClone(),
            ["moduleLabels"] = overrides["moduleLabels"]?.DeepClone() ?? new JsonObject(),
            ["terms"] = overrides["terms"]?.DeepClone() ?? new JsonObject()
        };
        change(body);

        (await api.SendJsonAsync(HttpMethod.Put, "/api/tenant/branding", body, null, ct)).EnsureSuccess();

        var saved = (await api.GetJsonAsync("/api/tenant", null, ct))["branding"]!;
        return "Marca salva. Já vale para todas as pessoas deste cliente (pode levar até 30 segundos). Agora: "
            + new JsonObject
            {
                ["productName"] = saved["productName"]?.DeepClone(),
                ["theme"] = saved["theme"]?.DeepClone(),
                ["moduleLabels"] = saved["moduleLabels"]?.DeepClone(),
                ["terms"] = saved["terms"]?.DeepClone()
            }.ToJsonString(ApiLoopback.OutputJson);
    }

    private async Task<string> AssetsAsync(CancellationToken ct)
        => "Imagens agora: " + (await api.GetJsonAsync("/api/tenant", null, ct))["branding"]!["assets"]!.ToJsonString(ApiLoopback.OutputJson);

    /// <summary>Null keeps the stored value; empty goes back to the default.</summary>
    private static void Set(JsonObject body, string key, string? value)
    {
        if (value is null) return;
        body[key] = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}

/// <param name="Gender">masculine or feminine.</param>
public sealed record TermInput(
    [property: Description("Singular, e.g. grupo.")] string Singular,
    [property: Description("Plural, e.g. grupos.")] string Plural,
    [property: Description("masculine or feminine.")] string Gender);

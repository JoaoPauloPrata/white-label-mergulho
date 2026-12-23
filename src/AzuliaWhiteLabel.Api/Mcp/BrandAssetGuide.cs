using System.Buffers.Binary;
using AzuliaWhiteLabel.Domain.Branding;

namespace AzuliaWhiteLabel.Api.Mcp;

/// <summary>
/// Ideal format of each brand image (task 156), taken from where the frontend draws it: the sidebar header
/// (<c>app-shell.tsx</c>, up to about 232×80 px), the login and public pages (48 px tall), the installed-app icons
/// (<c>pwa-icon</c>, square, PNG or JPEG only), the browser tab and the login side panel (half of a wide screen,
/// cropped to fill). The assistant reads it to guide the user and to create images in the right shape.
/// </summary>
internal static class BrandAssetGuide
{
    public sealed record Spec(
        string Asset,
        string WhereItAppears,
        string Shape,
        string RecommendedPixels,
        string MinimumPixels,
        string[] Formats,
        long MaxBytes,
        string TargetFileSize,
        string Background,
        string[] Tips,
        string GenerationPrompt);

    private const string Kb = "KB";

    public static readonly IReadOnlyList<Spec> All =
    [
        new("logo",
            "Top of the sidebar on every page (area up to about 232×80 px, over the sidebar color); login, sign-up and "
            + "password pages (48 px tall, over a white card); installed-app icons (drawn inside a white square).",
            "Horizontal, about 3:1 (from 2:1 to 4:1 works). A square mark also works, but looks smaller in the sidebar.",
            "1200×400 px", "480×160 px (sharp on high-density screens)",
            ["PNG (preferred, keeps transparency)", "JPEG", "WebP (not used for the installed-app icon)"],
            BrandAssetLimits.MaxBytes(BrandAsset.Logo), $"under 300 {Kb}",
            "Transparent. The same file appears over the sidebar color and over white, so it must read on both.",
            [
                "Crop it tight: no empty margin around the logo, or it looks small.",
                "Avoid thin lines and small text: in the login page the logo is only 48 px tall.",
                "With a dark sidebar, use a logo that reads on dark and on white (e.g. with an outline), or a light "
                + "sidebar color.",
                "The app icon on the phone is generated from this logo; a very wide logo becomes a thin strip there."
            ],
            "Horizontal logo, aspect ratio 3:1, 1200×400 px, transparent background, flat vector style, no shadow, "
            + "no margin around it, legible on white and on {sidebar}, brand colors {primary} and {accent}."),

        new("favicon",
            "Browser tab, bookmarks and history (shown at 16 to 32 px).",
            "Square, 1:1.",
            "512×512 px", "48×48 px",
            ["PNG (preferred)", "ICO (with 16, 32 and 48 px inside)", "JPEG", "WebP"],
            BrandAssetLimits.MaxBytes(BrandAsset.Favicon), $"under 100 {Kb}",
            "Transparent, or a solid brand color filling the square.",
            [
                "Only the symbol or the initial: text is unreadable at 16 px.",
                "Bold, simple shapes with strong contrast; check it on light and dark browser tabs.",
                "Fill most of the square; thin borders disappear at small sizes."
            ],
            "Square app icon, 512×512 px, a single bold symbol or the letter of the brand, flat design, no text, "
            + "fills 80% of the canvas, transparent background, color {primary}."),

        new("loginImage",
            "Right half of the login page on screens 1024 px wide or more, full height, rounded corners. It fills the "
            + "area and is cropped at the edges. Hidden on phones and tablets. Decorative only.",
            "Vertical, 4:5 (the visible area goes from about 4:5 to square, depending on the screen).",
            "1600×2000 px", "1000×1250 px",
            ["JPEG (preferred for photos)", "WebP", "PNG"],
            BrandAssetLimits.MaxBytes(BrandAsset.LoginImage), $"under 800 {Kb}",
            "A full-bleed photo or illustration (no transparency needed).",
            [
                "Keep the subject in the center: the edges are cropped differently on each screen.",
                "No text, logo or important detail in it: it is cropped and not read by screen readers.",
                "Photos of the school, the pool or the sea, students in activity; avoid faces of identifiable minors "
                + "without authorization.",
                "Export as JPEG at about 80% quality to keep it light."
            ],
            "Vertical photo 4:5, 1600×2000 px, {subject}, natural light, main subject centered with free space at "
            + "the edges, no text, no logo, color palette harmonizing with {primary}.")
    ];

    public static Spec? Find(string asset) => All.FirstOrDefault(s => string.Equals(s.Asset, asset, StringComparison.OrdinalIgnoreCase));

    /// <summary>Remarks on an uploaded image against its spec, or null when the size cannot be read (e.g. ICO).</summary>
    public static string? Review(string asset, byte[] image)
    {
        if (ImageSize.TryRead(image) is not { } size) return null;
        var (w, h) = size;
        var ratio = (double)w / h;
        var remarks = new List<string>();

        switch (asset.ToLowerInvariant())
        {
            case "logo":
                if (h < 160) remarks.Add("altura menor que 160 px: pode ficar borrado em telas de alta densidade");
                if (ratio > 5) remarks.Add("muito largo: fica pequeno na barra lateral e vira uma faixa fina no ícone do app");
                break;
            case "favicon":
                if (Math.Abs(ratio - 1) > 0.05) remarks.Add("não é quadrado: o navegador vai achatar ou cortar");
                if (w < 48) remarks.Add("menor que 48 px: pode ficar borrado");
                break;
            case "loginimage":
                if (w < 1000 || h < 1000) remarks.Add("menor que 1000 px de lado: pode ficar borrada em telas grandes");
                if (ratio > 1.2) remarks.Add("é horizontal: as laterais serão bastante cortadas (o ideal é vertical, 4:5)");
                break;
        }

        return $"Tamanho enviado: {w}×{h} px. "
            + (remarks.Count == 0 ? "Está no formato recomendado." : "Atenção: " + string.Join("; ", remarks) + ".");
    }
}

/// <summary>Width and height from the header of a PNG, JPEG or WebP file, without decoding the image.</summary>
internal static class ImageSize
{
    public static (int Width, int Height)? TryRead(ReadOnlySpan<byte> data)
    {
        try
        {
            if (data.Length >= 24 && data.StartsWith((byte[])[0x89, 0x50, 0x4E, 0x47]))
                return (BinaryPrimitives.ReadInt32BigEndian(data[16..]), BinaryPrimitives.ReadInt32BigEndian(data[20..]));
            if (data.Length >= 4 && data[0] == 0xFF && data[1] == 0xD8) return Jpeg(data);
            if (data.Length >= 30 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return WebP(data);
        }
        catch (ArgumentOutOfRangeException)
        {
            // Truncated header: size unknown.
        }
        return null;
    }

    private static (int, int)? Jpeg(ReadOnlySpan<byte> data)
    {
        var i = 2;
        while (i + 9 < data.Length)
        {
            if (data[i] != 0xFF) { i++; continue; }
            var marker = data[i + 1];
            // Start of frame (baseline, progressive...), except DHT (C4), JPG (C8) and DAC (CC).
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                return (BinaryPrimitives.ReadUInt16BigEndian(data[(i + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(data[(i + 5)..]));
            i += 2 + BinaryPrimitives.ReadUInt16BigEndian(data[(i + 2)..]);
        }
        return null;
    }

    private static (int, int)? WebP(ReadOnlySpan<byte> data)
    {
        var chunk = data[12..16];
        if (chunk.SequenceEqual("VP8X"u8))
            return (1 + (data[24] | data[25] << 8 | data[26] << 16), 1 + (data[27] | data[28] << 8 | data[29] << 16));
        if (chunk.SequenceEqual("VP8 "u8))
            return (BinaryPrimitives.ReadUInt16LittleEndian(data[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(data[28..]) & 0x3FFF);
        if (chunk.SequenceEqual("VP8L"u8))
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[21..]);
            return ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }
        return null;
    }
}

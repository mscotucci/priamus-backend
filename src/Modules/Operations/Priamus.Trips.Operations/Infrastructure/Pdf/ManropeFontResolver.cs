using System.Reflection;
using PdfSharp.Fonts;

namespace Priamus.Trips.Operations.Infrastructure.Pdf;

/// <summary>
/// Serves the Manrope Regular and Bold faces embedded in this assembly to PDFsharp, for every family and
/// style asked: no system font is ever looked up, so Windows and the Linux container, which has no fonts,
/// make the same PDF.
/// </summary>
internal sealed class ManropeFontResolver : IFontResolver
{
    /// <summary>The family the documents ask for.</summary>
    public const string Family = "Manrope";

    internal const string Regular = "Manrope-Regular";
    internal const string Bold = "Manrope-Bold";

    private static readonly Lock Gate = new();

    /// <summary>Makes this the font resolver of PDFsharp, once: calling it again changes nothing.</summary>
    public static void Register()
    {
        lock (Gate)
        {
            if (GlobalFontSettings.FontResolver is not ManropeFontResolver)
            {
                GlobalFontSettings.FontResolver = new ManropeFontResolver();
            }
        }
    }

    /// <inheritdoc />
    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
        new(isBold ? Bold : Regular);

    /// <inheritdoc />
    public byte[]? GetFont(string faceName)
    {
        if (faceName is not (Regular or Bold))
        {
            throw new InvalidOperationException($"Unknown font face '{faceName}'.");
        }

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Fonts/{faceName}.ttf")
            ?? throw new InvalidOperationException($"The font face '{faceName}' is not embedded.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);

        return bytes.ToArray();
    }
}

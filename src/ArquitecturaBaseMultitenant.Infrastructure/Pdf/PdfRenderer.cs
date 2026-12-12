using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace ArquitecturaBaseMultitenant.Infrastructure.Pdf;

/// <summary>Base de los PDF de los módulos. Cada adaptador arma su contenido y es dueño del stream que recibe.</summary>
internal static class PdfRenderer
{
    private const string FontFamily = "AssistantSans";

    static PdfRenderer() => GlobalFontSettings.FontResolver ??= new EmbeddedFontResolver();

    public static (Document Document, Section Section) CreateA4Document(string title)
    {
        var document = new Document();
        document.Info.Title = title;
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = FontFamily;
        normal.Font.Size = 10;
        normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(6);
        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        return (document, section);
    }

    /// <summary>Devuelve el PDF en un stream abierto y posicionado en cero.</summary>
    public static MemoryStream Render(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var pdf = renderer.PdfDocument;
        var output = new MemoryStream();
        try
        {
            pdf.Save(output, closeStream: false);
            output.Position = 0;
            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    public static MemoryStream RenderText(string title, string paragraph)
    {
        var (document, section) = CreateA4Document(title);
        section.AddParagraph(paragraph);
        return Render(document);
    }

    private sealed class EmbeddedFontResolver : IFontResolver
    {
        public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) => new(FontFamily, bold, italic);

        public byte[] GetFont(string faceName)
        {
            using var resource = typeof(PdfRenderer).Assembly.GetManifestResourceStream("Pdf.NotoSans.ttf")
                ?? throw new InvalidOperationException("The embedded PDF font is missing.");
            using var output = new MemoryStream();
            resource.CopyTo(output);
            return output.ToArray();
        }
    }
}

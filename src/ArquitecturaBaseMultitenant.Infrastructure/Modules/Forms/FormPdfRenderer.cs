using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

/// <summary>Dibuja el PDF de una respuesta: membrete, secciones, tablas, fotos y firmas.</summary>
internal sealed class FormPdfRenderer : IFormPdfRenderer
{
    private const int PictureSide = 1024;
    private const int ColumnsPerTable = 8;
    private const double LogoMaxWidth = 5;
    private const double LogoMaxHeight = 1.5;
    private const double LogoPadding = 0.5;

    public Stream Render(FormPdfContent content, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (document, section) = PdfRenderer.CreateA4Document(content.Title);
        var accent = content.Design.Color is { } hex ? ColorOf(hex) : Color.FromRgb(51, 103, 39);
        var width = ApplyDesign(document, section, content.Design, accent);
        if (content.Organization is { } organization) AddHeader(section, organization, width, accent);
        section.AddParagraph(content.Title, StyleNames.Heading1);
        if (content.Subtitle is { } subtitle) section.AddParagraph(subtitle);
        foreach (var zone in content.Sections)
        {
            ct.ThrowIfCancellationRequested();
            if (zone.Title is { Length: > 0 } title) section.AddParagraph(title, StyleNames.Heading2);
            foreach (var field in zone.Fields) AddField(section, field, width);
        }

        if (content.Approver is { Length: > 0 } approver) section.AddParagraph(approver);
        AddSignatures(section, content.Design.Signatures, width);
        AddFooter(section, content.Design.Footer);
        ct.ThrowIfCancellationRequested();
        return PdfRenderer.Render(document);
    }

    private static double ApplyDesign(Document document, Section section, FormPdfDesign design, Color accent)
    {
        var compact = design.Style == FormPdfStyle.Compact;
        var margin = compact ? 1.4 : 2;
        section.PageSetup.LeftMargin = Unit.FromCentimeter(margin);
        section.PageSetup.RightMargin = Unit.FromCentimeter(margin);
        section.PageSetup.TopMargin = Unit.FromCentimeter(margin);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(margin);
        var title = document.Styles[StyleNames.Heading1]!.Font;
        title.Size = Unit.FromPoint(design.Style == FormPdfStyle.Modern ? 24 : compact ? 16 : 20);
        title.Color = accent;
        document.Styles[StyleNames.Heading2]!.Font.Color = accent;
        var body = document.Styles[StyleNames.Normal]!;
        body.Font.Size = Unit.FromPoint(compact ? 9 : 10);
        body.ParagraphFormat.SpaceAfter = Unit.FromPoint(compact ? 3 : 6);
        return 21 - 2 * margin;
    }

    private static Color ColorOf(string hex) => Color.FromRgb(byte.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
        byte.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
        byte.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    // El logo a la izquierda y el contacto a la derecha. El nombre va si no hay logo o si es casi cuadrado.
    private static void AddHeader(Section section, OrganizationLetterhead organization, double width, Color accent)
    {
        var table = section.AddTable();
        table.Rows.LeftIndent = Unit.Zero;
        var logo = organization.Logo;
        var picture = logo is null ? null : Encode(logo.Content.Bytes);
        var logoWidth = picture is null ? 0 : Math.Min(LogoMaxWidth, LogoMaxHeight * picture.Width / picture.Height);
        var logoColumn = picture is null ? 0 : logoWidth + LogoPadding;
        if (picture is not null) table.AddColumn(Unit.FromCentimeter(logoColumn));
        table.AddColumn(Unit.FromCentimeter((width - logoColumn) / 2));
        table.AddColumn(Unit.FromCentimeter((width - logoColumn) / 2)).Format.Alignment = ParagraphAlignment.Right;
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Center;
        row.BottomPadding = Unit.FromCentimeter(LogoPadding / 2);
        row.Borders.Bottom.Width = Unit.FromPoint(2);
        row.Borders.Bottom.Color = accent;
        if (picture is not null)
        {
            var image = row[0].AddImage(picture.Source);
            image.Width = Unit.FromCentimeter(logoWidth);
            image.LockAspectRatio = true;
            if (logo!.Plate is { } plate) row[0].Shading.Color = ColorOf(plate);
        }

        var next = picture is null ? 0 : 1;
        if (logo?.NeedsName != false) row[next].AddParagraph(organization.Name).Format.Font.Bold = true;
        if (organization.Contact is { Length: > 0 } contact) row[next + 1].AddParagraph(contact);
        section.AddParagraph();
    }

    private static void AddField(Section section, FormPdfField field, double width)
    {
        var label = section.AddParagraph(field.Label);
        label.Format.Font.Bold = true;
        label.Format.KeepWithNext = field.Values.Count != 0 || field.Table is not null || field.Images?.Count > 0;
        foreach (var value in field.Values) section.AddParagraph(value);
        if (field.Link is { } link)
            section.AddParagraph().AddHyperlink(link.Address.AbsoluteUri, HyperlinkType.Url).AddText(link.Label);
        if (field.Table is { } table) AddTable(section, table, width);
        foreach (var image in field.Images ?? []) AddImage(section, image, 8);
    }

    private static void AddTable(Section section, FormPdfTable input, double width)
    {
        // Repite el número de ítem para leer un bloque de muchas columnas en A4 sin cortar datos.
        foreach (var columns in Enumerable.Range(1, input.Headings.Count - 1).Chunk(ColumnsPerTable - 1))
        {
            int[] indexes = [0, .. columns];
            var table = section.AddTable();
            table.Borders.Width = Unit.FromPoint(0.4);
            table.Rows.LeftIndent = Unit.Zero;
            foreach (var ignored in indexes) table.AddColumn(Unit.FromCentimeter(width / indexes.Length));
            var heading = table.AddRow();
            heading.HeadingFormat = true;
            heading.Format.Font.Bold = true;
            heading.Shading.Color = Color.FromRgb(238, 241, 232);
            AddCells(heading, input.Headings, indexes);
            foreach (var values in input.Rows) AddCells(table.AddRow(), values, indexes);
        }
    }

    private static void AddCells(Row row, IReadOnlyList<string> values, int[] indexes)
    {
        for (var index = 0; index < indexes.Length; index++) row[index].AddParagraph(values[indexes[index]]);
    }

    private static void AddSignatures(Section section, IReadOnlyList<string> signatures, double width)
    {
        if (signatures.Count == 0) return;
        var table = section.AddTable();
        foreach (var ignored in signatures) table.AddColumn(Unit.FromCentimeter(width / signatures.Count));
        var row = table.AddRow();
        row.TopPadding = Unit.FromCentimeter(1.5);
        for (var index = 0; index < signatures.Count; index++)
        {
            var name = row[index].AddParagraph(signatures[index]);
            name.Format.Borders.Top.Width = Unit.FromPoint(0.6);
            name.Format.Alignment = ParagraphAlignment.Center;
        }
    }

    private static void AddFooter(Section section, string? text)
    {
        var footer = section.Footers.Primary;
        if (text is { Length: > 0 }) footer.AddParagraph(text);
        var page = footer.AddParagraph();
        page.Format.Alignment = ParagraphAlignment.Center;
        page.AddPageField();
    }

    private static void AddImage(Section section, byte[] bytes, double width)
    {
        var picture = Encode(bytes);
        var embedded = section.AddImage(picture.Source);
        embedded.Width = Unit.FromCentimeter(Math.Min(width, 9 * picture.Width / picture.Height));
        embedded.LockAspectRatio = true;
    }

    private static Picture Encode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var skiaStream = new SKManagedStream(stream, disposeManagedStream: false);
        using var codec = SKCodec.Create(skiaStream) ?? throw new InvalidDataException("The PDF image is not supported.");
        var info = codec.Info;
        var scale = Math.Min(1f, PictureSide / (float)Math.Max(info.Width, info.Height));
        var scaled = codec.GetScaledDimensions(scale);
        using var bitmap = new SKBitmap(new SKImageInfo(scaled.Width, scaled.Height));
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException("The PDF image cannot be read.");
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return new Picture("base64:" + Convert.ToBase64String(png.ToArray()), scaled.Width, scaled.Height);
    }

    private sealed record Picture(string Source, double Width, double Height);
}

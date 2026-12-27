using ArquitecturaBaseMultitenant.Infrastructure.Files;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

/// <summary>Cuándo se endereza un PNG: igual que en un navegador, y sin fallar por una anotación rota.</summary>
public sealed class PngOrientationTests
{
    private static readonly byte[] Png = PngTestFactory.Monochrome(4, 2);
    private static readonly byte[] EmptyText = [0, 0, 0, 0, .. "tEXt"u8, 0, 0, 0, 0];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_is_read_in_either_byte_order(bool bigEndian)
    {
        foreach (var origin in Enum.GetValues<SKEncodedOrigin>())
            Assert.Equal(origin, Read(With(PngTestFactory.Exif((ushort)origin, bigEndian))));
    }

    [Fact]
    public void The_first_one_before_the_pixels_wins()
    {
        // WithExif la pone apenas empieza el archivo: la última agregada queda primera.
        var two = PngTestFactory.WithExif(With(PngTestFactory.Exif(8)), PngTestFactory.Exif(6));

        Assert.Equal(SKEncodedOrigin.RightTop, Read(two));
        Assert.Equal(SKEncodedOrigin.TopLeft, Read(PngTestFactory.WithExif(Png, PngTestFactory.Exif(6), afterPixels: true)));
    }

    [Fact]
    public void Anything_odd_leaves_the_image_as_it_came()
    {
        var exif = PngTestFactory.Exif(6);
        var behindManyChunks = With(exif);
        for (var chunk = 0; chunk < 1_100; chunk++) behindManyChunks = [.. behindManyChunks[..33], .. EmptyText, .. behindManyChunks[33..]];
        (string Why, byte[] Png)[] odd =
        [
            ("está vacío", []),
            ("no es un PNG", [0xff, 0xd8, .. exif]),
            ("la anotación está vacía", With([])),
            ("falta la tabla", With(exif[..8])),
            ("la tabla está cortada", With(exif[..20])),
            ("no dice el orden de los bytes", With(Changed(exif, 0, (byte)'X', (byte)'X'))),
            ("la tabla empieza afuera", With(Changed(exif, 4, 0xff, 0xff, 0xff, 0xff))),
            ("la tabla empieza en el último byte", With(Changed(exif, 4, 25))),
            ("anota otra cosa", With(Changed(exif, 10, 0x0f, 0x01))),
            ("el valor es de otro tipo", With(Changed(exif, 12, 4))),
            ("trae más de un valor", With(Changed(exif, 14, 2))),
            ("la orientación es 0", With(PngTestFactory.Exif(0))),
            ("la orientación es 9", With(PngTestFactory.Exif(9))),
            ("empieza como la de un JPEG", With([.. "Exif\0\0"u8, .. exif])),
            ("pesa más de 64 KB", With([.. exif, .. new byte[64 * 1024]])),
            ("un trozo dice medir más que el archivo", Changed(With(exif), 33, 0xff, 0xff, 0xff, 0xff)),
            ("viene detrás de más de mil trozos", behindManyChunks),
        ];

        foreach (var (why, png) in odd) Assert.True(Read(png) == SKEncodedOrigin.TopLeft, $"Se giró y {why}.");
    }

    private static byte[] With(byte[] exif) => PngTestFactory.WithExif(Png, exif);

    private static byte[] Changed(byte[] source, int at, params byte[] values)
    {
        byte[] changed = [.. source];
        values.CopyTo(changed, at);
        return changed;
    }

    private static SKEncodedOrigin Read(byte[] bytes)
    {
        using var content = new MemoryStream(bytes);
        return PngOrientation.Read(content);
    }
}

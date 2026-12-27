using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Files;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

/// <summary>
/// Mide la memoria de todo el proceso, porque la de una imagen abierta es de Skia y el recolector de .NET no la ve. Por eso
/// corre sola, sin otra prueba al mismo tiempo.
/// </summary>
[CollectionDefinition("FileImageMemory", DisableParallelization = true)]
public sealed class FileImageMemoryTestsGroup;

[Collection("FileImageMemory")]
public sealed class FileImageMemoryTests
{
    // La imagen más grande que se admite, 32 Mi px, a cuatro bytes por píxel: 128 MB.
    private const int Width = 8_192;
    private const int Height = 4_096;
    private const long OneImage = 4L * Width * Height;
    private readonly FileContentInspector inspector = PdfInspectionTestFactory.CreateInspector();

    [Fact]
    public async Task The_largest_image_takes_one_copy_while_it_is_saved_and_nothing_afterwards()
    {
        // Entrelazada y de 16 bits, para abrirla Skia guarda además 256 MB propios: también tienen que estar sueltos al guardar.
        using var input = new MemoryStream(PngTestFactory.WithExif(PngTestFactory.Interlaced(Width, Height), PngTestFactory.Exif(6)));
        using var output = new SavingProbe();

        var before = PrivateMemory();
        var clean = await inspector.SanitizeImageAsync(input, output, ImageSanitization.KeepSize, TestContext.Current.CancellationToken);
        var after = PrivateMemory();

        Assert.NotNull(clean);
        var saving = output.WhileSaving - before;
        // El mínimo comprueba la medición: si no viera la imagen que está guardando, no serviría.
        Assert.True(saving is > OneImage / 2 and < OneImage * 3 / 2, $"Al empezar a guardar ocupaba {saving / 1_048_576} MB de más.");
        Assert.True(after - before < OneImage / 2, $"Al terminar quedaron {(after - before) / 1_048_576} MB ocupados.");
    }

    private static long PrivateMemory()
    {
        using var process = Process.GetCurrentProcess();
        return process.PrivateMemorySize64;
    }

    private sealed class SavingProbe : MemoryStream
    {
        internal long? WhileSaving { get; private set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            WhileSaving ??= PrivateMemory();
            base.Write(buffer, offset, count);
        }
    }
}

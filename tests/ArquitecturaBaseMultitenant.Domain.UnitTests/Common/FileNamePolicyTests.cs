using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Common;

public sealed class FileNamePolicyTests
{
    [Theory]
    [InlineData("Póster\u202etxt.exe", FileMediaTypes.Jpeg, "Póstertxt.jpg")]
    [InlineData("../Informe\r\n.exe", FileMediaTypes.Pdf, "Informe.pdf")]
    [InlineData("...", FileMediaTypes.ExcelOpenXml, "archivo.xlsx")]
    [InlineData("mis-datos.exe", "application/json", "mis-datos.json")]
    public void A_download_name_uses_the_verified_extension_and_omits_unsafe_characters(string requested, string mediaType, string expected) =>
        Assert.Equal(expected, FileNamePolicy.ForDownload(requested, mediaType, "archivo"));
}

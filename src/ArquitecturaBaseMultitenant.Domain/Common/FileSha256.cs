using System.Security.Cryptography;

namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>Decodifica un SHA-256 de archivos declarado como hexadecimal o como base64.</summary>
public static class FileSha256
{
    public static byte[]? Decode(string digest)
    {
        if (digest.Length is not (44 or TextLimits.FileSha256)) return null;
        try
        {
            var bytes = digest.Length == TextLimits.FileSha256 ? Convert.FromHexString(digest) : Convert.FromBase64String(digest);
            return bytes.Length == SHA256.HashSizeInBytes ? bytes : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>Topes técnicos de archivos por respuesta del canal.</summary>
public static class StructuredRecordFileLimits
{
    public const int Count = 10;
    public const long ByteLength = 100L * 1024 * 1024;
}

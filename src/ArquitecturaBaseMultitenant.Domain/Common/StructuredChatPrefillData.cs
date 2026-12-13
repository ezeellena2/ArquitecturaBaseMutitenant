namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>Datos de un mensaje estructurado que completan una pregunta de texto de un formulario.</summary>
public static class StructuredChatPrefillData
{
    public const string LocationAddress = "locationAddress";
    public const string ContactName = "contactName";
    public const string ContactPhone = "contactPhone";

    public static bool IsChatData(string data) => data is LocationAddress or ContactName or ContactPhone;
}

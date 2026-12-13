using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public enum FormCatalogProposalState
{
    Pending,
    Approved,
}

public enum FormCatalogProposalChannel
{
    [JsonStringEnumMemberName("home")] Home,
    [JsonStringEnumMemberName("whatsApp")] WhatsApp,
}

/// <summary>La procedencia sellada al crear el catálogo. El nombre se lee de la cuenta cuando se presenta.</summary>
public sealed record FormCatalogProposal(Guid? RequestedByUserId, FormCatalogProposalChannel Channel, DateTime RequestedAtUtc)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<FormCatalogProposalChannel>() },
    };

    internal string ToJson()
    {
        if (RequestedByUserId == Guid.Empty || !Enum.IsDefined(Channel) || RequestedAtUtc.Kind != DateTimeKind.Utc)
            throw new InvalidOperationException("Catalog proposal attribution must identify its origin and UTC instant.");
        return JsonSerializer.Serialize(this, JsonOptions);
    }

    public static FormCatalogProposal FromJson(string json) =>
        JsonSerializer.Deserialize<FormCatalogProposal>(json, JsonOptions)
            ?? throw new InvalidOperationException("The catalog proposal attribution is missing.");

    public override string ToString() => nameof(FormCatalogProposal);
}

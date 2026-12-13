using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.Json;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>Guardar el borrador de un formulario con la versión leída (E14, §5); responde 409 si otra persona guardó antes.</summary>
public sealed record UpdateFormDraftHttpRequest(string? Name, string? Prefix, FormAudience? Audience, string? SubmitLabel,
    IReadOnlyList<FormQuestionHttpInput>? Questions, IReadOnlyList<FormSectionTitleHttpInput>? Titles, uint? Version, bool? AppOnly = null)
{
    [JsonConverter(typeof(NormalizedClearableStringJsonConverter))]
    public string? OfferWhen { get; init; }

    private readonly FormReadingHttpInput? _reading;
    public FormReadingHttpInput? Reading
    {
        get => _reading;
        init
        {
            _reading = value;
            ReadingSupplied = true;
        }
    }

    internal bool ReadingSupplied { get; private init; }
    public bool? AutoLoad { get; init; }

    public override string ToString() => nameof(UpdateFormDraftHttpRequest);
}

using ArquitecturaBaseMultitenant.Application.Common.Text;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>El único dato que sale del borrador para sugerir coincidencias es el título.</summary>
public sealed record HelpdeskSimilarRequest(string? Title)
{
    public const int MinimumTitleLength = 3;
    public string? Title { get; } = TextNormalizer.Clean(Title);
    public override string ToString() => nameof(HelpdeskSimilarRequest);
}

using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>El listado «Formularios» (E14, §5): <c>sort</c> es name, questionCount, status o updatedAtUtc, con <c>-</c> delante el otro sentido (264).</summary>
public sealed record FormListHttpQuery(int? Page, int? PageSize, string? Sort, string? Search, FormStatusFilter? Status);

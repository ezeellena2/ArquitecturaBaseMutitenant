using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// El listado «Formularios» (E14 y E15, §5): <c>sort</c> es name, questionCount, status, updatedAtUtc, recordCount, lastRecordNumber
/// o lastRecordAtUtc, con <c>-</c> delante el otro sentido (264).
/// </summary>
public sealed record FormListHttpQuery(int? Page, int? PageSize, string? Sort, string? Search, FormStatusFilter? Status);

/// <summary>
/// El listado «Formularios» para quien solo tiene <c>formrecords.read</c> (<c>GET /api/organization/forms/overview</c>, E15):
/// <c>sort</c> es name, recordCount, lastRecordNumber o lastRecordAtUtc, con <c>-</c> delante el otro sentido (264).
/// </summary>
public sealed record FormOverviewHttpQuery(int? Page, int? PageSize, string? Sort, string? Search);

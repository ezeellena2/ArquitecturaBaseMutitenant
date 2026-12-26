using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// El listado «Formularios» (E14 y E15, §5): <c>sort</c> es name, questionCount, status, updatedAtUtc, recordCount, lastRecordNumber
/// o lastRecordAtUtc, con <c>-</c> delante el otro sentido (264). <c>status</c> es All (los activos), Published, Drafts o
/// Deactivated (E17), y <c>sort=status</c> pone los dados de baja al final.
/// </summary>
public sealed record FormListHttpQuery(int? Page, int? PageSize, string? Sort, string? Search, FormStatusFilter? Status,
    Guid? FolderId = null, bool? WithoutFolder = null);

/// <summary>
/// El listado «Formularios» para quien solo tiene <c>formrecords.read</c> (<c>GET /api/organization/forms/overview</c>, E15):
/// <c>sort</c> es name, recordCount, lastRecordNumber o lastRecordAtUtc, con <c>-</c> delante el otro sentido (264), y <c>status</c>,
/// Active por omisión o Deactivated (E17).
/// </summary>
public sealed record FormOverviewHttpQuery(int? Page, int? PageSize, string? Sort, string? Search, FormOverviewStatusFilter? Status,
    Guid? FolderId = null, bool? WithoutFolder = null);

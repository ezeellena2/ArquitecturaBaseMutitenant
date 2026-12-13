using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

public sealed record ApproveProposedCatalogHttpRequest([property: JsonRequired] uint Version);

using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>Resolver manualmente una publicación en <c>NeedsReview</c>: <c>Published</c> («Salió») o <c>NotPublished</c> («No salió», E14, 175).</summary>
public sealed record ResolveFormPublicationHttpRequest(FormPublicationResolutionOutcome? Outcome);

using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant.Controllers;

/// <summary>Expone el chat y el catálogo del Asistente para el acceso de Plataforma.</summary>
[Route("api/platform/assistant")]
[Tags("Assistant Platform")]
[Access(Access.Platform)]
[InstalledModuleRoute(AssistantApiModule.ChatRoute, InstalledModuleRouteCategory.PlatformChat)]
[HasPlatformPermission(PlatformPermissions.Assistant.Use)]
public sealed class PlatformAssistantController(IAssistantConversationService service, IAssistantAttachmentService attachments, IAssistantExportService exports,
    IAssistantCapabilityCatalogService catalog) : AssistantControllerBase(service, attachments, exports, catalog);

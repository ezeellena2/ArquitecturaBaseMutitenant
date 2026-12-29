using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant.Controllers;

/// <summary>Expone el chat y el catálogo del Asistente para el acceso personal.</summary>
[Route("api/me/assistant")]
[Tags("Assistant Consumer")]
[Access(Access.Consumer)]
[FeatureGate("assistant")]
public sealed class ConsumerAssistantController(IAssistantConversationService service, IAssistantAttachmentService attachments, IAssistantExportService exports,
    IAssistantCapabilityCatalogService catalog) : AssistantControllerBase(service, attachments, exports, catalog);

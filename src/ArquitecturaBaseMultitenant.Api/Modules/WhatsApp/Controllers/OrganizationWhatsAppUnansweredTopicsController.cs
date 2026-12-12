using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Controllers;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

[Route("api/organization/whatsapp/unanswered-topics")]
[Tags("WhatsApp Organization")]
[Access(Access.Business)]
[FeatureGate(RequirementType.All, WhatsAppFeature.Key, "assistant")]
[HasPermission(Permissions.WhatsApp.Manage)]
public sealed class OrganizationWhatsAppUnansweredTopicsController(IWhatsAppUnansweredTopicService service) : ConversationTopicsControllerBase(service);

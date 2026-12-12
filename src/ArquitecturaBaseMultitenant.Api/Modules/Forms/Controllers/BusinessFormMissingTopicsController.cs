using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Controllers;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

[Route("api/organization/forms/missing")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate(RequirementType.All, "forms", "assistant")]
[HasPermission(Permissions.Forms.Manage)]
public sealed class BusinessFormMissingTopicsController(IFormMissingTopicService service) : ConversationTopicsControllerBase(service);

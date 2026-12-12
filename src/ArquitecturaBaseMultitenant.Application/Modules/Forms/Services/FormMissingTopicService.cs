using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormMissingTopicService(IFormMissingTopicRepository topics, IUserDisplayNameReader names,
    IUserStatusReader users, ICurrentUser current, IRequestValidator validator, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<FormMissingTopicService> logger, IPermissionService permissions, ITenantContext tenant)
    : ConversationTopicService<FormMissingTopic>(topics, names, users, current, validator, unitOfWork, clock, logger,
        Error.NotFound("Forms.MissingTopic.NotFound", "Missing form topic not found."), permissions, tenant, Permissions.Forms.Manage), IFormMissingTopicService;

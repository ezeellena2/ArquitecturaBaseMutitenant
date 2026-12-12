using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppUnansweredTopicService(IConversationTopicRepository<WhatsAppUnansweredTopic> topics, IUserDisplayNameReader names,
    IUserStatusReader users, ICurrentUser current, IRequestValidator validator, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<WhatsAppUnansweredTopicService> logger)
    : ConversationTopicService<WhatsAppUnansweredTopic>(topics, names, users, current, validator, unitOfWork, clock, logger,
        Error.NotFound("WhatsApp.UnansweredTopic.NotFound", "Unanswered topic not found.")), IWhatsAppUnansweredTopicService;

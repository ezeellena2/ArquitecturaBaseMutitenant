using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppUnansweredTopicRepository(ApplicationDbContext database, ITenantContext tenant, IPrivacyKeyHasher keys)
    : ConversationTopicStore<WhatsAppUnansweredTopic, WhatsAppUnansweredTopicReporter>(database, tenant, keys,
        (topicId, hash) => new WhatsAppUnansweredTopicReporter(topicId, hash)), IWhatsAppUnansweredTopicRepository;

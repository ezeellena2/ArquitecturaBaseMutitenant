using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormMissingTopicRepository(ApplicationDbContext database, ITenantContext tenant, IPrivacyKeyHasher keys)
    : ConversationTopicRepository<FormMissingTopic, FormMissingTopicReporter>(database, tenant, keys,
        (topicId, hash) => new FormMissingTopicReporter(topicId, hash));

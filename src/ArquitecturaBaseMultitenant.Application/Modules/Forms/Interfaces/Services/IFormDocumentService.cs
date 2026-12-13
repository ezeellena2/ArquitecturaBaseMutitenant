using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

internal interface IFormDocumentService : IQueuedMessageConsumer<ReadFormDocument>, IQueuedMessageConsumer<ExtractFormDocument> { }

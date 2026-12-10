using ArquitecturaBaseMultitenant.Api.Uploads;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant;

internal sealed class AssistantUploadLimiter(IOptions<AssistantOptions> options) :
    UploadQueue(options.Value.Uploads.ConcurrencyLimit, options.Value.Uploads.QueueLimit, options.Value.Uploads.QueuePerOrganization);

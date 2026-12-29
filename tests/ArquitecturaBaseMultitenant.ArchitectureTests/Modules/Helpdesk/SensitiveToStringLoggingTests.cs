using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>El asunto, el detalle y lo que se busca en Soporte deben quedar fuera de los registros.</summary>
public sealed partial class SensitiveToStringLoggingTests
{
    [Theory]
    [InlineData(typeof(CreateHelpdeskRequestHttpRequest))]
    [InlineData(typeof(CreateHelpdeskRequest))]
    [InlineData(typeof(HelpdeskRequestsQuery))]
    [InlineData(typeof(OwnHelpdeskRequestsHttpQuery))]
    [InlineData(typeof(HelpdeskRequestsHttpQuery))]
    [InlineData(typeof(PlatformHelpdeskRequestsHttpQuery))]
    [InlineData(typeof(HelpdeskCreatedResponse))]
    [InlineData(typeof(HelpdeskRequestListItemResponse))]
    [InlineData(typeof(HelpdeskRequestDetailResponse))]
    [InlineData(typeof(PlatformHelpdeskRequestDetailResponse))]
    public void Helpdesk_searches_and_requests_keep_personal_content_out_of_logs(Type type) =>
        Assert.True(HasSafeToString(CreateWithSentinel(type), Sentinel), type.Name);
}

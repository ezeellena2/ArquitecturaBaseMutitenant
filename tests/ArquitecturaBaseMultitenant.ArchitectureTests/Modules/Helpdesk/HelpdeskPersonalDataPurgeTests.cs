using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.ArchitectureTests.Modules.Helpdesk;

/// <summary>SP-15. Un dato personal nuevo en Soporte requiere una decisión expresa sobre su conservación.</summary>
public sealed class HelpdeskPersonalDataPurgeTests
{
    [Fact]
    public void Account_links_and_organization_content_have_distinct_retention_owners()
    {
        string[] hints =
        [
            "Email", "Phone", "Destination", "Identifier", "IpAddress", "Address", "UserAgent", "UserName", "DisplayName",
            "FullName", "Contact", "Recipient", "ProviderKey", "Subject", "Protected", "UserId", "PeriodId", "AuthorId",
            "Title", "Description", "Text", "FileId", "TraceId", "CreatedBy", "ModifiedBy",
        ];
        var expected = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            // La baja limpia al autor. Los textos y capturas de la organización vencen con el pedido.
            ["tenant.HelpdeskRequests"] = ["AuthorId", "AuthorPeriodId", "Description", "LastTraceId", "Title"],
            ["tenant.HelpdeskMessages"] = ["AuthorId", "AuthorPeriodId", "Text"],
            ["tenant.HelpdeskFacts"] = [],
            ["tenant.HelpdeskRequestFiles"] = ["FileId"],
            ["tenant.HelpdeskVideoGrants"] = ["CompletedFileId", "PeriodId", "UserId"],
            ["tenant.HelpdeskVideoBlocks"] = [],
            ["platform.HelpdeskChatDrafts"] = ["ProtectedDraft", "UserId"],
            ["platform.HelpdeskTickets"] = ["Title"],
            ["platform.HelpdeskIncidents"] = [],
            ["tenant.HelpdeskIncidentSummaries"] = [],
            // La participación termina con el período. La autoría de los ajustes de Plataforma queda para auditoría.
            ["tenant.HelpdeskParticipants"] = ["PeriodId", "UserId"],
            ["tenant.HelpdeskNoticeDeliveries"] = ["PeriodId", "UserId"],
            ["tenant.HelpdeskNoticePreferences"] = ["PeriodId", "UserId"],
            ["platform.HelpdeskSettings"] = ["CreatedBy", "ModifiedBy"],
        };
        var actual = ArchitectureModel.EntityTypes().Where(entity => entity.ClrType.Namespace == typeof(HelpdeskRequest).Namespace)
            .GroupBy(entity => $"{entity.GetSchema()}.{entity.GetTableName()}", StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.SelectMany(PersonalDataPurgeTests.ColumnsOf)
                .Where(column => hints.Any(hint => column.Contains(hint, StringComparison.Ordinal)))
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), actual.Keys.Order(StringComparer.Ordinal));
        foreach (var pair in expected) Assert.Equal(pair.Value, actual[pair.Key]);

        Assert.Contains(QueuedMessageShapeTests.BuildApplicationAndModuleServices(), registration =>
            registration.ServiceType == typeof(IAccountDeletionParticipant)
            && registration.ImplementationType?.Name == "HelpdeskAccountDeletionParticipant");
    }
}

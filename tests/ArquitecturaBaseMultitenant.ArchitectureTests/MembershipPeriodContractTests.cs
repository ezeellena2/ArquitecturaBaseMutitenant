using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Profile;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// El período separa dos ingresos a la misma organización. Queda dentro del servidor y cada tabla que lo copia
/// declara quién limpia sus datos al salir, incluso si pertenece a un módulo.
/// </summary>
public sealed partial class MembershipPeriodContractTests
{
    // Tabla (esquema.nombre) → nombre completo del participante interno registrado. Members es el emisor.
    private static readonly Dictionary<string, string> Consumers = new(StringComparer.Ordinal);

    static MembershipPeriodContractTests()
    {
        Consumers.Add("tenant.NoticeEntries",
            "ArquitecturaBaseMultitenant.Application.Services.Notifications.NoticeEntriesMembershipEndParticipant");
        AddHelpdeskConsumers(Consumers);
        AddWhatsAppConsumers(Consumers);
    }

    static partial void AddWhatsAppConsumers(Dictionary<string, string> consumers);

    static partial void AddHelpdeskConsumers(Dictionary<string, string> consumers);

    [Fact]
    public void The_period_is_not_part_of_the_http_contract_or_the_profile()
    {
        var contract = File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json"));
        Assert.Contains("\"/api/me\"", contract, StringComparison.Ordinal);
        Assert.DoesNotContain("PeriodId", contract, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(typeof(MeResponse).GetProperties().Concat(typeof(OrganizationSummary).GetProperties()),
            property => property.Name.Contains("PeriodId", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_issuer_clears_the_period_on_removal_and_excludes_it_from_audit()
    {
        var period = typeof(Member).GetProperty(nameof(Member.PeriodId))!;
        Assert.True(period.IsDefined(typeof(NotAuditedAttribute), inherit: false));
        var member = Member.Invite(Guid.CreateVersion7());
        Assert.True(member.Activate(DateTime.UnixEpoch).IsSuccess);
        Assert.NotNull(member.PeriodId);
        Assert.True(member.Remove().IsSuccess);
        Assert.Null(member.PeriodId);
    }

    [Fact]
    public void Every_table_that_uses_membership_periods_names_a_registered_cleanup_participant()
    {
        var tables = ArchitectureModel.EntityTypes()
            .Where(entity => entity.GetTableName() is not null && PersonalDataPurgeTests.ColumnsOf(entity)
                .Any(column => column.Contains("PeriodId", StringComparison.OrdinalIgnoreCase)))
            .Select(entity => $"{entity.GetSchema()}.{entity.GetTableName()}")
            .ToHashSet(StringComparer.Ordinal);

        Assert.True(tables.Remove("tenant.Members"));
        Assert.Empty(tables.Except(Consumers.Keys, StringComparer.Ordinal));
        Assert.Empty(Consumers.Keys.Except(tables, StringComparer.Ordinal));

        var registrations = QueuedMessageShapeTests.BuildApplicationAndModuleServices()
            .Where(descriptor => descriptor.ServiceType == typeof(IMembershipEndParticipant) && !descriptor.IsKeyedService)
            .Select(descriptor => descriptor.ImplementationType?.FullName).OfType<string>().ToHashSet(StringComparer.Ordinal);
        Assert.All(Consumers.Values, participant => Assert.Contains(participant, registrations));
    }
}

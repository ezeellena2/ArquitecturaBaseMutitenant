using ArquitecturaBaseMultitenant.Domain.Notifications;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>El historial pertenece a la organización y al período, aun con dos decisiones a la misma hora.</summary>
public sealed class NoticeEntryConfigurationTests
{
    [Fact]
    public void Entries_are_private_per_period_without_a_foreign_key_to_the_central_membership()
    {
        using var context = ArchitectureModel.CreateContext();
        var entry = Assert.Single(context.Model.GetEntityTypes(), type => type.ClrType == typeof(NoticeEntry));
        Assert.Equal("tenant", entry.GetSchema());
        Assert.Equal("NoticeEntries", entry.GetTableName());
        Assert.Equal(["TenantId", "Id"], entry.FindPrimaryKey()!.Properties.Select(property => property.Name));
        Assert.Contains(entry.GetDeclaredQueryFilters(), filter => filter.Key == "Tenant");
        Assert.DoesNotContain(entry.GetForeignKeys(), key => key.Properties.Any(property => property.Name == "MembershipPeriodId"));
        Assert.False(entry.FindProperty("MembershipPeriodId")!.IsNullable);
        Assert.True(entry.FindProperty("ReadAtUtc")!.IsNullable);
        Assert.True(entry.FindProperty("SavedAtUtc")!.IsNullable);
    }

    [Fact]
    public void Event_identity_cursor_and_expiration_are_separate_indexes()
    {
        using var context = ArchitectureModel.CreateContext();
        var entry = Assert.Single(context.Model.GetEntityTypes(), type => type.ClrType == typeof(NoticeEntry));
        var indexes = entry.GetIndexes().Select(index => (index.IsUnique, Columns: string.Join(",", index.Properties.Select(p => p.Name))));
        Assert.Contains((true, "TenantId,MembershipPeriodId,Kind,OccurrenceId"), indexes);
        Assert.Contains((false, "TenantId,MembershipPeriodId,OccurredAtUtc,Id"), indexes);
        Assert.Contains((false, "ExpiresAtUtc"), indexes);
    }
}

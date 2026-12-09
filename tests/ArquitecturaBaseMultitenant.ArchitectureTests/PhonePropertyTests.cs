using System.Reflection;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Detecta teléfonos expuestos como <see cref="string"/> en tipos de dominio y entidades persistidas, incluidas propiedades
/// heredadas. Exige usar el value object <see cref="PhoneNumber"/> que garantiza E.164 canónico y mapeo <c>varchar(16)</c>
/// (<c>docs/rules/telefonos.md</c>, ADR 0077 §5, KAN-459).
/// </summary>
public sealed class PhonePropertyTests
{
    [Fact]
    public void Domain_types_and_persisted_entities_do_not_expose_bare_phone_strings()
    {
        var violations = CheckedTypes()
            .SelectMany(type => BarePhoneProperties(type)
                .Select(property => $"{type.FullName}.{property.Name}"))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void Detector_rejects_bare_phone_strings_and_accepts_value_object_and_external_channel_ids()
    {
        Assert.True(IsBarePhoneProperty(typeof(BarePhoneFixture).GetProperty(nameof(BarePhoneFixture.ContactPhone))!));
        Assert.True(IsBarePhoneProperty(typeof(BarePhoneFixture).GetProperty(nameof(BarePhoneFixture.MobilePhoneNumber))!));
        Assert.False(IsBarePhoneProperty(typeof(TypedPhoneFixture).GetProperty(nameof(TypedPhoneFixture.ContactPhone))!));
        Assert.False(IsBarePhoneProperty(typeof(TypedPhoneFixture).GetProperty(nameof(TypedPhoneFixture.PhoneNumberId))!));
        Assert.False(IsBarePhoneProperty(typeof(TypedPhoneFixture).GetProperty(nameof(TypedPhoneFixture.SentFromPhone))!));
    }

    [Fact]
    public void Detector_catches_inherited_bare_phone_properties_and_non_public_entity_properties()
    {
        Assert.Contains(BarePhoneProperties(typeof(InheritedPhoneFixture)),
            property => property.Name == nameof(InheritedPhoneBaseFixture.Phone));
        Assert.Contains(BarePhoneProperties(typeof(PrivatePhoneFixture)),
            property => property.Name == "PrimaryPhoneNumber");
    }

    private static IEnumerable<Type> CheckedTypes()
    {
        var domainTypes = typeof(PhoneNumber).Assembly.GetTypes()
            .Where(type => type.FullName?.StartsWith("ArquitecturaBaseMultitenant.Domain.", StringComparison.Ordinal) == true);
        var identityTypes = Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure").GetTypes()
            .Where(type => type.FullName?.StartsWith("ArquitecturaBaseMultitenant.Infrastructure.Identity.", StringComparison.Ordinal) == true);
        var mappedEntities = ArchitectureModel.EntityTypes().Select(entity => entity.ClrType);

        return domainTypes
            .Concat(identityTypes)
            .Concat(mappedEntities)
            .Distinct();
    }

    private static IEnumerable<PropertyInfo> BarePhoneProperties(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(IsBarePhoneProperty)
            .Where(property => !IsIdentityPhoneMirror(type, property));

    private static bool IsBarePhoneProperty(PropertyInfo property) =>
        property.PropertyType == typeof(string)
        && (property.Name.EndsWith("Phone", StringComparison.Ordinal)
            || property.Name.EndsWith("PhoneNumber", StringComparison.Ordinal));

    // AspNetUsers.PhoneNumber lo define Microsoft.AspNetCore.Identity y se mantiene solo como espejo sin índice único
    // del método principal en identity.LoginMethods (docs/rules/telefonos.md).
    private static bool IsIdentityPhoneMirror(Type type, PropertyInfo property) =>
        type.FullName == "ArquitecturaBaseMultitenant.Infrastructure.Identity.ApplicationUser"
        && property.DeclaringType?.Namespace == "Microsoft.AspNetCore.Identity"
        && property.Name == "PhoneNumber";

    private sealed class BarePhoneFixture
    {
        public string ContactPhone { get; } = string.Empty;

        public string? MobilePhoneNumber { get; }
    }

    private sealed class TypedPhoneFixture
    {
        public PhoneNumber? ContactPhone { get; }

        public string PhoneNumberId { get; } = string.Empty;

        public bool SentFromPhone { get; }
    }

    private class InheritedPhoneBaseFixture
    {
        public string Phone { get; } = string.Empty;
    }

    private sealed class InheritedPhoneFixture : InheritedPhoneBaseFixture;

    private sealed class PrivatePhoneFixture
    {
        internal string PrimaryPhoneNumber { get; } = string.Empty;
    }
}

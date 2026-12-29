using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Branding;

/// <summary>La lectura identifica al autor para su baja y la simulación usa el cálculo de la pantalla sin guardar.</summary>
public sealed class OrganizationBrandReadSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly BrandService _service = new();

    [Fact]
    public async Task Reading_requires_settings_read_and_marks_the_person_for_later_erasure()
    {
        var source = new OrganizationBrandReadSource(_service);
        var read = source.Capabilities.Single(item => item.Key == "org_brand");
        Assert.Equal(Access.Business, read.Access);
        Assert.Equal([Permissions.Settings.Read], read.Permissions);
        Assert.Equal(["GET api/organization/brand"], read.Routes);
        Assert.False(CapabilityArguments.IsValid(JsonSerializer.SerializeToElement(new { tenantId = Guid.NewGuid() }), read.Parameters));
        var result = (await source.ExecuteAsync(read, new(JsonSerializer.SerializeToElement(new { })), Ct)).Value;
        Assert.Equal(_service.Saved, Assert.IsType<CapabilityValue<OrganizationBrandResponse>>(result).Value);
        Assert.Equal(_service.Saved.SavedByUserId, Assert.Single(result.AssistantProjection!.Subjects).Id);
        Assert.DoesNotContain("SavedByUserId", JsonSerializer.Serialize(result.AssistantProjection.Data), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preview_returns_before_after_contrast_and_link_without_writing()
    {
        var source = new OrganizationBrandReadSource(_service);
        var preview = source.Capabilities.Single(item => item.Key == "org_brand_preview");
        Assert.Equal([Permissions.Settings.Manage], preview.Permissions);
        Assert.Empty(preview.Routes);
        var input = JsonSerializer.SerializeToElement(new { primary = "#FFD400", font = "poppins" });
        Assert.True(CapabilityArguments.IsValid(input, preview.Parameters));
        var result = (await source.ExecuteAsync(preview, new(input), Ct)).Value;
        var value = Assert.IsType<CapabilityValue<OrganizationBrandPreview>>(result).Value;
        Assert.Equal(_service.Saved.Colors, value.Before.Colors);
        Assert.Equal(_service.Saved.Colors.Menu, value.Colors.Menu);
        Assert.Equal("#FFD400", value.Colors.Primary);
        Assert.Equal("poppins", value.Font);
        Assert.Equal("/org/marca", value.Link);
        Assert.NotEmpty(value.Adjustments);
        Assert.Empty(result.AssistantProjection!.Subjects);
        Assert.True((await source.ExecuteAsync(preview, new(JsonSerializer.SerializeToElement(new { font = "Georgia" })), Ct)).IsFailure);
    }

    [Theory]
    [InlineData(CapabilityChannel.Assistant)]
    [InlineData(CapabilityChannel.Mcp)]
    [InlineData(CapabilityChannel.WhatsApp)]
    public async Task An_in_flight_read_is_not_delivered_after_revocation(CapabilityChannel channel)
    {
        var source = new OrganizationBrandReadSource(_service);
        foreach (var capability in source.Capabilities)
        {
            var scope = new RevokingScope(source, channel);
            var invoker = new CapabilityInvoker(scope, scope);
            Assert.True(await invoker.IsAvailableAsync(capability, Ct));
            var arguments = capability.Key == "org_brand" ? JsonSerializer.SerializeToElement(new { })
                : JsonSerializer.SerializeToElement(new { font = "inter" });
            var result = await invoker.InvokeAsync(capability, arguments, Ct);
            Assert.Equal(CapabilityErrors.NotAvailable.Code, result.Error.Code);
            Assert.False(await invoker.IsAvailableAsync(capability, Ct));
        }
    }

    private sealed class RevokingScope(IReadCapabilitySource source, CapabilityChannel channel)
        : ICapabilityCaller, ICapabilityReadOnlyScope
    {
        private bool _revoked;
        public Access? Access => Domain.Users.Access.Business;
        public CapabilityChannel Channel => channel;

        public Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId,
            CancellationToken cancellationToken) => Task.FromResult(!_revoked && access == Access && companyId is null);

        public Task<IReadOnlySet<Guid>?> PermittedCompanyIdsAsync(Access? access, IReadOnlyList<string> permissions,
            string? module, CancellationToken cancellationToken) => Task.FromResult<IReadOnlySet<Guid>?>(null);

        public async Task<TResult> RunAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> work,
            CancellationToken cancellationToken) where TService : notnull
        {
            IEnumerable<IReadCapabilitySource> sources = [source];
            var result = await work((TService)sources, cancellationToken);
            _revoked = true;
            return result;
        }

        public bool IsStatementTimeout(Exception exception) => false;
    }

    private sealed class BrandService : IOrganizationBrandService
    {
        public OrganizationBrandResponse Saved { get; } = new(Guid.CreateVersion7(), 5,
            new("#112233", "#FFFFFF", null, null, null, null), "inter", [], DateTime.UnixEpoch, "Lucía", [])
        { SavedByUserId = Guid.CreateVersion7() };

        public Task<Result<OrganizationBrandResponse>> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(Saved));

        public Task<Result<UpdateOrganizationBrandResponse>> UpdateAsync(UpdateOrganizationBrandRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

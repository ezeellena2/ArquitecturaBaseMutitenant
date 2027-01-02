using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Capabilities;

/// <summary>
/// Verifica las reglas de canal, exposición, seguridad de <c>PlatformWithoutPeople</c> y alcance por empresa en
/// <see cref="CapabilityInvoker"/> (Base de IA, E1a).
/// </summary>
public sealed class CapabilityInvokerTests
{
    private static readonly JsonElement EmptyArgs = JsonSerializer.SerializeToElement(new { });
    private static readonly Guid CompanyA = Guid.CreateVersion7();
    private static readonly Guid CompanyB = Guid.CreateVersion7();
    private static readonly Guid PersonId = Guid.CreateVersion7();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(CapabilityChannel.Mcp, CapabilityExposureKind.Person, Access.Business, false)]
    [InlineData(CapabilityChannel.WhatsApp, CapabilityExposureKind.Person, Access.Consumer, false)]
    [InlineData(CapabilityChannel.WhatsApp, CapabilityExposureKind.Person, Access.Business, true)]
    [InlineData(CapabilityChannel.Assistant, CapabilityExposureKind.Person, Access.Consumer, true)]
    [InlineData(CapabilityChannel.WhatsApp, CapabilityExposureKind.Platform, Access.Platform, false)]
    [InlineData(CapabilityChannel.Mcp, CapabilityExposureKind.Platform, Access.Platform, false)]
    [InlineData(CapabilityChannel.Assistant, CapabilityExposureKind.Platform, Access.Platform, true)]
    [InlineData(CapabilityChannel.WhatsApp, CapabilityExposureKind.PlatformWithoutPeople, Access.Platform, true)]
    [InlineData(CapabilityChannel.Mcp, CapabilityExposureKind.PlatformWithoutPeople, Access.Platform, true)]
    public async Task Excluded_channel_neither_lists_nor_executes_a_capability(CapabilityChannel channel,
        CapabilityExposureKind exposureKind, Access access, bool expectedAllowed)
    {
        var exposure = exposureKind switch
        {
            CapabilityExposureKind.Organization => CapabilityExposure.Organization,
            CapabilityExposureKind.Person => CapabilityExposure.Person,
            CapabilityExposureKind.Platform => CapabilityExposure.Platform,
            _ => CapabilityExposure.PlatformWithoutPeople,
        };
        var read = new ReadCapability("probe_read", 1, access, [], null, [])
        {
            Exposure = exposure,
            Routes = [],
            Screen = null,
        };
        var executed = false;
        var caller = new FakeCaller(access, channel);
        var invoker = new CapabilityInvoker(caller, new FakeReadOnlyScope());

        Assert.Equal(expectedAllowed, await invoker.IsAvailableAsync(read, Ct));
        var listed = await invoker.ListAvailableAsync([read], item => item, Ct);
        Assert.Equal(expectedAllowed ? 1 : 0, listed.Count);

        var result = await invoker.InvokeAsync<CapabilityData>(read, EmptyArgs, (_, _) =>
        {
            executed = true;
            return Task.FromResult(Result.Success<CapabilityData>(CapabilityValue.Of("ok")));
        }, Ct);

        Assert.Equal(expectedAllowed, executed);
        Assert.Equal(expectedAllowed, result.IsSuccess);
        if (!expectedAllowed) Assert.Equal(CapabilityErrors.NotAvailableCode, result.Error.Code);
    }

    [Fact]
    public async Task Explicit_channel_exclusion_via_Without_blocks_listing_and_execution()
    {
        var read = new ReadCapability("org_web_only", 1, Access.Business, [], null, [])
        {
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.WhatsApp, "Solo en la app."),
            Routes = [],
            Screen = "business.home",
        };
        var whatsApp = new CapabilityInvoker(new FakeCaller(Access.Business, CapabilityChannel.WhatsApp), new FakeReadOnlyScope());
        var assistant = new CapabilityInvoker(new FakeCaller(Access.Business, CapabilityChannel.Assistant), new FakeReadOnlyScope());

        Assert.False(await whatsApp.IsAvailableAsync(read, Ct));
        Assert.Empty(await whatsApp.ListAvailableAsync([read], item => item, Ct));
        var blocked = await whatsApp.InvokeAsync<CapabilityData>(read, EmptyArgs,
            (_, _) => Task.FromResult(Result.Success<CapabilityData>(CapabilityValue.Of("ok"))), Ct);
        Assert.True(blocked.IsFailure);
        Assert.Equal(CapabilityErrors.NotAvailableCode, blocked.Error.Code);
        Assert.Equal("Solo en la app.", read.Exposure.ExclusionReason(CapabilityChannel.WhatsApp, Access.Business));

        Assert.True(await assistant.IsAvailableAsync(read, Ct));
        var allowed = await assistant.InvokeAsync<CapabilityData>(read, EmptyArgs,
            (_, _) => Task.FromResult(Result.Success<CapabilityData>(CapabilityValue.Of("ok"))), Ct);
        Assert.True(allowed.IsSuccess);
    }

    [Theory]
    [InlineData(CapabilityChannel.WhatsApp)]
    [InlineData(CapabilityChannel.Mcp)]
    public async Task PlatformWithoutPeople_rejects_annotated_subjects_outside_assistant_and_allows_without_subjects(
        CapabilityChannel channel)
    {
        var read = new ReadCapability("platform_status_probe", 1, Access.Platform, [], null, [])
        {
            Exposure = CapabilityExposure.PlatformWithoutPeople,
            Routes = [],
            Screen = "platform.organizations",
        };
        var invoker = new CapabilityInvoker(new FakeCaller(Access.Platform, channel), new FakeReadOnlyScope());

        var leakyByUser = await invoker.InvokeAsync<CapabilityData>(read, EmptyArgs,
            (_, _) => Task.FromResult(Result.Success<CapabilityData>(
                CapabilityValue.Of("raw", new CapabilityAssistantProjection(new { count = 1 }, [PersonId])))), Ct);
        Assert.True(leakyByUser.IsFailure);
        Assert.Equal(CapabilityErrors.NotAvailableCode, leakyByUser.Error.Code);

        var leakyByMember = await invoker.InvokeAsync<CapabilityData>(read, EmptyArgs,
            (_, _) => Task.FromResult(Result.Success<CapabilityData>(
                CapabilityValue.Of("raw", new CapabilityAssistantProjection(new { count = 1 },
                    [CapabilitySubject.Member(Guid.CreateVersion7(), "invitado@example.test")])))), Ct);
        Assert.True(leakyByMember.IsFailure);
        Assert.Equal(CapabilityErrors.NotAvailableCode, leakyByMember.Error.Code);

        var clean = await invoker.InvokeAsync<CapabilityData>(read, EmptyArgs,
            (_, _) => Task.FromResult(Result.Success<CapabilityData>(
                CapabilityValue.Of("raw", new CapabilityAssistantProjection(new { count = 1 }, Array.Empty<Guid>())))), Ct);
        Assert.True(clean.IsSuccess);
    }

    [Fact]
    public async Task Company_scoped_report_restricts_permitted_companies_and_rejects_unpermitted_filter()
    {
        var dataset = new ReportDatasetDefinition
        {
            Key = "company_members_probe",
            Version = 1,
            Access = Access.Business,
            Permissions = [Permissions.Company.Members.Read],
            Exposure = CapabilityExposure.Organization,
            Routes = [],
            Screen = "business.companies.members",
            CompanyDimension = "company",
            Dimensions = [ReportDimension.Choice("company", ReportDimensionType.Uuid)],
            Metrics = [new("count", ReportMetricKind.Count)],
        };
        var caller = new FakeCaller(Access.Business, CapabilityChannel.Assistant) { PermittedCompanies = [CompanyA] };
        var invoker = new CapabilityInvoker(caller, new FakeReadOnlyScope());

        // Sin filtro por empresa: pasa PermittedCompanyIds = { CompanyA } para que CompanyB nunca sume ni agrupe.
        ReportRun? captured = null;
        var unfiltered = await invoker.InvokeReportAsync(dataset,
            new ReportQuery(dataset.Key, 1, [], [], [new("count")], []),
            new ReportRun(100),
            (run, _) =>
            {
                captured = run;
                var rows = new (Guid CompanyId, int Count)[] { (CompanyA, 3), (CompanyB, 7) }
                    .Where(row => run.PermittedCompanyIds is null || run.PermittedCompanyIds.Contains(row.CompanyId))
                    .Sum(row => row.Count);
                return Task.FromResult(Result.Success(new ReportResult(
                    [new("count", ReportColumnType.Number, "count")], [[(decimal)rows]], 1, false, [])));
            }, Ct);

        Assert.True(unfiltered.IsSuccess);
        Assert.NotNull(captured?.PermittedCompanyIds);
        Assert.Equal([CompanyA], captured!.PermittedCompanyIds);
        Assert.Equal(3m, unfiltered.Value.Rows[0][0]);

        // Filtro explícito por empresa ajena al permiso: Company.NotFound sin correr la consulta.
        var executedForeign = false;
        var foreign = await invoker.InvokeReportAsync(dataset,
            new ReportQuery(dataset.Key, 1, [new("company", ReportFilterOperator.Eq, Value: CompanyB.ToString("D"))],
                [], [new("count")], []),
            new ReportRun(100),
            (_, _) => { executedForeign = true; return Task.FromResult(Result.Failure<ReportResult>(CapabilityErrors.NotAvailable)); }, Ct);

        Assert.False(executedForeign);
        Assert.True(foreign.IsFailure);
        Assert.Equal(CompanyErrors.NotFoundCode, foreign.Error.Code);

        // Permiso revocado a mitad de ejecución: corta en la reautorización posterior.
        var revoked = await invoker.InvokeReportAsync(dataset,
            new ReportQuery(dataset.Key, 1, [], [], [new("count")], []),
            new ReportRun(100),
            (_, _) =>
            {
                caller.PermittedCompanies = [];
                return Task.FromResult(Result.Success(new ReportResult(
                    [new("count", ReportColumnType.Number, "count")], [[3m]], 1, false, [])));
            }, Ct);

        Assert.True(revoked.IsFailure);
        Assert.Equal(CapabilityErrors.NotAvailableCode, revoked.Error.Code);
    }

    [Theory]
    [InlineData(Access.Business, CapabilityChannel.WhatsApp)]
    [InlineData(Access.Consumer, CapabilityChannel.WhatsApp)]
    [InlineData(Access.Business, CapabilityChannel.Mcp)]
    [InlineData(Access.Business, CapabilityChannel.Assistant)]
    [InlineData(Access.Consumer, CapabilityChannel.Assistant)]
    public async Task Platform_job_reads_are_unknown_even_by_key_outside_platform(Access access, CapabilityChannel channel)
    {
        var invoker = new CapabilityInvoker(new FakeCaller(access, channel), new FakeReadOnlyScope());
        var reads = new PlatformJobReadSource(null!, null!, null!, TimeProvider.System).Capabilities;
        Assert.Empty(await invoker.ListAvailableAsync(reads, read => read, Ct));
        foreach (var read in reads)
        {
            var arguments = read.Key == "platform_job"
                ? JsonSerializer.SerializeToElement(new { jobId = "rate-limit.counter-cleanup" }) : EmptyArgs;
            var result = await invoker.InvokeAsync<CapabilityData>(read, arguments,
                (_, _) => throw new InvalidOperationException("No debe leer datos de Plataforma."), Ct);
            Assert.Equal(CapabilityErrors.NotAvailableCode, result.Error.Code);
        }
    }

    [Theory]
    [InlineData(CapabilityChannel.Assistant, 0)]
    [InlineData(CapabilityChannel.Assistant, 1)]
    [InlineData(CapabilityChannel.Assistant, 2)]
    [InlineData(CapabilityChannel.Mcp, 0)]
    [InlineData(CapabilityChannel.Mcp, 1)]
    [InlineData(CapabilityChannel.Mcp, 2)]
    public async Task Missing_company_uses_only_an_unambiguous_authorized_company(CapabilityChannel channel, int count)
    {
        var caller = new FakeCaller(Access.Business, channel)
        {
            PermittedCompanies = [.. new[] { CompanyA, CompanyB }.Take(count)],
        };
        var invoker = new CapabilityInvoker(caller, new FakeReadOnlyScope(), new CompanyActivityReader(CompanyA, CompanyB, Guid.CreateVersion7()));
        var read = new ReadCapability("org_company_probe", 1, Access.Business, [Permissions.Company.Members.Read], null,
            [new("companyId", "uuid", true), CapabilityParameter.Page])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = [],
            Screen = null,
        };
        var calls = 0;
        Task<Result<CapabilityData>> Execute(CapabilityArguments args, CancellationToken ct)
        {
            calls++;
            Assert.Equal(CompanyA, args.Id("companyId"));
            Assert.Equal(2, args.Page);
            return Task.FromResult(Result.Success<CapabilityData>(CapabilityValue.Of("ok")));
        }

        var missing = await invoker.InvokeAsync(read, JsonSerializer.SerializeToElement(new { page = 2 }), Execute, Ct);
        Assert.Equal(count == 1, missing.IsSuccess);
        if (count == 0) Assert.Equal(CapabilityErrors.NotAvailableCode, missing.Error.Code);
        if (count == 2)
        {
            Assert.Equal(CapabilityErrors.CompanyRequiredCode, missing.Error.Code);
            Assert.NotNull(missing.Error.Metadata);
            var choices = Assert.IsAssignableFrom<IReadOnlyList<CapabilityCompanyChoice>>(missing.Error.Metadata["choices"]);
            Assert.Equal([CompanyA, CompanyB], choices.Select(choice => choice.Id));
        }

        var foreign = await invoker.InvokeAsync(read, JsonSerializer.SerializeToElement(new { companyId = Guid.CreateVersion7() }), Execute, Ct);
        Assert.Equal(count == 0 ? CapabilityErrors.NotAvailableCode : CompanyErrors.NotFound.Code, foreign.Error.Code);
        Assert.Null(foreign.Error.Metadata);
        var invalid = await invoker.InvokeAsync(read, JsonSerializer.SerializeToElement(new { page = 0 }), Execute, Ct);
        Assert.Equal(CapabilityErrors.NotAvailableCode, invalid.Error.Code);
        Assert.Equal(count == 1 ? 1 : 0, calls);
    }

    [Theory]
    [InlineData(CapabilityChannel.Assistant)]
    [InlineData(CapabilityChannel.Mcp)]
    public async Task Every_module_is_required_for_discovery_execution_and_delivery(CapabilityChannel channel)
    {
        var caller = new FakeCaller(Access.Business, channel) { Disabled = "assistant" };
        var invoker = new CapabilityInvoker(caller, new FakeReadOnlyScope());
        var read = new ReadCapability("org_chat_probe", 1, Access.Business, [], "whatsapp", [])
        {
            AlsoRequires = ["assistant"],
            Exposure = CapabilityExposure.Organization,
            Routes = [],
            Screen = null,
        };
        var calls = 0;
        Task<Result<CapabilityData>> Execute(CapabilityArguments args, CancellationToken ct)
        {
            calls++;
            caller.Disabled = "assistant";
            return Task.FromResult(Result.Success<CapabilityData>(CapabilityValue.Of("ok")));
        }
        Assert.Empty(await invoker.ListAvailableAsync([read], item => item, Ct));
        var blocked = await invoker.InvokeAsync(read, EmptyArgs, Execute, Ct);
        Assert.Equal(CapabilityErrors.NotAvailableCode, blocked.Error.Code);
        Assert.Equal(0, calls);
        caller.Disabled = null;
        Assert.True(await invoker.IsAvailableAsync(read, Ct));
        var revoked = await invoker.InvokeAsync(read, EmptyArgs, Execute, Ct);
        Assert.Equal(CapabilityErrors.NotAvailableCode, revoked.Error.Code);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Unversioned_reads_select_once_before_authorization_and_do_not_fall_back()
    {
        var caller = new FakeCaller(Access.Business, CapabilityChannel.Assistant);
        var invoker = new CapabilityInvoker(caller, new FakeReadOnlyScope());
        var first = new ReadCapability("org_demo", 1, Access.Business, [], null, [])
        {
            Exposure = CapabilityExposure.Organization,
            Screen = "business.forms",
            Routes = [],
        };
        var second = first with { Version = 2, Permissions = ["denied"] };
        var selected = invoker.LatestForChannel(new[] { first, second }, item => item);
        Assert.Equal(second, Assert.Single(selected));
        Assert.Empty(await invoker.ListAvailableAsync(selected, item => item, Ct));
        Assert.True(await invoker.IsAvailableAsync(first, Ct));
        var excluded = second with { Exposure = second.Exposure.Without(CapabilityChannel.Assistant, "Prueba de canal") };
        Assert.Equal(first, Assert.Single(invoker.LatestForChannel(new[] { excluded, first }, item => item)));
        Assert.Throws<ArgumentException>(() => invoker.LatestForChannel(new[] { first, first }, item => item));
    }

    private sealed class FakeCaller(Access access, CapabilityChannel channel) : ICapabilityCaller
    {
        public string? Disabled { get; set; }
        public HashSet<Guid>? PermittedCompanies { get; set; }

        public Access? Access => access;

        public CapabilityChannel Channel => channel;

        public Task<bool> CanInvokeAsync(Access? requestedAccess, IReadOnlyList<string> permissions, string? module,
            Guid? companyId, CancellationToken cancellationToken)
        {
            if (permissions.Contains("denied", StringComparer.Ordinal)) return Task.FromResult(false);
            if (requestedAccess is not null && requestedAccess != access) return Task.FromResult(false);
            if (module is not null && module == Disabled) return Task.FromResult(false);
            if (companyId is { } cid && PermittedCompanies is not null)
                return Task.FromResult(PermittedCompanies.Contains(cid));
            if (permissions.Any(Permissions.CompanyScoped.Contains) && PermittedCompanies is { Count: 0 })
                return Task.FromResult(false);
            return Task.FromResult(true);
        }

        public Task<IReadOnlySet<Guid>?> PermittedCompanyIdsAsync(Access? requestedAccess, IReadOnlyList<string> permissions,
            string? module, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<Guid>?>(PermittedCompanies is null ? null : new HashSet<Guid>(PermittedCompanies));
    }

    private sealed class FakeReadOnlyScope : ICapabilityReadOnlyScope
    {
        public Task<TResult> RunAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> work,
            CancellationToken cancellationToken) where TService : notnull =>
            throw new NotSupportedException();

        public bool IsStatementTimeout(Exception exception) => false;
    }
}

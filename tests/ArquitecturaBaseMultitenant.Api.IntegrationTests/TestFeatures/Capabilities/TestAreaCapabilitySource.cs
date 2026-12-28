using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Capabilities;

/// <summary>
/// Área inventada con una consulta personal y otra de organización. Solo la de organización se publica
/// en MCP y depende de un módulo opcional. El motor no conoce ninguna de las dos.
/// </summary>
internal sealed class TestAreaCapabilitySource : IReadCapabilitySource, IAssistantScreenSource, IFeatureDefinitionContributor
{
    internal const string ModuleKey = "testwidgets";
    internal const string ReadKey = "org_test_widgets";
    internal const string McpToolName = "org_test_widgets_v1";
    internal const string ScreenKey = "business.test.widgets";

    public IReadOnlyList<FeatureDefinition> Definitions { get; } =
        [new FeatureDefinition(ModuleKey, FeatureScope.Business, DefaultEnabled: false)];

    public ResourceManager Texts { get; } = new TestAreaResourceManager();

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(ReadKey, 1, Access.Business, [Permissions.Roles.Read], ModuleKey, [new("widgetId", "uuid")])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = [],
            Screen = ScreenKey,
        },
        new("my_test_widgets", 1, Access.Consumer, [], null, [])
        {
            Exposure = CapabilityExposure.Person,
            Routes = [],
            Screen = null,
        },
    ];

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new(ScreenKey, Access.Business, "/org/test-widgets/{id}")
        {
            Module = ModuleKey,
            Permissions = [Permissions.Roles.Read],
            Record = new("widget", ReadKey, 1, "widgetId"),
        },
    ];

    public Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        var payload = new
        {
            widgetId = arguments.Id("widgetId")?.ToString("D") ?? "all",
            items = new[] { new { code = "W-01", title = "Widget de prueba" } },
            totalCount = 1,
            hasNext = false,
            partial = false,
        };
        return Task.FromResult(Result.Success<CapabilityData>(
            CapabilityValue.Of(payload, new CapabilityAssistantProjection(payload, Array.Empty<CapabilitySubject>()))));
    }

    internal static async Task SetModuleAsync(IServiceProvider rootServices, Guid tenantId, bool enabled, CancellationToken ct)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async innerCt =>
        {
            var repo = services.GetRequiredService<ITenantFeatureRepository>();
            await repo.LockAsync(tenantId, ModuleKey, innerCt);
            var existing = await services.GetRequiredService<ApplicationDbContext>().TenantFeatures
                .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.FeatureKey == ModuleKey && row.Source == TenantFeatureSource.Manual, innerCt);
            if (existing is null)
                repo.Add(TenantFeature.Create(tenantId, ModuleKey, enabled, TenantFeatureSource.Manual, null).Value);
            else
            {
                existing.Update(enabled, TenantFeatureSource.Manual, null);
                repo.MarkUpdated(existing);
            }
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, tenantId, "Prueba IA-04",
                services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess);
    }

    private sealed class TestAreaResourceManager : ResourceManager
    {
        private static readonly Dictionary<string, string> Spanish = new(StringComparer.Ordinal)
        {
            [$"Module.{ModuleKey}.Name"] = "Widgets de prueba",
            [$"Module.{ModuleKey}.Description"] = "Consultá los widgets de tu organización.",
            [$"Module.{ModuleKey}.WhenOff"] = "No podés consultar widgets.",
            [$"Read.{ReadKey}@1.Description"] = "Lista los widgets del área de prueba.",
            ["Read.my_test_widgets@1.Description"] = "Lista mis widgets de prueba.",
            ["Read.my_test_widgets@1.Subject"] = "mis widgets",
            ["Read.my_test_widgets@1.Example"] = "¿Cuáles son mis widgets?",
            [$"Read.{ReadKey}@1.Subject"] = "widgets de prueba",
            [$"Read.{ReadKey}@1.Example"] = "¿Qué widgets de prueba hay?",
            [$"Read.{ReadKey}@1.Param.widgetId"] = "Identificador de un widget específico.",
            [$"Screen.{ScreenKey}.Name"] = "Widgets de prueba",
            [$"Screen.{ScreenKey}.Ask.1"] = "¿Qué tiene este widget?",
        };

        private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
        {
            [$"Module.{ModuleKey}.Name"] = "Test widgets",
            [$"Module.{ModuleKey}.Description"] = "View your organization’s widgets.",
            [$"Module.{ModuleKey}.WhenOff"] = "You can’t view widgets.",
            [$"Read.{ReadKey}@1.Description"] = "Lists widgets from the test area.",
            ["Read.my_test_widgets@1.Description"] = "Lists my test widgets.",
            ["Read.my_test_widgets@1.Subject"] = "my widgets",
            ["Read.my_test_widgets@1.Example"] = "Which widgets are mine?",
            [$"Read.{ReadKey}@1.Subject"] = "test widgets",
            [$"Read.{ReadKey}@1.Example"] = "Which test widgets exist?",
            [$"Read.{ReadKey}@1.Param.widgetId"] = "Identifier of a specific widget.",
            [$"Screen.{ScreenKey}.Name"] = "Test widgets",
            [$"Screen.{ScreenKey}.Ask.1"] = "What is inside this widget?",
        };

        public override string? GetString(string name, CultureInfo? culture)
        {
            var isEnglish = culture is not null && culture.TwoLetterISOLanguageName.Equals("en", StringComparison.OrdinalIgnoreCase);
            return (isEnglish ? English : Spanish).GetValueOrDefault(name);
        }
    }
}

using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// Las lecturas del catálogo (ADR 0074, KAN-335 B2): cada <c>ReadSource</c> registrado una vez, las claves sin
/// repetirse y cada parámetro con un tipo del esquema cerrado.
/// </summary>
public sealed class ReadCapabilityCatalogTests
{
    private static readonly string[] ParameterTypes = ["integer", "boolean", "uuid", "utc", "month", "string", "object", "array"];

    [Fact]
    public void Every_read_source_is_registered_once_and_no_source_is_left_out()
    {
        var declared = typeof(AssistantModule).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && type.IsAssignableTo(typeof(IReadCapabilitySource))).ToArray();
        var registered = Registered().Select(descriptor => descriptor.ImplementationType).ToArray();

        Assert.All(registered, Assert.NotNull);
        Assert.Equal(registered.Length, registered.Distinct().Count());
        Assert.Equal(declared.Select(type => type.FullName).Order(StringComparer.Ordinal), registered.Select(type => type!.FullName).Order(StringComparer.Ordinal));
        Assert.All(declared, type => Assert.EndsWith("ReadSource", type.Name, StringComparison.Ordinal));
    }

    [Fact]
    public void The_catalog_has_the_reads_with_their_keys_access_and_typed_parameters()
    {
        var capabilities = Registered().SelectMany(descriptor => Instance(descriptor.ImplementationType!).Capabilities).ToArray();

        Assert.Equal(capabilities.Length, capabilities.Select(capability => (capability.Key, capability.Version)).Distinct().Count());
        Assert.Equal(46, capabilities.Count(capability => capability.Access == Access.Business));
        Assert.Equal(20, capabilities.Count(capability => capability.Access == Access.Platform));
        Assert.Equal(3, capabilities.Count(capability => capability.Access == Access.Consumer));
        Assert.Single(capabilities, capability => capability.Key == "help_article" && capability.Access is null);
        Assert.Single(capabilities, capability => capability.Key == "assistant_catalog" && capability.Access is null);
        Assert.Equal(
            ["assistant_catalog", "help_article", "my_account", "my_approvals", "my_helpdesk_messages", "my_helpdesk_request", "my_helpdesk_requests", "my_interactions", "my_notices", "my_organizations", "my_submissions", "org_assistant_usage", "org_audit", "org_brand", "org_brand_preview", "org_companies", "org_company", "org_company_members",
             "org_find_person", "org_form", "org_form_catalog", "org_form_catalogs", "org_form_documents", "org_form_folder", "org_form_folder_menu", "org_form_folders", "org_form_lifecycle",
             "org_form_missing_topics", "org_form_record", "org_form_record_columns", "org_form_record_search", "org_form_records_overview", "org_form_settings", "org_forms", "org_helpdesk_limits", "org_helpdesk_request", "org_helpdesk_requests", "org_invitations",
             "org_modules", "org_pending", "org_role_members", "org_roles", "org_user", "org_users", "org_whatsapp_assistants", "org_whatsapp_attention",
             "org_whatsapp_settings", "org_whatsapp_teams", "org_whatsapp_unanswered_topics", "platform_account", "platform_accounts", "platform_assistant_usage",
             "platform_find_organization", "platform_helpdesk_requests", "platform_helpdesk_settings", "platform_helpdesk_summary", "platform_job", "platform_jobs", "platform_module_prices", "platform_module_requests", "platform_modules", "platform_organization", "platform_organization_limits", "platform_organization_modules", "platform_organizations", "platform_queues",
             "platform_recoveries", "platform_security", "platform_stuck_work"],
            capabilities.Select(capability => capability.Key).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.All(capabilities, capability =>
        {
            if (capability.Key is "org_form_record" or "org_form_record_search" or "org_modules")
                Assert.Contains(capability.Version, new[] { 1, 2 });
            else Assert.Equal(1, capability.Version);
            Assert.Equal(capability.Parameters.Count, capability.Parameters.Select(parameter => parameter.Name).Distinct(StringComparer.Ordinal).Count());
            Assert.All(capability.Parameters, AssertParameter);
            var schema = CapabilitySchema.Of(capability.Parameters);
            Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
            var fields = schema.GetProperty("properties");
            Assert.False(fields.TryGetProperty("userId", out _));
            Assert.False(fields.TryGetProperty("tenantId", out _));
            Assert.False(fields.TryGetProperty("url", out _));
            Assert.False(fields.TryGetProperty("sql", out _));
            if (fields.TryGetProperty("pageSize", out var size)) Assert.Equal(CapabilityLimits.PageRows, size.GetProperty("maximum").GetInt32());
        });
        Assert.All(capabilities.Where(capability => capability.Key == "org_modules"), capability => Assert.Equal(["modules.read"], capability.Permissions));
        Assert.Equal(["platform.modules.read"], capabilities.Single(capability => capability.Key == "platform_module_requests").Permissions);
        Assert.Equal(["roles.read", "users.read"], capabilities.Single(capability => capability.Key == "org_role_members").Permissions);
        Assert.All(capabilities.Where(capability => capability.Key.StartsWith("org_form", StringComparison.Ordinal)), capability =>
        {
            Assert.Equal("forms", capability.Module);
            string[] required = capability.Key switch
            {
                "org_form_folders" or "org_form_folder_menu" => [],
                "org_form_folder" or "org_form_missing_topics" => ["forms.manage"],
                "org_form_catalogs" or "org_form_catalog" => ["formcatalogs.read"],
                "org_form_documents" => ["formrecords.read"],
                _ when capability.Key.Contains("record", StringComparison.Ordinal) => ["formrecords.read"],
                _ => ["forms.read"],
            };
            Assert.Equal(required, capability.Permissions);
        });

        // Las que se abren con cualquiera de varios permisos los declaran: sin permisos exigidos ni alternativos serían para todos.
        string[] menu = ["forms.manage", "forms.read", "formrecords.read", "formrecords.create", "formapprovals.decide"];
        Assert.Equal(menu, capabilities.Single(capability => capability.Key == "org_form_folder_menu").AnyOfPermissions);
        Assert.Equal([.. menu, "formcatalogs.read", "formcatalogs.manage"], capabilities.Single(capability => capability.Key == "org_form_folders").AnyOfPermissions!);
        Assert.Equal(["companies.read", "company.members.read"], capabilities.Single(capability => capability.Key == "org_company").AnyOfPermissions!);
        Assert.All(capabilities.Where(capability => capability.Key is not ("org_form_folders" or "org_form_folder_menu" or "org_company")), capability =>
            Assert.Null(capability.AnyOfPermissions));
    }

    /// <summary>Cada fuente aporta descripción, tema y ejemplo en ambos idiomas, y Assistant.resx ya no duplica lecturas.</summary>
    [Fact]
    public void Every_read_has_the_text_that_describes_it_to_the_assistant_in_both_languages()
    {
        var sources = Registered().Select(descriptor => Instance(descriptor.ImplementationType!)).ToArray();

        foreach (var culture in new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("en") })
        {
            var assistantSet = AssistantToolTexts.ResourceManager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!;
            foreach (var source in sources)
            {
                foreach (var capability in source.Capabilities)
                {
                    Assert.False(string.IsNullOrWhiteSpace(Application.Resources.CapabilityTexts.ReadDescription(source, capability, culture)),
                        $"Description de {capability.Key}@{capability.Version} en «{culture.Name}»");
                    Assert.False(string.IsNullOrWhiteSpace(Application.Resources.CapabilityTexts.ReadSubject(source, capability, culture)),
                        $"Subject de {capability.Key}@{capability.Version} en «{culture.Name}»");
                    Assert.False(string.IsNullOrWhiteSpace(Application.Resources.CapabilityTexts.ReadExample(source, capability, culture)),
                        $"Example de {capability.Key}@{capability.Version} en «{culture.Name}»");
                    Assert.Null(assistantSet.GetString("Tool." + capability.Key));
                }
            }
        }
    }

    [Fact]
    public void Discovery_allows_a_company_question_and_keeps_the_page_limits_at_execution()
    {
        var source = Registered().Select(descriptor => Instance(descriptor.ImplementationType!))
            .Single(item => item.Capabilities.Any(read => read.Key == "org_company_members"));
        var read = source.Capabilities.Single(item => item.Key == "org_company_members");
        foreach (var compact in new[] { true, false })
        {
            var schema = CapabilitySchema.ForRead(read, source.Texts, CultureInfo.InvariantCulture, compact);
            Assert.Equal(["page", "pageSize"], schema.GetProperty("required").EnumerateArray().Select(item => item.GetString()));
            var page = schema.GetProperty("properties").GetProperty("page");
            Assert.Equal("integer", page.GetProperty("type").GetString());
            if (compact) Assert.False(page.TryGetProperty("description", out _));
            else
            {
                Assert.Equal(1, page.GetProperty("minimum").GetInt32());
                Assert.Equal(CapabilityLimits.MaxInteger, page.GetProperty("maximum").GetInt32());
            }
        }
        var invalid = System.Text.Json.JsonSerializer.SerializeToElement(new { companyId = Guid.NewGuid(), page = 0, pageSize = 10 });
        Assert.False(CapabilityArguments.IsValid(invalid, read.Parameters));
        var excessive = System.Text.Json.JsonSerializer.SerializeToElement(new
        {
            companyId = Guid.NewGuid(),
            page = CapabilityLimits.MaxInteger + 1,
            pageSize = CapabilityLimits.SmallPageRows,
        });
        Assert.False(CapabilityArguments.IsValid(excessive, read.Parameters));
    }

    [Fact]
    public void Compact_limits_keep_overrides_nested_constraints_and_the_complete_MCP_schema()
    {
        var source = Registered().Select(descriptor => Instance(descriptor.ImplementationType!))
            .Single(item => item.Capabilities.Any(read => read.Key == "org_company_members"));
        var read = source.Capabilities.Single(item => item.Key == "org_company_members") with
        {
            Parameters = [
                CapabilityParameter.Page with { IntegerLimit = 7 },
                new("search", "string") { TextLimit = 27 },
                CapabilityParameter.WithFields("filters", [new("search", "string")]),
            ],
        };
        var compact = CapabilitySchema.ForRead(read, source.Texts, CultureInfo.InvariantCulture, compact: true);
        var fields = compact.GetProperty("properties");
        Assert.Equal("1..7", fields.GetProperty("page").GetProperty("description").GetString());
        Assert.Equal(27, fields.GetProperty("search").GetProperty("maxLength").GetInt32());
        var filters = fields.GetProperty("filters");
        Assert.False(filters.TryGetProperty("required", out _));
        Assert.Equal(CapabilityLimits.MaxTextLength, filters.GetProperty("properties").GetProperty("search").GetProperty("maxLength").GetInt32());
        var complete = CapabilitySchema.ForRead(read, source.Texts, CultureInfo.InvariantCulture).GetProperty("properties");
        Assert.Empty(complete.GetProperty("filters").GetProperty("required").EnumerateArray());
        Assert.Equal(7, complete.GetProperty("page").GetProperty("maximum").GetInt32());
        Assert.Equal(27, complete.GetProperty("search").GetProperty("maxLength").GetInt32());
    }

    private static void AssertParameter(CapabilityParameter parameter)
    {
        Assert.Contains(parameter.Type, ParameterTypes);
        Assert.DoesNotContain(parameter.Name, new[] { "userId", "tenantId", "url", "sql" });
        if (parameter.Type == "object")
        {
            Assert.NotEmpty(parameter.Fields!);
            Assert.All(parameter.Fields!, AssertParameter);
        }
        if (parameter.Type == "array")
        {
            Assert.True(parameter.MaxItems > 0);
            AssertParameter(Assert.IsType<CapabilityParameter>(parameter.Item));
        }
    }

    private static ServiceDescriptor[] Registered() =>
        [.. new ServiceCollection().AddApplication().AddAssistantModule().AddFormsModule().AddWhatsAppModule()
            .AddHelpdeskModule(new ConfigurationBuilder().Build(), exportContract: true)
            .Where(descriptor => descriptor.ServiceType == typeof(IReadCapabilitySource))];

    /// <summary>Las lecturas son datos fijos: no dependen de lo que se inyecta.</summary>
    private static IReadCapabilitySource Instance(Type type) => (IReadCapabilitySource)Activator.CreateInstance(type,
        type.GetConstructors().Single().GetParameters().Select(_ => (object?)null).ToArray())!;
}

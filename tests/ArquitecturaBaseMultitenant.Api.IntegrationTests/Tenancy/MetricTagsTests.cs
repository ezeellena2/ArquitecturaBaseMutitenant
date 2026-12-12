using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Globalization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Metrics;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// Las métricas no llevan a quién ni qué (B9): ninguna etiqueta nombra una organización, una empresa, una persona, un
/// teléfono, un correo o un contenido, y ningún valor es el id de una de ellas. Una etiqueta así sería una dimensión sin
/// tope y un dato personal en el tablero; la organización va solo en el span (<see cref="TenantTelemetryTests"/>).
/// Inspecciona las métricas que exporta el host mientras una persona crea su organización, entra como empresa y usa una empresa.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class MetricTagsTests(ApiFactory factory)
{
    /// <summary>
    /// Lo que una etiqueta no puede nombrar. La persona se controla por su id y su correo en los valores: ASP.NET Core
    /// etiqueta con «user» si el pedido tiene sesión, que no dice quién es.
    /// </summary>
    private static readonly string[] ForbiddenKeyParts =
        ["tenant", "organization", "organisation", "company", "empresa", "phone", "telefono", "email", "correo",
            "content", "body", "message.text"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task No_metric_tag_names_or_carries_an_organization_a_company_a_person_or_a_content()
    {
        var recorder = new TagRecorder();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddOpenTelemetry()
            .WithMetrics(metrics => metrics.AddReader(new PeriodicExportingMetricReader(recorder)))));
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Métricas " + Guid.NewGuid().ToString("N")[..8], Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        var companyId = await OrganizationJourney.CreateCompanyAsync(client, "Empresa " + Guid.NewGuid().ToString("N")[..8], Ct);

        foreach (var path in new[] { "/api/me", "/api/companies/" + companyId.ToString("D"), "/api/users/paged" })
            (await client.GetAsync(path, Ct)).Dispose();

        using var queueMeter = new Meter("Wolverine:ArquitecturaBaseMultitenant");
        queueMeter.CreateCounter<long>("wolverine-privacy-probe").Add(1,
            new("tenant.id", tenantId.ToString("D")), new("message.type", "forms.execute-action"));
        Assert.True(host.Services.GetRequiredService<MeterProvider>().ForceFlush(5_000));
        var tags = recorder.Snapshot();
        Assert.Contains(tags, tag => tag.Instrument == "http.server.request.duration");
        Assert.Contains(tags, tag => tag.Instrument == "wolverine-privacy-probe" && tag.Key == "message.type"
            && tag.Value == "forms.execute-action");
        string[] identities = [tenantId.ToString("D"), tenantId.ToString("N"), companyId.ToString("D"), companyId.ToString("N"),
            owner.UserId.ToString("D"), owner.UserId.ToString("N"), owner.Email.Value];
        Assert.All(tags, tag =>
        {
            Assert.False(ForbiddenKeyParts.Any(part => tag.Key.Contains(part, StringComparison.OrdinalIgnoreCase)),
                $"The metric {tag.Instrument} has the tag {tag.Key}.");
            Assert.False(identities.Any(identity => tag.Value.Contains(identity, StringComparison.OrdinalIgnoreCase)),
                $"The tag {tag.Key} of {tag.Instrument} carries an id or an email.");
        });
    }

    private sealed record RecordedTag(string Instrument, string Key, string Value);

    private sealed class TagRecorder : BaseExporter<Metric>
    {
        private readonly ConcurrentBag<RecordedTag> _tags = [];

        public RecordedTag[] Snapshot() => [.. _tags];

        public override ExportResult Export(in Batch<Metric> batch)
        {
            foreach (var metric in batch)
                foreach (ref readonly var point in metric.GetMetricPoints())
                    foreach (var (key, value) in point.Tags)
                        _tags.Add(new RecordedTag(metric.Name, key, Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty));
            return ExportResult.Success;
        }
    }
}

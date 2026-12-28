using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// A quién anota el uso por persona: solo a quien nombra. Después de una baja, el gasto queda con un identificador que ya no es una cuenta,
/// y anotarlo cortaría la respuesta entera.
/// </summary>
public sealed class AssistantUsageReadSourceTests
{
    [Fact]
    public async Task Only_the_people_it_names_are_noted()
    {
        var (named, gone) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var source = new AssistantUsageReadSource(AssistantAccessPolicyTests.Stub.Of<IAssistantUsageService>(new()
        {
            ["ListOrganizationAsync"] = _ => Task.FromResult(Result.Success(Page(
                Row(named, "Ana Gómez") with { NamesPerson = true }, Row(gone, "Cuenta no disponible")))),
        }));

        var result = await source.ExecuteAsync(source.Capabilities.Single(row => row.Key == AssistantUsageReadSource.OrganizationUsage),
            new CapabilityArguments(JsonSerializer.SerializeToElement(new { month = "2026-12", groupBy = "Person" })), TestContext.Current.CancellationToken);

        var projection = result.Value.AssistantProjection!;
        Assert.Equal([named], projection.SubjectUserIds);
        Assert.Equal(["Ana Gómez"], projection.SubjectLabels);
        // Las dos filas llegan igual: lo que cambia es a quién queda atada la charla.
        Assert.Equal(2, JsonSerializer.SerializeToElement(projection.Data, JsonSerializerOptions.Web).GetProperty("items").GetArrayLength());
    }

    private static AssistantUsageRowResponse Row(Guid personId, string name) => new(AssistantUsageRowKind.Person, Guid.CreateVersion7(), personId,
        null, name, 3, 1, 1, 0, 0, Usd(1), 50, null, null, null, null, null);

    private static AssistantUsagePageResponse Page(params AssistantUsageRowResponse[] rows) =>
        new("2026-12", Usd(2), null, null, 6, 2, new PagedResult<AssistantUsageRowResponse>(rows, 1, 20, rows.Length), null, null);

    private static Money Usd(decimal amount) => new(amount, CurrencyCode.Create("USD").Value);
}

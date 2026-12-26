using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantToolsTests
{
    [Fact]
    public void Subject_labels_are_deduplicated_trimmed_and_bounded_per_user()
    {
        var message = AssistantMessage.Create(Guid.CreateVersion7(), "assistant", "Complete", "ok", new DateTime(2026, 10, 10, 12, 0, 0, DateTimeKind.Utc));
        var ana = Guid.CreateVersion7();
        var juan = Guid.CreateVersion7();
        message.AddSubjectLabels(
        [
            new(ana, "  Ana Pérez "),
            new(ana, "Ana Pérez"),
            new(ana, " "),
            new(Guid.Empty, "Ignored"),
            new(juan, new string('x', 250)),
        ]);

        var parsed = AssistantMessageBase.ParseSubjectLabels(message.SubjectLabelsJson);
        Assert.Equal(2, parsed.Count);
        Assert.Equal(["Ana Pérez"], parsed[ana]);
        Assert.Equal([new string('x', 200)], parsed[juan]);
    }

    /// <summary>
    /// Todo lo que devuelve una herramienta se escribe para el modelo. Un tipo mal armado corta el turno con un error, y sin esto se ve
    /// recién al usar esa lectura.
    /// </summary>
    [Fact]
    public void Every_tool_result_can_be_written_for_the_model()
    {
        var types = typeof(AssistantToolData).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(AssistantToolData))).ToArray();
        AssistantTurnJson.Options.MakeReadOnly(populateMissingResolver: true);

        Assert.NotEmpty(types);
        Assert.All(types, type => Assert.NotNull(AssistantTurnJson.Options.GetTypeInfo(type)));
    }

    [Fact]
    public void A_projected_read_reaches_the_model_without_its_subjects()
    {
        var data = new AssistantCapabilityProjectionToolData(new { Name = "Ventas" }, [Guid.CreateVersion7()]);

        Assert.Equal("""{"data":{"name":"Ventas"}}""", JsonSerializer.Serialize(data, data.GetType(), AssistantTurnJson.Options));
    }

    [Theory]
    [InlineData("""{"page":1,"pageSize":20,"search":" person "}""", true)]
    [InlineData("""{"page":0,"pageSize":20,"search":"person"}""", false)]
    [InlineData("""{"page":1,"pageSize":21,"search":"person"}""", false)]
    [InlineData("""{"page":1,"pageSize":2,"search":"person"}""", false)]
    [InlineData("""{"page":"1","pageSize":20,"search":"person"}""", false)]
    [InlineData("""{"page":1,"pageSize":20,"search":"person","tenantId":"00000000-0000-0000-0000-000000000001"}""", false)]
    [InlineData("""{"page":1,"page":2,"pageSize":20,"search":"person"}""", false)]
    [InlineData("""{"page":1,"pageSize":20,"search":null}""", false)]
    [InlineData("""{"page":1,"pageSize":20,"search":" "}""", false)]
    public void Tool_arguments_are_closed_typed_and_bounded(string json, bool valid)
    {
        using var document = JsonDocument.Parse(json);
        Assert.Equal(valid, CapabilityArguments.IsValid(document.RootElement,
            [new("page", "integer", true), new("pageSize", "integer", true), new("search", "string", true)]));
    }

    [Theory]
    [InlineData("""{"roleId":"00000000-0000-0000-0000-000000000000"}""", false)]
    [InlineData("""{"roleId":"00000000-0000-0000-0000-000000000001"}""", true)]
    [InlineData("""{"fromUtc":"2026-10-10T00:00:00","toUtc":"2026-10-11T00:00:00Z"}""", false)]
    [InlineData("""{"fromUtc":"2026-10-11T00:00:00Z","toUtc":"2026-10-10T00:00:00Z"}""", false)]
    [InlineData("""{"fromUtc":"2026-10-10T00:00:00Z","toUtc":"2026-10-11T00:00:00Z"}""", true)]
    [InlineData("""{"status":"Unknown"}""", false)]
    [InlineData("""{"status":"Pending"}""", true)]
    public void UUID_enums_and_utc_ranges_are_validated(string json, bool valid)
    {
        using var document = JsonDocument.Parse(json);
        Assert.Equal(valid, CapabilityArguments.IsValid(document.RootElement,
            [new("roleId", "uuid"), new("fromUtc", "utc"), new("toUtc", "utc"), new("status", "string", Values: ["Pending", "Expired"])]));
    }
}

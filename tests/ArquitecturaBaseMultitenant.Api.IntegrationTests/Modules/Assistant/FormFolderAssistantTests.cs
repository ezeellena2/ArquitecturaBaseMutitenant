using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// Las lecturas de carpetas en el Asistente (E26): cuáles recibe cada permiso, dónde se abre un formulario para quien solo carga y un
/// filtro sin permiso, que vuelve al modelo sin cortar la respuesta. Las acciones, con su permiso y sin él, las recorre
/// <see cref="AssistantActionContractTests"/>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormFolderAssistantTests(ApiFactory factory)
{
    private const string Notice = "/api/organization/assistant/notice";
    private const string Folders = FormFolderReadSource.ListFolders;
    private const string Folder = FormFolderReadSource.GetFolder;
    private const string Menu = FormFolderReadSource.Menu;
    private const string Catalogs = FormFolderReadSource.ListCatalogs;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_permission_brings_only_its_folder_reads_to_the_turn()
    {
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Lecturas de carpetas");
        using var owner = client;
        await AssistantTestData.EnableAsync(factory, tenantId);
        string[] every = [Folders, Folder, Menu, Catalogs];
        (string Permission, string[] Reads)[] expected =
        [
            (Permissions.Forms.Manage, [Folders, Folder, Menu]),
            (Permissions.Forms.Read, [Folders, Menu]),
            (Permissions.Forms.RecordsCreate, [Folders, Menu]),
            (Permissions.Forms.CatalogsManage, [Folders, Catalogs]),
            (Permissions.Audit.Read, []),
        ];

        foreach (var (permission, reads) in expected)
        {
            using var member = await FormsTestData.MemberAsync(factory, tenantId, permission, Permissions.Assistant.Use);
            await AssistantExecutionActorTests.AcceptNoticeAsync(member, Notice);
            var actor = await AssistantExecutionActorTests.CaptureAsync(member);

            var tools = await RunAsync(actor, (builder, ct) => builder.BuildAsync(offersActions: false, offersReports: false, ct));

            Assert.Equal(reads.Order(StringComparer.Ordinal), tools.Select(tool => tool.Name).Intersect(every).Order(StringComparer.Ordinal));
            foreach (var hidden in every.Except(reads))
            {
                var executed = await RunAsync(actor, (builder, ct) => builder.ExecuteAsync(hidden, Arguments(new { }), null, false, ct));
                Assert.Equal(AssistantErrors.QuickQueryNotAvailableCode, executed.Error.Code);
            }
        }
    }

    [Fact]
    public async Task Someone_who_only_submits_finds_where_a_form_opens_and_a_full_folder_fits_in_the_answer()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Dónde abro el remito");
        using var owner = client;
        await AssistantTestData.EnableAsync(factory, tenantId);
        var startUtc = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var orders = new List<Guid>();
        foreach (var letter in "ABCDEFGHIJKLMNOPQRSTUV")
            orders.Add((await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, $"Pedido {letter}", $"P{letter}", 0, startUtc)).FormId);
        var (remitoId, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Remito", "REM", 0, startUtc);
        var root = FormFolderTestData.IdOf(await FormFolderTestData.CreateFolderAsync(owner, "Operaciones", null, null, [.. orders]));
        await FormFolderTestData.CreateFolderAsync(owner, "Despacho", root, null, remitoId);
        using var member = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate, Permissions.Assistant.Use);
        await AssistantExecutionActorTests.AcceptNoticeAsync(member, Notice);
        var actor = await AssistantExecutionActorTests.CaptureAsync(member);

        var place = Assert.Single((await ReadAsync(actor, new { search = "remito" })).GetProperty("items").EnumerateArray());
        Assert.Equal(("Remito", "Despacho", "Operaciones", "Entry"), (place.GetProperty("formName").GetString()!, place.GetProperty("folderName").GetString()!,
            place.GetProperty("parentFolderName").GetString()!, place.GetProperty("openTarget").GetString()!));

        var panel = await ReadAsync(actor, new { folderId = root });
        Assert.Equal(CapabilityLimits.PageRows, panel.GetProperty("forms").GetProperty("items").GetArrayLength());
        Assert.Equal((orders.Count + 1, orders.Count + 1), (panel.GetProperty("forms").GetProperty("totalCount").GetInt32(), panel.GetProperty("totalFormCount").GetInt32()));
        var rest = await ReadAsync(actor, new { folderId = root, page = 2 });
        Assert.Contains(rest.GetProperty("forms").GetProperty("items").EnumerateArray(),
            form => form.GetProperty("name").GetString() == "Remito" && form.GetProperty("subfolder").GetString() == "Despacho");
    }

    [Fact]
    public async Task A_filter_the_person_cannot_use_goes_back_to_the_model_and_the_answer_ends_well()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business");
        var tenantId = session.TenantId!.Value;
        await FormsTestData.EnableAsync(session.Factory, tenantId);
        using var member = await FormsTestData.MemberAsync(session.Factory, session.Host, tenantId, Permissions.Forms.Read, Permissions.Assistant.Use);
        await AssistantExecutionActorTests.AcceptNoticeAsync(member, Notice);
        session.Provider.ToolKey = Folders;
        session.Provider.ToolArguments = new() { ["page"] = 1, ["pageSize"] = 10, ["rootsOnly"] = true };
        session.Provider.Release();

        using var open = AssistantTurnTestSession.Request(HttpMethod.Post, session.Path + "/conversations", "{}", Guid.NewGuid());
        using var opened = await member.SendAsync(open, Ct);
        Assert.Equal(HttpStatusCode.Created, opened.StatusCode);
        var conversation = (await opened.Content.ReadFromJsonAsync<AssistantConversationSummaryResponse>(AssistantTurnTestSession.Json, Ct))!;
        using var send = AssistantTurnTestSession.Request(HttpMethod.Post, session.Path + $"/conversations/{conversation.Id:D}/messages",
            AssistantTurnTestSession.Body(conversation, "¿Qué carpetas principales hay?"), Guid.NewGuid());
        using var response = await member.SendAsync(send, HttpCompletionOption.ResponseHeadersRead, Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);

        Assert.Equal("done", (await stream.TerminalAsync(Ct)).Event);
        using var rejection = JsonDocument.Parse(Assert.Single(session.Provider.ToolResults));
        Assert.Equal("rejected", rejection.RootElement.GetProperty("outcome").GetString());
        Assert.Equal("Http.Forbidden", Assert.Single(rejection.RootElement.GetProperty("errors").GetProperty("rootsOnly").EnumerateArray()).GetString());
    }

    private async Task<JsonElement> ReadAsync(ExecutionActor actor, object arguments)
    {
        var executed = await RunAsync(actor, (builder, ct) => builder.ExecuteAsync(Menu, Arguments(arguments), null, false, ct));
        Assert.True(executed.IsSuccess, executed.IsFailure ? executed.Error.Code : null);
        using var data = JsonDocument.Parse(executed.Value.Data);
        return data.RootElement.GetProperty("data").Clone();
    }

    // Como en el turno: con la persona revalidada y en el alcance de solo lectura.
    private async Task<T> RunAsync<T>(ExecutionActor actor, Func<AssistantTurnToolBuilder, CancellationToken, Task<T>> work)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var prepared = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, Ct);
        Assert.True(prepared.IsSuccess, prepared.IsFailure ? prepared.Error.Code : null);
        using (services.GetRequiredService<IExecutionActorScope>().Enter(prepared.Value))
            return await services.GetRequiredService<ICapabilityReadOnlyScope>().RunAsync(work, Ct);
    }

    private static JsonElement Arguments(object value) => JsonSerializer.SerializeToElement(value);
}

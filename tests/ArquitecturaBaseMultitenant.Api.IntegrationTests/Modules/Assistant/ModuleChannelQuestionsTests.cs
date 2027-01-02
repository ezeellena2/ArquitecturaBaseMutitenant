using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// Preguntas de Módulos en la web con el proveedor simulado y datos fijos de Grupo Delta. El motor, el acceso, el
/// catálogo y las proyecciones son los de producción. Los casos de integrantes sin permiso están en AssistantTurnRevocationTests.
/// </summary>
public sealed class ModuleChannelQuestionsTests
{
    private static readonly string[] Questions = File.ReadAllLines(Path.Combine(ContractExampleRecorder.RepositoryRoot(), "tests",
        "ArquitecturaBaseMultitenant.Api.IntegrationTests", "TestFeatures", "ChannelQuestions", "modules.tsv"));
    internal static string Question(int number) => Questions[number - 1].Split('\t')[2];

    [Fact]
    public async Task Owner_reads_usage_expirations_availability_and_the_last_request_without_writing()
    {
        var scene = new Scene();
        await using var session = await AssistantTurnTestSession.CreateAsync("business", configure: builder =>
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<IOrganizationModuleService>(scene))));
        session.Provider.Release();
        Assert.Equal(14, Questions.Length);
        foreach (var number in new[] { 1, 2, 3, 5, 6, 7, 8, 9 })
        {
            scene.Number = number;
            var data = await AskAsync(session, number, "org_modules");
            Assert.DoesNotContain("Beta S.R.L.", data);
            Assert.DoesNotContain(scene.RequestId.ToString(), data);
            switch (number)
            {
                case 1:
                    Assert.Contains("WhatsApp", data);
                    Assert.Contains("2027-03-31", data);
                    Assert.Contains("2027-01-31", data);
                    Assert.Contains("Courtesy", data);
                    Assert.Contains("Formularios", data);
                    break;
                case 2:
                    Assert.Contains("2027-01-31", data);
                    Assert.DoesNotContain("Formularios", data);
                    break;
                case 3:
                case 5:
                    Assert.Contains("Registrar visitas", data);
                    Assert.Contains("Off", data);
                    Assert.DoesNotContain("Pending", data);
                    break;
                case 6:
                case 7:
                    Assert.Contains("Pending", data);
                    Assert.Contains("2026-12-26", data);
                    break;
                case 8:
                    Assert.Contains("2026-12-20", data);
                    Assert.Contains("Se conservan las visitas", data);
                    break;
                case 9:
                    Assert.DoesNotContain("price", data, StringComparison.OrdinalIgnoreCase);
                    Assert.Contains("WhatsApp", data);
                    break;
            }
        }
    }

    [Fact]
    public async Task The_operator_can_consult_the_queue_but_preparing_decisions_requires_the_platform_action_support()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("platform", configure: builder =>
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<IPlatformModuleRequestService>(new Scene()))));
        session.Provider.Release();
        foreach (var number in new[] { 12, 13 })
        {
            var data = await AskAsync(session, number, "platform_module_requests");
            Assert.Contains("Grupo Delta", data);
            Assert.Contains("Formularios", data);
            Assert.Contains("2026-12-26", data);
            Assert.DoesNotContain("motivo-interno", data);
        }
    }

    [Fact]
    public async Task A_person_outside_the_organization_is_never_offered_its_internal_catalog()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("consumer");
        session.Provider.Release();
        await AskAsync(session, 11, null);
        Assert.All(session.Provider.OfferedTools, tools => Assert.DoesNotContain("org_modules", tools));
        Assert.Empty(session.Provider.ToolResults);
    }

    private static async Task<string> AskAsync(AssistantTurnTestSession session, int number, string? tool)
    {
        var ct = TestContext.Current.CancellationToken;
        var conversation = await session.ConversationAsync();
        var body = JsonSerializer.Serialize(new
        {
            text = Question(number),
            attachmentIds = Array.Empty<Guid>(),
            conversationVersion = conversation.Version,
            context = number == 3 ? new { screen = "business.modules" } : null,
        });
        session.Provider.ToolKey = tool;
        session.Provider.ToolArguments = number switch
        {
            2 => new() { ["module"] = "integrations" },
            3 or 5 or 6 or 7 or 8 => new() { ["module"] = "forms" },
            12 or 13 => new() { ["page"] = 1 },
            _ => [],
        };
        session.Provider.ToolResults.Clear();
        using var request = AssistantTurnTestSession.Request(HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages", body, Guid.NewGuid());
        using var response = await session.OpenStreamAsync(request, ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, ct);
        var terminal = await stream.TerminalAsync(ct);
        Assert.True(terminal.Event == "done", $"Pregunta {number}: {terminal.Data}");
        return tool is null ? string.Empty : session.LastToolResult();
    }

    private sealed class Scene : IOrganizationModuleService, IPlatformModuleRequestService
    {
        private static readonly DateTime AskedUtc = new(2026, 12, 26, 15, 0, 0, DateTimeKind.Utc);
        public Guid RequestId { get; } = Guid.NewGuid();
        public int Number { get; set; }

        public Task<Result<IReadOnlyList<OrganizationModuleResponse>>> ListAsync(string? key, CancellationToken ct)
        {
            var march = new DateOnly(2027, 3, 31);
            var january = new DateOnly(2027, 1, 31);
            var pending = Number is 6 or 7;
            OrganizationModuleResponse[] rows =
            [
                new("whatsapp", "WhatsApp", "Mensajes", "En pausa", true, OrganizationModuleState.On,
                    true, null, null, null, [new(ModuleSource.Platform, null)], null, []),
                new("assistant", "Asistente", "Consultas", "En pausa", true, OrganizationModuleState.On,
                    true, march, null, null, [new(ModuleSource.Request, march)], null, ["request"]),
                new("integrations", "Integraciones", "Acceso externo", "En pausa", false, OrganizationModuleState.On,
                    true, january, null, null, [new(ModuleSource.Courtesy, january)], null, []),
                new("forms", "Formularios", "Registrar visitas", "Se conservan las visitas", true,
                    pending ? OrganizationModuleState.Requested : OrganizationModuleState.Off, true, null,
                    Number == 8 ? new DateOnly(2026, 12, 20) : null, Number == 8 ? ModuleEndReason.Platform : null, [],
                    pending ? new(RequestId, ModuleRequestState.Pending, AskedUtc, null, null, 42) : null,
                    pending ? ["cancelRequest"] : ["request"]),
            ];
            return Task.FromResult(Result.Success<IReadOnlyList<OrganizationModuleResponse>>(
                rows.Where(row => key is null || row.Key == key).ToArray()));
        }

        public Task<Result<PagedResult<PlatformModuleRequestResponse>>> ListRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct)
        {
            var row = new PlatformModuleRequestResponse(RequestId, Guid.NewGuid(), "Grupo Delta", "delta", TenantStatus.Active,
                "forms", "Formularios", true, ModuleRequestState.Pending, new(Guid.NewGuid(), null), AskedUtc,
                null, null, "motivo-interno", null, null, false, null, null, 42, []);
            return Task.FromResult(Result.Success(new PagedResult<PlatformModuleRequestResponse>([row], 1, 20, 1)));
        }

        public Task<Result<ModuleRequestFilterCounts>> CountRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<Result<ModuleRequestedResponse>> RequestAsync(string key, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<ModuleTrialResponse>> StartTrialAsync(string key, StartModuleTrialRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> CancelAsync(Guid id, uint? version, CancellationToken ct) => throw new NotSupportedException();
    }
}

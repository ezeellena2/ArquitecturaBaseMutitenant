using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moment = ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns.AssistantTurnTestProvider.Moment;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// IA-02: le quitan el permiso a quien pregunta mientras la IA contesta. Lo que falta no sale ni se guarda, lo ya guardado queda, la
/// respuesta se cierra con «Ya no tenés permiso para ver eso.» y la charla sigue. Vale para una lectura, el registro de la pantalla,
/// una de dos empresas, un reporte que sumó varias y el módulo apagado, con el motor, los permisos y la base reales.
/// </summary>
public sealed partial class AssistantTurnRevocationTests(AssistantTurnRevocationTests.Stage stage)
    : IClassFixture<AssistantTurnRevocationTests.Stage>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private AssistantTurnTestSession Session => stage.Session;
    private AssistantTurnTestProvider Provider => stage.Session.Provider;
    private Guid TenantId => stage.Session.TenantId!.Value;

    [Fact]
    public async Task Module_questions_require_read_permission_until_delivery_and_reading_never_grants_management()
    {
        using var asker = await AskerAsync();
        var revoke = await GrantAsync(asker, Permissions.Modules.Read);
        Ask("org_modules", []);
        var read = await asker.AskAsync(await asker.ConversationAsync(), question: ModuleChannelQuestionsTests.Question(4));
        Assert.True(read.Terminal.Event == "done", read.Terminal.Data.ToString());
        Assert.Contains("\"canRequest\":false", Session.LastToolResult(), StringComparison.OrdinalIgnoreCase);

        var stopped = await asker.AskAsync(await asker.ConversationAsync(), Moment.BeforeText, revoke,
            question: ModuleChannelQuestionsTests.Question(1));
        await AssertCutAsync(asker, stopped, string.Empty);

        foreach (var number in new[] { 10, 14 })
        {
            Provider.OfferedTools.Clear();
            Provider.ToolResults.Clear();
            Ask(null, []);
            var denied = await asker.AskAsync(await asker.ConversationAsync(), question: ModuleChannelQuestionsTests.Question(number));
            Assert.Equal("done", denied.Terminal.Event);
            Assert.NotEmpty(Provider.OfferedTools);
            Assert.All(Provider.OfferedTools, offered => Assert.DoesNotContain("org_modules", offered));
            Assert.Empty(Provider.ToolResults);
        }
    }

    [Theory]
    [InlineData(nameof(Moment.BeforeText), "")]
    [InlineData(nameof(Moment.BetweenTexts), AssistantTurnTestProvider.Prefix)]
    [InlineData(nameof(Moment.Title), AssistantTurnTestProvider.Answer)]
    public async Task A_permission_taken_away_while_answering_stops_what_is_missing_and_the_chat_goes_on(string when, string saved)
    {
        using var asker = await AskerAsync();
        var revoke = await GrantAsync(asker, Permissions.Users.Read);
        Ask("org_users", new() { ["page"] = 1, ["pageSize"] = 20 });

        var answer = await asker.AskAsync(await asker.ConversationAsync(), Enum.Parse<Moment>(when), revoke);

        await AssertCutAsync(asker, answer, saved);
        // El título también sale de la respuesta: sin permiso, el que propuso el modelo no se guarda.
        Assert.DoesNotContain("Título de prueba", answer.Titles);
    }

    [Fact]
    public async Task Help_titles_follow_current_permissions_even_without_a_screen()
    {
        using var asker = await AskerAsync();
        var revoke = await GrantAsync(asker, Permissions.Roles.Read);
        await GrantAsync(asker, Permissions.Company.Members.Read, await stage.CompanyAsync("Ayuda de miembros"));
        Ask(null, []);
        var first = await asker.AskAsync(await asker.ConversationAsync());
        Assert.Equal("done", first.Terminal.Event);
        var offered = Provider.Requests.Last().Tools.Single(tool => tool.Name == "help_article").Description;
        Assert.Contains("Roles y permisos", offered, StringComparison.Ordinal);
        Assert.Contains("Miembros de una empresa", offered, StringComparison.Ordinal);
        Assert.DoesNotContain("Usuarios e invitaciones", offered, StringComparison.Ordinal);

        await revoke();
        var second = await asker.AskAsync(await asker.ConversationAsync());
        Assert.Equal("done", second.Terminal.Event);
        Assert.DoesNotContain("Roles y permisos", Provider.Requests.Last().Tools.Single(tool => tool.Name == "help_article").Description,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task E1a_pending_rechecks_only_the_access_used_by_the_answer(bool revokeInvitationAccess)
    {
        using var asker = await AskerAsync();
        var revokeInvite = await GrantAsync(asker, Permissions.Users.Invite);
        var revokeRoles = await GrantAsync(asker, Permissions.Roles.Read);
        var subject = $"pending-{Guid.NewGuid():N}@example.test";
        await OrganizationJourney.InviteExpiredAsync(Session.Factory, Session.Client, TenantId, subject, Ct);
        Ask("org_pending", []);

        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BetweenTexts,
            revokeInvitationAccess ? revokeInvite : revokeRoles);

        Assert.Contains(subject, Provider.ToolResults.Last(), StringComparison.Ordinal);
        if (revokeInvitationAccess) await AssertCutAsync(asker, answer, AssistantTurnTestProvider.Prefix);
        else Assert.Equal(("done", AssistantTurnTestProvider.Answer), (answer.Terminal.Event, answer.Text));
    }

    /// <summary>El paso salió y terminó: se cobra lo que usó y no lo máximo que se había reservado, aunque su texto no se guarde.</summary>
    [Fact]
    public async Task The_call_that_was_cut_is_charged_for_what_it_used()
    {
        using var asker = await AskerAsync();
        var revoke = await GrantAsync(asker, Permissions.Users.Read);
        Ask("org_users", new() { ["page"] = 1, ["pageSize"] = 20 });

        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BetweenTexts, revoke);

        Assert.Equal("error", answer.Terminal.Event);
        var turnId = answer.Terminal.Data.GetProperty("turnId").GetGuid();
        await using var scope = Session.Host.Services.CreateAsyncScope();
        var last = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantFinancialCall>().AsNoTracking()
            .Where(call => call.OperationId == turnId).OrderByDescending(call => call.Sequence).FirstAsync(Ct);
        Assert.Equal(((long)AssistantTurnTestProvider.InputTokens, (long)AssistantTurnTestProvider.OutputTokens, true),
            (last.InputTokens, last.OutputTokens, last.IsFinal));
    }

    [Fact]
    public async Task The_record_of_the_screen_counts_as_consulted()
    {
        using var asker = await AskerAsync();
        var revoke = await GrantAsync(asker, Permissions.Roles.Read);
        Ask(null, []);

        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BetweenTexts, revoke,
            new { screen = "business.roles.detail", record = new { type = "role", id = asker.UseRoleId.ToString("D") } });

        await AssertCutAsync(asker, answer, AssistantTurnTestProvider.Prefix);
    }

    [Fact]
    public async Task Losing_one_of_the_two_companies_it_asked_about_cuts_the_answer()
    {
        using var asker = await AskerAsync();
        var (kept, lost) = (await stage.CompanyAsync("Queda"), await stage.CompanyAsync("Se quita"));
        await GrantAsync(asker, Permissions.Company.Members.Read, kept);
        var revoke = await GrantAsync(asker, Permissions.Company.Members.Read, lost);
        Ask("org_company_members", [], cycles: 2, number => MembersOf(number == 1 ? kept : lost));

        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BetweenTexts, revoke);

        await AssertCutAsync(asker, answer, AssistantTurnTestProvider.Prefix);

        // Con la que le queda, la misma pregunta se contesta aunque pierda la otra.
        var again = await GrantAsync(asker, Permissions.Company.Members.Read, lost);
        Ask("org_company_members", MembersOf(kept));
        Assert.Equal("done", (await asker.AskAsync(await asker.ConversationAsync(), Moment.BetweenTexts, again)).Terminal.Event);

        static Dictionary<string, object?> MembersOf(Guid companyId) =>
            new() { ["companyId"] = companyId.ToString("D"), ["page"] = 1, ["pageSize"] = 20 };
    }

    [Fact]
    public async Task A_report_is_cut_when_one_of_the_companies_it_added_up_is_lost()
    {
        using var asker = await AskerAsync();
        await GrantAsync(asker, Permissions.Company.Members.Read, await stage.CompanyAsync("Suma y queda"));
        var revoke = await GrantAsync(asker, Permissions.Company.Members.Read, await stage.CompanyAsync("Suma y se quita"));
        Ask("report", new() { ["dataset"] = CompanyReport.Dataset.Id, ["query"] = new { metrics = new[] { new { key = "count" } } } });

        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BetweenTexts, revoke);

        Assert.Contains("\"rows\":[[2]]", Provider.ToolResults.Last(), StringComparison.Ordinal);
        await AssertCutAsync(asker, answer, AssistantTurnTestProvider.Prefix);
    }

    [Fact]
    public async Task Switching_the_module_off_cuts_the_answer_that_used_it()
    {
        using var asker = await AskerAsync();
        await stage.SwitchAsync("forms", true);
        await GrantAsync(asker, Permissions.Forms.Read);
        Ask("org_forms", new() { ["page"] = 1, ["pageSize"] = 20 });

        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BetweenTexts, () => stage.SwitchAsync("forms", false));

        await AssertCutAsync(asker, answer, AssistantTurnTestProvider.Prefix);
    }

    [Theory]
    [InlineData("org_users")]
    [InlineData(null)]
    public async Task Losing_what_the_answer_did_not_use_changes_nothing(string? tool)
    {
        using var asker = await AskerAsync();
        await GrantAsync(asker, Permissions.Users.Read);
        var revoke = await GrantAsync(asker, Permissions.Roles.Read);
        Ask(tool, new() { ["page"] = 1, ["pageSize"] = 20 });

        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BetweenTexts, revoke);

        Assert.Equal(("done", AssistantTurnTestProvider.Answer), (answer.Terminal.Event, answer.Text));
    }

    private async Task AssertCutAsync(Asker asker, Answer answer, string saved)
    {
        Assert.True(answer.Terminal.Event == "error", answer.Terminal.Data.ToString());
        Assert.Equal(AssistantErrors.TurnAccessRevokedCode, answer.Terminal.Data.GetProperty("code").GetString());
        Assert.Equal(saved, answer.Text);
        var history = await asker.HistoryAsync(answer.ConversationId);
        Assert.Null(history.ActiveTurnId);
        var reply = history.Messages.Items.Single(message => message.Role == AssistantMessageRole.Assistant);
        Assert.Equal((AssistantMessageStatus.Failed, saved), (reply.Status, reply.Text));

        // La charla sigue: la consulta siguiente se contesta.
        Ask(null, []);
        var next = await asker.AskAsync(history.Conversation);
        Assert.Equal(("done", AssistantTurnTestProvider.Answer), (next.Terminal.Event, next.Text));
    }

    /// <summary>Lo que va a consultar el modelo en la respuesta que sigue.</summary>
    private void Ask(string? tool, Dictionary<string, object?> arguments, int cycles = 1, Func<int, Dictionary<string, object?>>? argumentsAt = null) =>
        (Provider.ToolKey, Provider.ToolArguments, Provider.ToolCycles, Provider.ToolArgumentsAt) = (tool, arguments, cycles, argumentsAt);

    private async Task<Asker> AskerAsync(string? language = null)
    {
        var client = AssistantTurnTestSession.NewClient(Session.Host);
        var account = await AccountJourney.RegisterAsync(Session.Host, client, Ct);
        if (language is not null)
        {
            client.DefaultRequestHeaders.AcceptLanguage.Clear();
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
            await stage.SaveAsync(async (_, db, ct) =>
            {
                await db.Users.Where(row => row.Id == account.UserId)
                    .ExecuteUpdateAsync(update => update.SetProperty(row => row.Culture, language), ct);
            });
        }
        var memberId = await OrganizationJourney.AddActiveMemberAsync(Session.Host, TenantId, account.UserId, Ct);
        var (roleId, _) = await stage.GrantAsync(memberId, Permissions.Assistant.Use, null);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, TenantId);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, Session.Path + "/notice");
        return new(Session, client, memberId, roleId, account.UserId);
    }

    /// <summary>Le da el permiso con un rol propio y devuelve cómo quitárselo.</summary>
    private async Task<Func<Task>> GrantAsync(Asker asker, string permission, Guid? companyId = null) =>
        (await stage.GrantAsync(asker.MemberId, permission, companyId)).Revoke;

    private sealed record Answer(Guid ConversationId, string Text, IReadOnlyList<string> Titles, AssistantSseTestReader.Frame Terminal);

    /// <summary>Una persona de la organización, con su sesión, que solo puede usar el Asistente hasta que le dan algo más.</summary>
    private sealed class Asker(AssistantTurnTestSession session, HttpClient client, Guid memberId, Guid useRoleId, Guid userId) : IDisposable
    {
        internal Guid UserId => userId;
        internal Guid MemberId => memberId;
        internal Guid UseRoleId => useRoleId;

        internal async Task<NotificationListResponse> BellAsync() =>
            (await client.GetFromJsonAsync<NotificationListResponse>("/api/notifications", Ct))!;

        internal async Task<AssistantConversationSummaryResponse> ConversationAsync()
        {
            using var request = AssistantTurnTestSession.Request(HttpMethod.Post, session.Path + "/conversations", "{}", Guid.NewGuid());
            using var response = await client.SendAsync(request, Ct);
            return (await response.Content.ReadFromJsonAsync<AssistantConversationSummaryResponse>(AssistantTurnTestSession.Json, Ct))!;
        }

        internal async Task<AssistantConversationResponse> HistoryAsync(Guid id) => (await client.GetFromJsonAsync<AssistantConversationResponse>(
            session.Path + $"/conversations/{id:D}", AssistantTurnTestSession.Json, Ct))!;

        /// <summary>Pregunta y lee hasta el final; en <paramref name="moment"/> el proveedor espera a que pase <paramref name="change"/>.</summary>
        internal async Task<Answer> AskAsync(AssistantConversationSummaryResponse conversation, Moment? moment = null, Func<Task>? change = null,
            object? context = null, string? question = null)
        {
            session.Provider.Reached = reached => reached == moment ? OutsideAsync(change!) : Task.CompletedTask;
            var body = JsonSerializer.Serialize(new
            {
                text = question ?? session.QuestionFor(session.Provider.ToolKey),
                attachmentIds = Array.Empty<Guid>(),
                conversationVersion = conversation.Version,
                context,
            });
            using var request = AssistantTurnTestSession.Request(HttpMethod.Post,
                session.Path + $"/conversations/{conversation.Id:D}/messages", body, Guid.NewGuid());
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct).WaitAsync(TimeSpan.FromSeconds(20), Ct);
            using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
            var text = new StringBuilder();
            var titles = new List<string>();
            while (true)
            {
                var frame = await stream.NextAsync(Ct);
                if (frame.Event == "delta") text.Append(frame.Data.GetProperty("text").GetString());
                if (frame.Event == "title") titles.Add(frame.Data.GetProperty("title").GetString()!);
                if (frame.Event is not ("done" or "error")) continue;
                // Una consulta mal pedida vuelve como rechazo y no deja nada consultado: la prueba no probaría nada.
                Assert.All(session.Provider.ToolResults, result => Assert.DoesNotContain("\"rejected\"", result, StringComparison.Ordinal));
                return new(conversation.Id, text.ToString(), titles, frame);
            }
        }

        // El cambio lo hace otra persona: corre fuera del turno, sin su actor ni su decisión de acceso.
        internal static Task OutsideAsync(Func<Task> change)
        {
            using (ExecutionContext.SuppressFlow()) return Task.Run(change);
        }

        public void Dispose()
        {
            session.Provider.Reached = null;
            client.Dispose();
        }
    }

    /// <summary>Una sola organización y un solo host para todos los casos; cada uno entra con su propia persona.</summary>
    public sealed partial class Stage : IAsyncLifetime
    {
        internal AssistantTurnTestSession Session { get; private set; } = null!;

        public async ValueTask InitializeAsync()
        {
            Session = await AssistantTurnTestSession.CreateAsync("business", configure: builder =>
            {
                builder.UseSetting("Assistant:Context:WritesEnabled", "true");
                builder.ConfigureTestServices(CompanyReport.Register);
                builder.ConfigureTestServices(services =>
                    services.Replace(ServiceDescriptor.Singleton(AssistantTurnRoomTests.Stage.QualifyEveryAction)));
                builder.ConfigureTestServices(RegisterNotices);
            });
            Session.Provider.Release();
        }

        internal Task<Guid> CompanyAsync(string name) =>
            OrganizationJourney.CreateCompanyAsync(Session.Client, $"{name} {Guid.NewGuid():N}", AssistantTurnTestSession.Ct);

        internal async Task<(Guid RoleId, Func<Task> Revoke)> GrantAsync(Guid memberId, string permission, Guid? companyId)
        {
            var scope = companyId is null ? RoleScope.Organization : RoleScope.SpecificCompany;
            var role = Role.Create("Rol " + Guid.NewGuid().ToString("N")[..12], null, scope, companyId, [permission]).Value;
            var assignment = RoleAssignment.Assign(memberId, role.Id, scope, companyId, companyId).Value;
            await SaveAsync(async (_, db, ct) =>
            {
                db.AddRange(role, assignment);
                if (companyId is { } company && !await db.CompanyMemberships.AnyAsync(row => row.CompanyId == company && row.MemberId == memberId, ct))
                    db.Add(CompanyMembership.Create(company, memberId).Value);
            });
            return (role.Id, () => SaveAsync(async (_, db, ct) =>
                db.Remove(await db.RoleAssignments.SingleAsync(row => row.Id == assignment.Id, ct))));
        }

        internal Task SwitchAsync(string module, bool enabled) => SaveAsync(async (services, db, ct) =>
        {
            var row = await db.Set<TenantFeature>().SingleOrDefaultAsync(value => value.TenantId == Session.TenantId && value.FeatureKey == module, ct);
            if (row is null) db.Add(TenantFeature.Create(Session.TenantId!.Value, module, enabled, TenantFeatureSource.Manual, null).Value);
            else Assert.True(row.Update(enabled, TenantFeatureSource.Manual, null).IsSuccess);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                Session.TenantId!.Value, "Assistant revocation fixture", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
        });

        internal async Task SaveAsync(Func<IServiceProvider, ApplicationDbContext, CancellationToken, Task> change)
        {
            await using var scope = Session.Host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(Session.TenantId!.Value);
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await change(services, services.GetRequiredService<ApplicationDbContext>(), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, AssistantTurnTestSession.Ct);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        }

        public ValueTask DisposeAsync() => Session is null ? ValueTask.CompletedTask : Session.DisposeAsync();
    }

    /// <summary>Un reporte que pide un permiso de empresa: ningún área declara uno todavía, y el motor tiene que cuidarlo igual.</summary>
    private sealed class CompanyReport : IReportDatasetSource
    {
        internal static readonly ReportDatasetDefinition Dataset = new()
        {
            Key = "test_company_people",
            Version = 1,
            Access = Access.Business,
            Permissions = [Permissions.Company.Members.Read],
            Exposure = CapabilityExposure.Organization,
            Routes = [],
            Screen = "business.companies.detail",
            CompanyDimension = "company",
            Dimensions = [ReportDimension.Choice("company", ReportDimensionType.Uuid)],
            Metrics = [new ReportMetric("count", ReportMetricKind.Count)],
        };

        public IReadOnlyList<ReportDatasetDefinition> Datasets { get; } = [Dataset];

        internal static void Register(IServiceCollection services)
        {
            services.AddScoped<IReportDatasetSource, CompanyReport>();
            var real = services.Single(descriptor => descriptor.ServiceType == typeof(IReportExecutor));
            services.Remove(real);
            services.AddScoped(real.ImplementationType!);
            services.AddScoped<IReportExecutor>(provider => new Executor((IReportExecutor)provider.GetRequiredService(real.ImplementationType!)));
        }

        /// <summary>Cuenta las empresas que el invocador le dejó sumar; los demás reportes los corre el motor de verdad.</summary>
        private sealed class Executor(IReportExecutor real) : IReportExecutor
        {
            public Task<Result<ReportResult>> RunAsync(ReportQuery query, ReportRun run, CancellationToken cancellationToken) =>
                query.Dataset == Dataset.Key
                    ? Task.FromResult(Result.Success(new ReportResult([new ReportColumn("count", ReportColumnType.Number, "count")],
                        [[run.PermittedCompanyIds?.Count ?? -1]], 1, false, [])))
                    : real.RunAsync(query, run, cancellationToken);
        }
    }
}

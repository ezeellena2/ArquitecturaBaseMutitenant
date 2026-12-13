using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// La atención de Plataforma hace las mismas consultas con 10 que con 100 filas (<c>docs/rules/rendimiento.md</c>, punto 2).
/// Con base propia: el número, los equipos, las plantillas y los operadores son de toda la instalación.
/// </summary>
public sealed class PlatformWhatsAppListQueryCountTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [ConstantQueryRoute("GET /api/platform/whatsapp/teams")]
    [ConstantQueryRoute("GET /api/platform/whatsapp/teams/member-options")]
    [ConstantQueryRoute("GET /api/platform/whatsapp/inbox-teams")]
    [ConstantQueryRoute("GET /api/platform/whatsapp/conversations/{id}/transfer-options/teams")]
    [ConstantQueryRoute("GET /api/platform/whatsapp/conversations/{id}/transfer-options/people")]
    [ConstantQueryRoute("GET /api/platform/whatsapp/conversations/{id}/template-options")]
    public async Task Platform_attention_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var baseHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = recorder.Attach(baseHost);
        using var client = WhatsAppAttentionJourney.Client(host);
        var operatorAccount = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        var chatId = await SeedAsync();

        const string api = "/api/platform/whatsapp";
        var conversation = $"{api}/conversations/{chatId:D}";
        foreach (var (route, path) in new[]
                 {
                     ("GET /api/platform/whatsapp/teams", $"{api}/teams"),
                     ("GET /api/platform/whatsapp/teams/member-options", $"{api}/teams/member-options"),
                     ("GET /api/platform/whatsapp/inbox-teams", $"{api}/inbox-teams"),
                     ("GET /api/platform/whatsapp/conversations/{id}/transfer-options/teams", $"{conversation}/transfer-options/teams"),
                     ("GET /api/platform/whatsapp/conversations/{id}/transfer-options/people", $"{conversation}/transfer-options/people"),
                     ("GET /api/platform/whatsapp/conversations/{id}/template-options", $"{conversation}/template-options"),
                 })
            await ConstantQueryCount.AssertAsync(recorder, route, size => ConstantQueryCount.GetPageAsync(client, path, size, Ct));
    }

    // 110 operadores que atienden, un equipo por operador, 110 plantillas aprobadas y una consulta sin equipo.
    private async Task<Guid> SeedAsync()
    {
        var channel = await WhatsAppQueryCountSeed.SeedChannelAsync(factory, null);
        var nowUtc = WhatsAppQueryCountSeed.NowUtc(factory);
        var operators = new List<Guid>(WhatsAppQueryCountSeed.Rows);
        await WhatsAppQueryCountSeed.SaveAsync(factory, null, (_, db) =>
        {
            for (var index = 0; index < WhatsAppQueryCountSeed.Rows; index++)
            {
                var user = WhatsAppQueryCountSeed.AddUser(db, $"Operador {index:D3}", nowUtc);
                user.GrantPlatformOperator();
                db.Add(PlatformPermissionAssignment.Create(user.Id, [PlatformPermissions.WhatsApp.Attend]).Value);
                operators.Add(user.Id);
            }
        });

        var chat = PlatformWhatsAppChat.Create(channel.Id, WhatsAppQueryCountSeed.NewPhone(), nowUtc);
        chat.RecordInbound(nowUtc, "Hola");
        await WhatsAppQueryCountSeed.SaveAsync(factory, null, (services, db) =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "Prueba de consultas", nowUtc));
            for (var index = 0; index < WhatsAppQueryCountSeed.Rows; index++)
            {
                var template = PlatformWhatsAppTemplate.Create($"Aviso de plataforma {index:D3}", "es-AR", "Hola", []);
                db.AddRange(PlatformWhatsAppTeam.Create($"Soporte {index:D3}", null, [operators[index]]), template);
                WhatsAppQueryCountSeed.AddApprovedState(db, channel.WabaId, template.MetaName, template.MetaLanguage,
                    WhatsAppTemplateCategory.Utility, nowUtc);
            }

            db.Add(chat);
        });
        return chat.Id;
    }
}

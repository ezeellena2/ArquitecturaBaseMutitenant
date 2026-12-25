using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// E17 (B9): la deprecación en fases. Una sesión vigente o una respuesta recibida a tiempo sin capturar la frena hasta el último
/// vencimiento; cada WABA usa el token de su propio número, y sin ninguno es un rechazo; rotar el token no cambia la identidad y lo
/// incierto se consulta antes de repetir; los Flows publicados de una publicación descartada (225) se retiran y un binding marcado ya
/// no se manda. E17 (B11): el worker depreca al vencer el último envío, una organización que falla no frena a las demás, dos copias a
/// la vez llaman a Meta una sola vez y una copia con otro anillo no toma nada; con WhatsApp apagado, en WhatsAppModuleOffKeepsDataTests.
/// E17 (B12): lo que el canal le dice a Forms de cada versión, sumado entre sus WABA: los envíos abiertos, el último vencimiento y en
/// qué va su deprecación. Las señales que lo retoman sin trabajo por reloj, en <see cref="WhatsAppFlowRetirementSignalTests"/>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppFlowDeprecationTests(ApiFactory factory)
{
    private static readonly DateTimeOffset Start = new(2045, 3, 10, 13, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_live_session_or_a_reply_received_in_time_holds_the_deprecation_until_the_last_expiry()
    {
        var env = await StageAsync("WA Deprecar sesiones");
        var channel = await env.ConnectAsync("token-a");
        var nowUtc = env.NowUtc;

        var live = await env.SeedBindingAsync(channel.WabaId, "880101");
        var queued = await env.SeedBindingAsync(channel.WabaId, "880102");
        var claimed = await env.SeedBindingAsync(channel.WabaId, "880103");
        var inUse = await env.SeedBindingAsync(channel.WabaId, "880104");
        env.Forms.Retired.UnionWith([live.VersionId, queued.VersionId, claimed.VersionId]);

        var liveExpiresAtUtc = nowUtc.AddHours(2);
        await env.SeedSessionAsync(channel, live, nowUtc.AddHours(-1), liveExpiresAtUtc);
        var queuedSession = await env.SeedSessionAsync(channel, queued, nowUtc.AddHours(-3), nowUtc.AddHours(-1));
        var replyId = await env.SeedQueuedReplyAsync(channel, queuedSession.Phone, occurredAtUtc: nowUtc.AddHours(-1).AddMinutes(-2));
        await env.SeedSessionAsync(channel, claimed, nowUtc.AddHours(-3), nowUtc.AddHours(-1), attachResponse: true);

        Assert.True((await env.RunAsync(service => service.MarkRetiredAsync(Ct))).IsSuccess);
        var marked = await env.ReadBindingAsync(live.Id);
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, marked.DeprecationState);
        // En uso no se vuelve a mirar hasta que su formulario cambie.
        var stillInUse = await env.ReadBindingAsync(inUse.Id);
        Assert.Null(stillInUse.DeprecationState);
        Assert.Null(stillInUse.DeprecationNextCheckAtUtc);

        // Ninguno de los tres se reserva: uno queda para su último vencimiento, y a los que ya vencieron y falta capturar no se les agenda
        // nada, porque los despierta quien cierre la respuesta.
        Assert.Null((await env.RunAsync(service => service.ReserveAsync(Ct))).Value);
        Assert.Equal(liveExpiresAtUtc, (await env.ReadBindingAsync(live.Id)).DeprecationNextCheckAtUtc);
        Assert.Equal(nowUtc, (await env.ReadBindingAsync(queued.Id)).DeprecationNextCheckAtUtc);
        Assert.Equal(nowUtc, (await env.ReadBindingAsync(claimed.Id)).DeprecationNextCheckAtUtc);
        Assert.False((await env.ReadBindingAsync(live.Id)).DeprecationInFlight);
        Assert.Empty(env.Meta.Deprecations);

        // La respuesta en cola se procesa: ese binding queda libre, y los otros dos siguen esperando.
        await env.ProcessReplyAsync(replyId);
        var work = (await env.RunAsync(service => service.ReserveAsync(Ct))).Value;
        Assert.NotNull(work);
        Assert.Equal(queued.Id, work.BindingId);
        Assert.False(work.CheckFirst);
        Assert.True((await env.RunAsync(service => service.DeprecateAsync(work, Ct))).IsSuccess);
        Assert.Null((await env.RunAsync(service => service.ReserveAsync(Ct))).Value);

        // Al vencer la sesión vigente, se depreca con su turno.
        env.Clock.SetUtcNow(new DateTimeOffset(liveExpiresAtUtc.AddMinutes(1)));
        var liveWork = (await env.RunAsync(service => service.ReserveAsync(Ct))).Value;
        Assert.NotNull(liveWork);
        Assert.Equal(live.Id, liveWork.BindingId);
        Assert.True((await env.RunAsync(service => service.DeprecateAsync(liveWork, Ct))).IsSuccess);

        var deprecated = await env.ReadBindingAsync(live.Id);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, deprecated.DeprecationState);
        Assert.NotNull(deprecated.DeprecatedAtUtc);
        Assert.Null(deprecated.DeprecationNextCheckAtUtc);
        Assert.Equal([queued.MetaFlowId, live.MetaFlowId], env.Meta.Deprecations.Select(call => call.MetaFlowId));
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, (await env.ReadBindingAsync(claimed.Id)).DeprecationState);
    }

    [Fact]
    public async Task A_reply_that_used_up_its_attempts_no_longer_holds_the_flows_later_sent_to_that_contact()
    {
        // Revisión E17: la respuesta del formulario A falló hasta agotar sus intentos; días después, al mismo contacto y por el mismo
        // número, se le manda B, que no contesta y vence. La respuesta fallida ya no se va a procesar: no es un envío abierto de B.
        var env = await StageAsync("WA Deprecar respuesta agotada");
        var channel = await env.ConnectAsync("token-a");
        var nowUtc = env.NowUtc;
        var binding = await env.SeedBindingAsync(channel.WabaId, "880201");
        env.Forms.Retired.Add(binding.VersionId);
        var session = await env.SeedSessionAsync(channel, binding, nowUtc.AddHours(-3), nowUtc.AddHours(-1));
        var failedReply = await env.SeedQueuedReplyAsync(channel, session.Phone, occurredAtUtc: nowUtc.AddDays(-2));
        await env.ExhaustReplyAsync(failedReply);

        var retirement = Assert.Single(await env.RetirementAsync([binding.VersionId]));
        Assert.Equal(0, retirement.OpenSends);
        Assert.True((await env.RunAsync(service => service.MarkRetiredAsync(Ct))).IsSuccess);
        var work = (await env.RunAsync(service => service.ReserveAsync(Ct))).Value;
        Assert.NotNull(work);
        Assert.Equal(binding.Id, work.BindingId);
        Assert.True((await env.RunAsync(service => service.DeprecateAsync(work, Ct))).IsSuccess);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, (await env.ReadBindingAsync(binding.Id)).DeprecationState);
    }

    [Fact]
    public async Task Each_account_uses_its_own_number_token_and_without_one_the_attempt_is_a_rejection()
    {
        var env = await StageAsync("WA Deprecar cuentas");
        var accountA = await env.ConnectAsync("token-a");
        var accountB = await env.ConnectAsync("token-b");
        var versionId = Guid.NewGuid();
        var publicationId = Guid.NewGuid();
        var bindingA = await env.SeedBindingAsync(accountA.WabaId, "770001", versionId, publicationId);
        var bindingB = await env.SeedBindingAsync(accountB.WabaId, "770002", versionId, publicationId);
        var orphan = await env.SeedBindingAsync("waba-sin-numero-" + Guid.NewGuid().ToString("N")[..6], "770003", versionId, publicationId);
        env.Forms.Retired.Add(versionId);

        // Una sesión vigente en la WABA A no frena el Flow de la WABA B.
        await env.SeedSessionAsync(accountA, bindingA, env.NowUtc.AddMinutes(-5), env.NowUtc.AddHours(1));

        Assert.True((await env.RunAsync(service => service.MarkRetiredAsync(Ct))).IsSuccess);
        var works = new List<WhatsAppFlowDeprecationWork>();
        while ((await env.RunAsync(service => service.ReserveAsync(Ct))).Value is { } work)
        {
            works.Add(work);
            Assert.True((await env.RunAsync(service => service.DeprecateAsync(work, Ct))).IsSuccess);
        }

        Assert.Equal(new[] { bindingB.Id, orphan.Id }.Order(), works.Select(work => work.BindingId).Order());
        var call = Assert.Single(env.Meta.Deprecations);
        Assert.Equal((accountB.WabaId, bindingB.MetaFlowId, "token-b"), (call.WabaId, call.MetaFlowId, call.Token));

        var rejected = await env.ReadBindingAsync(orphan.Id);
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, rejected.DeprecationState);
        Assert.Equal(1, rejected.DeprecationFailureCount);
        Assert.Equal(env.Clock.GetUtcNow().UtcDateTime.AddMinutes(5), rejected.DeprecationNextCheckAtUtc);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, (await env.ReadBindingAsync(bindingB.Id)).DeprecationState);
        Assert.Equal(env.NowUtc.AddHours(1), (await env.ReadBindingAsync(bindingA.Id)).DeprecationNextCheckAtUtc);
    }

    [Fact]
    public async Task An_unreadable_token_or_a_number_to_reconnect_does_not_stop_another_number_of_the_same_account()
    {
        // Revisión E17: la WABA tiene tres números. El más viejo tiene un token que ya no se abre y otro pide reconectarse; el tercero,
        // conectado, tiene uno bueno: la deprecación sale con ese, en el primer intento.
        var env = await StageAsync("WA Deprecar otro número");
        var oldest = await env.ConnectAsync("token-ilegible", connectedAtUtc: env.NowUtc.AddDays(-3));
        var toReconnect = await env.ConnectAsync("token-rechazado", oldest.WabaId, env.NowUtc.AddDays(-2));
        await env.ConnectAsync("token-bueno", oldest.WabaId, env.NowUtc.AddDays(-1));
        await env.BreakTokenAsync(oldest);
        await env.SetStatusAsync(toReconnect, WhatsAppNumberStatus.ReconnectRequired);
        var binding = await env.SeedBindingAsync(oldest.WabaId, "770101");
        env.Forms.Retired.Add(binding.VersionId);

        Assert.True((await env.RunAsync(service => service.MarkRetiredAsync(Ct))).IsSuccess);
        var work = (await env.RunAsync(service => service.ReserveAsync(Ct))).Value;
        Assert.NotNull(work);
        Assert.True((await env.RunAsync(service => service.DeprecateAsync(work, Ct))).IsSuccess);

        var call = Assert.Single(env.Meta.Deprecations, call => call.MetaFlowId == binding.MetaFlowId);
        Assert.Equal("token-bueno", call.Token);
        var deprecated = await env.ReadBindingAsync(binding.Id);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, deprecated.DeprecationState);
        Assert.Equal(0, deprecated.DeprecationFailureCount);
    }

    [Fact]
    public async Task Rotating_the_token_keeps_the_identity_and_an_uncertain_turn_is_checked_before_repeating()
    {
        var env = await StageAsync("WA Deprecar rotar");
        var channel = await env.ConnectAsync("token-viejo");
        var binding = await env.SeedBindingAsync(channel.WabaId, "660001");
        env.Forms.Retired.Add(binding.VersionId);
        env.Meta.DeprecateOutcome = WhatsAppFlowDeprecationOutcome.Uncertain;

        Assert.True((await env.RunAsync(service => service.MarkRetiredAsync(Ct))).IsSuccess);
        var first = (await env.RunAsync(service => service.ReserveAsync(Ct))).Value;
        Assert.NotNull(first);
        Assert.True((await env.RunAsync(service => service.DeprecateAsync(first, Ct))).IsSuccess);
        Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, (await env.ReadBindingAsync(binding.Id)).DeprecationState);

        // Se rota el token en el medio de un turno: el turno vale igual, porque el token no entra en su identidad.
        env.Clock.Advance(TimeSpan.FromMinutes(5));
        var second = (await env.RunAsync(service => service.ReserveAsync(Ct))).Value;
        Assert.NotNull(second);
        Assert.True(second.CheckFirst);
        Assert.Equal((first.MetaFlowId, first.FlowName, first.WabaId), (second.MetaFlowId, second.FlowName, second.WabaId));
        await env.RotateTokenAsync(channel, "token-nuevo");
        env.Meta.CheckResult = WhatsAppFlowDeprecationCheck.Deprecated;
        Assert.True((await env.RunAsync(service => service.DeprecateAsync(second, Ct))).IsSuccess);

        var check = Assert.Single(env.Meta.Checks);
        Assert.Equal((channel.WabaId, binding.MetaFlowId, binding.FlowName, "token-nuevo"), (check.WabaId, check.MetaFlowId, check.FlowName, check.Token));
        Assert.Equal("token-viejo", Assert.Single(env.Meta.Deprecations).Token);
        var deprecated = await env.ReadBindingAsync(binding.Id);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, deprecated.DeprecationState);
        Assert.Equal(0, deprecated.DeprecationFailureCount);

        // El primer turno ya no escribe nada.
        var stale = await env.RunAsync(service => service.CompleteAsync(first, WhatsAppFlowDeprecationOutcome.Rejected, Ct));
        Assert.Equal(WhatsAppErrors.FlowBindingStaleFenceCode, stale.Error.Code);
    }

    [Theory]
    [InlineData(WhatsAppFlowDeprecationCheck.Published, WhatsAppFlowDeprecationState.Deprecated, 0, 1)]
    [InlineData(WhatsAppFlowDeprecationCheck.Deprecated, WhatsAppFlowDeprecationState.Deprecated, 0, 0)]
    [InlineData(WhatsAppFlowDeprecationCheck.Missing, WhatsAppFlowDeprecationState.Deprecated, 0, 0)]
    [InlineData(WhatsAppFlowDeprecationCheck.Draft, WhatsAppFlowDeprecationState.Pending, 1, 0)]
    [InlineData(WhatsAppFlowDeprecationCheck.Mismatch, WhatsAppFlowDeprecationState.Pending, 1, 0)]
    [InlineData(WhatsAppFlowDeprecationCheck.NoAccess, WhatsAppFlowDeprecationState.Pending, 1, 0)]
    [InlineData(WhatsAppFlowDeprecationCheck.Uncertain, WhatsAppFlowDeprecationState.Uncertain, 0, 0)]
    public async Task An_unconfirmed_turn_only_asks_again_for_the_same_flow_still_published(WhatsAppFlowDeprecationCheck check,
        WhatsAppFlowDeprecationState expected, int rejections, int asked)
    {
        // El primer pedido quedó sin saberse. Lo que diga la consulta decide: un Flow ajeno o que no se puede ver nunca se retira.
        var env = await StageAsync("WA Deprecar consulta");
        var channel = await env.ConnectAsync("token-a");
        var binding = await env.SeedBindingAsync(channel.WabaId, "660101");
        env.Forms.Retired.Add(binding.VersionId);
        env.Meta.DeprecateOutcome = WhatsAppFlowDeprecationOutcome.Uncertain;
        Assert.True((await env.RunAsync(service => service.MarkRetiredAsync(Ct))).IsSuccess);
        Assert.True((await env.RunAsync(async service => await service.DeprecateAsync((await service.ReserveAsync(Ct)).Value!, Ct))).IsSuccess);

        env.Clock.Advance(TimeSpan.FromMinutes(5));
        env.Meta.CheckResult = check;
        env.Meta.DeprecateOutcome = WhatsAppFlowDeprecationOutcome.Deprecated;
        Assert.True((await env.RunAsync(async service => await service.DeprecateAsync((await service.ReserveAsync(Ct)).Value!, Ct))).IsSuccess);

        Assert.Single(env.Meta.Checks);
        Assert.Equal(1 + asked, env.DeprecationsOf(binding));
        var stored = await env.ReadBindingAsync(binding.Id);
        Assert.Equal((expected, rejections), (stored.DeprecationState, stored.DeprecationFailureCount));
    }

    [Fact]
    public async Task A_meta_that_never_answers_leaves_the_turn_unconfirmed_while_it_is_still_held()
    {
        var env = await StageAsync("WA Deprecar sin respuesta");
        var channel = await env.ConnectAsync("token-a");
        var binding = await env.SeedBindingAsync(channel.WabaId, "660201");
        env.Forms.Retired.Add(binding.VersionId);
        Assert.True((await env.RunAsync(service => service.MarkRetiredAsync(Ct))).IsSuccess);
        var work = (await env.RunAsync(service => service.ReserveAsync(Ct))).Value;
        Assert.NotNull(work);
        env.Meta.NeverAnswers = true;

        var asking = env.RunAsync(service => service.DeprecateAsync(work, Ct));
        await env.Meta.Asked.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        // Menos que la reserva: el resultado entra con su turno y no hace falta esperar a que venza.
        env.Clock.Advance(TimeSpan.FromMinutes(3));

        Assert.True((await asking.WaitAsync(TimeSpan.FromSeconds(15), Ct)).IsSuccess);
        var stored = await env.ReadBindingAsync(binding.Id);
        Assert.Equal((WhatsAppFlowDeprecationState.Uncertain, false), (stored.DeprecationState, stored.DeprecationInFlight));
        Assert.Equal(env.Clock.GetUtcNow().UtcDateTime.AddMinutes(5), stored.DeprecationNextCheckAtUtc);
    }

    [Fact]
    public async Task Resolving_as_not_published_retires_the_flows_and_checks_an_unconfirmed_one_before_asking_meta()
    {
        var env = await StageAsync("WA Deprecar descartada");
        var accountA = await env.ConnectAsync("token-a");
        var accountB = await env.ConnectAsync("token-b");
        var accountC = await env.ConnectAsync("token-c");
        var versionId = Guid.NewGuid();
        var publicationId = Guid.NewGuid();
        var published = await env.SeedBindingAsync(accountA.WabaId, "550001", versionId, publicationId);
        var stillDraft = await env.SeedBindingAsync(accountB.WabaId, "550002", versionId, publicationId, publish: false);
        var wentOut = await env.SeedBindingAsync(accountC.WabaId, "550003", versionId, publicationId, publish: false);

        // «No salió»: lo que no se confirmó queda fallido, aunque pudo salir en Meta, y lo publicado sigue
        // publicado. Los tres Flows pudieron quedar abiertos, así que los tres se retiran.
        Assert.True((await env.RunAsync(service => service.ResolveAsync(publicationId, published: false, Ct))).IsSuccess);
        env.Forms.Retired.Add(versionId);

        Assert.True((await env.RunAsync(service => service.MarkRetiredAsync(Ct))).IsSuccess);
        Assert.Null(await env.FindSendableBindingAsync(versionId, accountA.WabaId));
        Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, (await env.ReadBindingAsync(stillDraft.Id)).DeprecationState);
        Assert.Equal(StructuredDeprecationState.Uncertain, Assert.Single(await env.RetirementAsync([versionId])).State);

        // Uno sin confirmar se consulta primero: si sigue en borrador no hay nada que retirar, y si salió se depreca.
        var works = new List<WhatsAppFlowDeprecationWork>();
        for (var turn = 0; turn < 4 && (await env.RunAsync(service => service.ReserveAsync(Ct))).Value is { } work; turn++)
        {
            works.Add(work);
            env.Meta.CheckResult = work.BindingId == wentOut.Id ? WhatsAppFlowDeprecationCheck.Published : WhatsAppFlowDeprecationCheck.Draft;
            Assert.True((await env.RunAsync(service => service.DeprecateAsync(work, Ct))).IsSuccess);
        }

        Assert.Equal(3, works.Count);
        Assert.Equal((false, true), works.Where(row => row.BindingId == published.Id).Select(row => (row.CheckFirst, row.ConfirmedPublished)).Single());
        Assert.All(works.Where(row => row.BindingId != published.Id), row => Assert.Equal((true, false), (row.CheckFirst, row.ConfirmedPublished)));
        Assert.Equal(new[] { stillDraft.MetaFlowId, wentOut.MetaFlowId }.Order(), env.Meta.Checks.Select(call => call.MetaFlowId).Order());
        Assert.Equal(new[] { published.MetaFlowId, wentOut.MetaFlowId }.Order(), env.Meta.Deprecations.Select(call => call.MetaFlowId).Order());
        foreach (var binding in new[] { published, stillDraft, wentOut })
        {
            Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, (await env.ReadBindingAsync(binding.Id)).DeprecationState);
        }

        Assert.Equal(WhatsAppFlowBindingState.Failed, (await env.ReadBindingAsync(stillDraft.Id)).State);
        Assert.Equal(StructuredDeprecationState.Deprecated, Assert.Single(await env.RetirementAsync([versionId])).State);
    }

    [Fact]
    public async Task The_channel_tells_forms_the_open_sends_and_the_retirement_of_each_version_across_its_wabas()
    {
        var env = await StageAsync("WA Retiro para Forms");
        var channel = await env.ConnectAsync("token-r");
        var nowUtc = env.NowUtc;
        Guid inUse = Guid.NewGuid(), deprecated = Guid.NewGuid(), attention = Guid.NewGuid(), unpublished = Guid.NewGuid();

        // La versión en uso, en dos WABA: dos sesiones vigentes en una y una respuesta recibida a tiempo sin capturar en la otra.
        var first = await env.SeedBindingAsync(channel.WabaId, "770101", inUse);
        var second = await env.SeedBindingAsync("waba-otra-" + Guid.NewGuid().ToString("N")[..6], "770102", inUse);
        await env.SeedSessionAsync(channel, first, nowUtc.AddHours(-1), nowUtc.AddHours(2));
        await env.SeedSessionAsync(channel, first, nowUtc.AddHours(-1), nowUtc.AddHours(3));
        await env.SeedSessionAsync(channel, second, nowUtc.AddHours(-3), nowUtc.AddHours(-1), attachResponse: true);
        // Una sesión vencida y sin respuesta ya no está abierta.
        await env.SeedSessionAsync(channel, second, nowUtc.AddHours(-3), nowUtc.AddHours(-2));

        var gone = await env.SeedBindingAsync(channel.WabaId, "770103", deprecated);
        await env.SetDeprecationAsync(gone.Id, WhatsAppFlowDeprecationState.Deprecated, nowUtc.AddHours(-4));
        var waiting = await env.SeedBindingAsync(channel.WabaId, "770104", attention);
        await env.SetDeprecationAsync(waiting.Id, WhatsAppFlowDeprecationState.Pending, null);
        var refused = await env.SeedBindingAsync("waba-otra-" + Guid.NewGuid().ToString("N")[..6], "770105", attention);
        await env.SetDeprecationAsync(refused.Id, WhatsAppFlowDeprecationState.NeedsAttention, null);
        await env.SeedBindingAsync(channel.WabaId, "770106", unpublished, publish: false);

        var states = (await env.RetirementAsync([inUse, deprecated, attention, unpublished, Guid.NewGuid()]))
            .ToDictionary(state => state.VersionId);

        Assert.Equal(new StructuredRetirementState(inUse, 3, nowUtc.AddHours(3), State: null, DeprecatedAtUtc: null), states[inUse]);
        Assert.Equal(new StructuredRetirementState(deprecated, 0, null, StructuredDeprecationState.Deprecated, nowUtc.AddHours(-4)),
            states[deprecated]);
        Assert.Equal(new StructuredRetirementState(attention, 0, null, StructuredDeprecationState.NeedsAttention, null), states[attention]);
        Assert.Equal(3, states.Count);
    }

    [Fact]
    public async Task The_worker_deprecates_once_the_last_send_expires()
    {
        var env = await StageAsync("WA Deprecar worker reloj");
        var channel = await env.ConnectAsync("token-a");
        var binding = await env.SeedBindingAsync(channel.WabaId, "440001");
        env.Forms.Retired.Add(binding.VersionId);
        var expiresAtUtc = env.NowUtc.AddHours(1);
        await env.SeedSessionAsync(channel, binding, env.NowUtc.AddMinutes(-10), expiresAtUtc);

        // La sesión vigente frena la deprecación hasta su vencimiento, también un minuto antes.
        await env.RunWorkerAsync();
        var waiting = await env.ReadBindingAsync(binding.Id);
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, waiting.DeprecationState);
        Assert.Equal(expiresAtUtc, waiting.DeprecationNextCheckAtUtc);
        env.Clock.Advance(TimeSpan.FromMinutes(59));
        await env.RunWorkerAsync();
        Assert.Equal(0, env.DeprecationsOf(binding));

        env.Clock.Advance(TimeSpan.FromMinutes(2));
        await env.RunWorkerAsync();

        Assert.Equal(1, env.DeprecationsOf(binding));
        var deprecated = await env.ReadBindingAsync(binding.Id);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, deprecated.DeprecationState);
        Assert.Equal(env.Clock.GetUtcNow().UtcDateTime, deprecated.DeprecatedAtUtc);
    }

    [Fact]
    public async Task An_organization_that_fails_does_not_stop_the_others()
    {
        var first = await StageAsync("WA Deprecar falla A");
        var second = await StageAsync("WA Deprecar falla B", first);
        var bindings = new List<WhatsAppFlowBinding>();
        foreach (var env in new[] { first, second })
        {
            var channel = await env.ConnectAsync("token-" + env.OrganizationId.ToString("N")[..6]);
            var binding = await env.SeedBindingAsync(channel.WabaId, "430001");
            env.Forms.Retired.Add(binding.VersionId);
            bindings.Add(binding);
        }

        // Meta se cae con la primera de las dos que llega: esa organización corta su vuelta y la otra sigue.
        first.Meta.FailFirstOf([.. bindings.Select(binding => binding.MetaFlowId!)]);
        await first.RunWorkerAsync();

        Assert.All(bindings, binding => Assert.Equal(1, first.DeprecationsOf(binding)));
        var states = new[] { await first.ReadBindingAsync(bindings[0].Id), await second.ReadBindingAsync(bindings[1].Id) };
        Assert.Single(states, binding => binding.DeprecationState == WhatsAppFlowDeprecationState.Deprecated);
        Assert.Single(states, binding => binding.DeprecationInFlight && binding.DeprecationState == WhatsAppFlowDeprecationState.Pending);
    }

    [Fact]
    public async Task Two_workers_at_once_call_Meta_a_single_time()
    {
        var env = await StageAsync("WA Deprecar dos workers");
        var channel = await env.ConnectAsync("token-a");
        var binding = await env.SeedBindingAsync(channel.WabaId, "420001");
        env.Forms.Retired.Add(binding.VersionId);
        env.Meta.Delay = TimeSpan.FromMilliseconds(300);

        await Task.WhenAll(env.RunWorkerAsync(), env.RunWorkerAsync());

        Assert.Equal(1, env.DeprecationsOf(binding));
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, (await env.ReadBindingAsync(binding.Id)).DeprecationState);
    }

    [Fact]
    public async Task A_copy_whose_ring_does_not_match_takes_nothing()
    {
        // Copia de AiKeyRingWhatsAppInboundTests (0064 §11): una base propia, porque el control del anillo es de la instalación.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var env = await StageAsync(isolated, "WA Deprecar anillo");
        await using (var scope = env.Host.Services.CreateAsyncScope())
        {
            var checkedRing = await scope.ServiceProvider.GetRequiredService<IAiKeyRingControlService>().CheckAsync(Ct);
            Assert.True(checkedRing.IsSuccess);
            Assert.Empty(checkedRing.Value);
        }

        var channel = await env.ConnectAsync("token-a");
        var binding = await env.SeedBindingAsync(channel.WabaId, "400001");
        env.Forms.Retired.Add(binding.VersionId);
        await using var other = env.Host.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddDataProtection().SetApplicationName("OtraInstalacion")));
        Assert.False(await other.Services.GetRequiredService<AiKeyRingReadiness>().MatchesAsync(Ct));

        await env.RunIterationAsync(other);

        Assert.Empty(env.Meta.Deprecations);
        var untouched = await env.ReadBindingAsync(binding.Id);
        Assert.Null(untouched.DeprecationState);
        Assert.Null(untouched.DeprecationNextCheckAtUtc);

        await env.RunIterationAsync(env.Host);
        Assert.Equal(binding.MetaFlowId, Assert.Single(env.Meta.Deprecations).MetaFlowId);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, (await env.ReadBindingAsync(binding.Id)).DeprecationState);
    }

    private Task<DeprecationEnvironment> StageAsync(string organizationName, DeprecationEnvironment? sameHost = null) =>
        StageAsync(factory, organizationName, sameHost);

    /// <summary>
    /// Una organización con WhatsApp prendido (el servicio salta la que lo tiene apagado), en el host de <paramref name="sameHost"/> o en
    /// uno nuevo con su reloj, su Forms y su Meta de prueba.
    /// </summary>
    private static async Task<DeprecationEnvironment> StageAsync(ApiFactory factory, string organizationName,
        DeprecationEnvironment? sameHost = null)
    {
        var clock = sameHost?.Clock ?? new FakeTimeProvider(Start);
        var forms = sameHost?.Forms ?? new FakeFormSource();
        var meta = sameHost?.Meta ?? new FakeFlowClient();
        var host = sameHost?.Host ?? WhatsAppPrivacyFixture.Host(factory, clock).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => UseFakes(services, forms, meta)));

        Guid ownerId = Guid.Empty;
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
        {
            ownerId = (await services.GetRequiredService<IUserRepository>()
                .CreateAsync("Dueña deprecación", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
        }, Ct);
        var owner = new AccountJourney(ownerId, Email.Create("wa-dep-" + Guid.NewGuid().ToString("N")[..6] + "@example.test").Value);
        var organizationId = await OrganizationJourney.StageAsync(factory, owner, organizationName, Ct);
        await WhatsAppAttentionJourney.EnableAsync(factory, organizationId, Ct);
        return new DeprecationEnvironment(host, clock, forms, meta, organizationId, ownerId);
    }

    /// <summary>Forms dice qué versiones ya no se usan y Meta nunca se llama de verdad.</summary>
    internal static void UseFakes(IServiceCollection services, FakeFormSource forms, FakeFlowClient meta)
    {
        services.RemoveAll<IStructuredFormSource>();
        services.AddScoped<IStructuredFormSource>(_ => forms);
        services.RemoveAll<IWhatsAppFlowClient>();
        services.AddSingleton<IWhatsAppFlowClient>(meta);
    }

    /// <summary>El trabajo programado de una copia, con sus servicios y su anillo, procesando en segundo plano.</summary>
    internal static WhatsAppFlowDeprecationJob Job(IServiceProvider services, TimeProvider clock) =>
        new(services.GetRequiredService<IServiceScopeFactory>(),
            services.GetRequiredService<TenantJobRunner>(),
            Options.Create(new WhatsAppOptions { ProcessInboundInBackground = true }),
            services.GetServices<IKeyRingReadiness>(),
            clock);

    /// <summary>Un binding publicado en Meta, con un id de Flow único en toda la base.</summary>
    internal static WhatsAppFlowBinding PublishedBinding(string wabaId, string metaFlowId, DateTime nowUtc, Guid? versionId = null,
        Guid? publicationId = null, bool publish = true, string fieldMap = "[]")
    {
        var binding = WhatsAppFlowBinding.Create(publicationId ?? Guid.NewGuid(), versionId ?? Guid.NewGuid(), wabaId,
            "Visita · v1 · " + metaFlowId, WhatsAppFlowLimits.Profile, NewHex64(), fieldMap, nowUtc.AddDays(-1));
        // El id de Meta es único en toda la base: cada corrida le suma un sufijo propio.
        binding.RecordMetaFlowId(metaFlowId + Random.Shared.Next(100_000, 999_999), nowUtc.AddDays(-1));
        if (publish) binding.MarkPublished(nowUtc.AddDays(-1));
        else binding.MarkUncertain(WhatsAppFlowPublicationStep.Publish, null, nowUtc.AddDays(-1));
        return binding;
    }

    private sealed record SeededSession(Guid Id, PhoneNumber Phone);

    private sealed class DeprecationEnvironment(
        WebApplicationFactory<Program> host,
        FakeTimeProvider clock,
        FakeFormSource forms,
        FakeFlowClient meta,
        Guid organizationId,
        Guid ownerId)
    {
        public WebApplicationFactory<Program> Host => host;
        public FakeTimeProvider Clock => clock;
        public FakeFormSource Forms => forms;
        public FakeFlowClient Meta => meta;
        public Guid OrganizationId => organizationId;
        public DateTime NowUtc { get; } = Start.UtcDateTime;

        public async Task<WhatsAppChannel> ConnectAsync(string token, string? wabaId = null, DateTime? connectedAtUtc = null)
        {
            var phoneId = WhatsAppAttentionJourney.NewNumberId();
            var channel = WhatsAppChannel.Connect(organizationId, null, phoneId, wabaId ?? "waba-" + phoneId,
                PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, "Org Deprecar", false, true, WhatsAppChannelSource.Signup,
                "America/Argentina/Buenos_Aires", connectedAtUtc ?? NowUtc.AddDays(-1));
            await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
            {
                channel.ProtectSecrets(services.GetRequiredService<IWhatsAppTokenProtector>().Protect(channel.Id, token), null);
                services.GetRequiredService<ISecurityEventRepository>().Add(
                    SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, organizationId, "Test channel", NowUtc.AddDays(-1)));
                services.GetRequiredService<ApplicationDbContext>().Add(channel);
                return Task.CompletedTask;
            }, Ct);
            return channel;
        }

        public async Task RotateTokenAsync(WhatsAppChannel channel, string token)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            var encrypted = scope.ServiceProvider.GetRequiredService<IWhatsAppTokenProtector>().Protect(channel.Id, token);
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
                UPDATE identity."WhatsAppChannels" SET "EncryptedToken" = {encrypted} WHERE "Id" = {channel.Id}
                """, Ct);
        }

        /// <summary>El token del número ya no se puede abrir, como uno cifrado con una clave que se perdió.</summary>
        public async Task BreakTokenAsync(WhatsAppChannel channel)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            byte[] unreadable = [1, 2, 3, 4];
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
                UPDATE identity."WhatsAppChannels" SET "EncryptedToken" = {unreadable} WHERE "Id" = {channel.Id}
                """, Ct);
        }

        public async Task SetStatusAsync(WhatsAppChannel channel, WhatsAppNumberStatus status)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
                UPDATE identity."WhatsAppChannels" SET "Status" = {status.ToString()} WHERE "Id" = {channel.Id}
                """, Ct);
        }

        public Task<WhatsAppFlowBinding> SeedBindingAsync(string wabaId, string metaFlowId, Guid? versionId = null,
            Guid? publicationId = null, bool publish = true) =>
            InTenantAsync(db =>
            {
                var binding = PublishedBinding(wabaId, metaFlowId, NowUtc, versionId, publicationId, publish);
                db.Add(binding);
                return binding;
            });

        public Task<SeededSession> SeedSessionAsync(WhatsAppChannel channel, WhatsAppFlowBinding binding, DateTime sentAtUtc,
            DateTime expiresAtUtc, bool attachResponse = false) =>
            InTenantAsync(db =>
            {
                var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
                var customer = WhatsAppCustomer.Create(phone, sentAtUtc);
                var chat = WhatsAppChat.ForCustomer(channel.Id, phone, customer.Id, sentAtUtc);
                var session = WhatsAppFlowSession.CreateForCustomer(chat.Id, customer.Id, ownerId, binding.VersionId, 1, binding.Id,
                    "Visita", "es-AR", NewHex64(), sentAtUtc, expiresAtUtc, null, null);
                if (attachResponse) session.AttachResponse(Guid.NewGuid());
                db.AddRange(customer, chat, session);
                return new SeededSession(session.Id, phone);
            });

        public async Task<Guid> SeedQueuedReplyAsync(WhatsAppChannel channel, PhoneNumber phone, DateTime occurredAtUtc)
        {
            var messageId = Guid.Empty;
            await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var contact = WhatsAppContact.Create(phone, occurredAtUtc);
                var message = WhatsAppMessage.Create(channel.PhoneNumberId, "wamid.dep." + Guid.NewGuid().ToString("N"),
                    WhatsAppMessage.InboundEventType, WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Interactive,
                    WhatsAppMessageStatus.Pending, occurredAtUtc, occurredAtUtc, contact.Id, channelId: channel.Id,
                    protectedFlowResponse: "protected-nfm-queued");
                db.Set<WhatsAppContact>().Add(contact);
                db.Set<WhatsAppMessage>().Add(message);
                messageId = message.Id;
                return Task.CompletedTask;
            }, Ct);
            return messageId;
        }

        public async Task ProcessReplyAsync(Guid messageId)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
                UPDATE identity."WhatsAppMessages" SET "ProcessedAtUtc" = {NowUtc} WHERE "Id" = {messageId}
                """, Ct);
        }

        /// <summary>La respuesta falló hasta agotar sus intentos: queda sin procesar y sin próximo intento, como la deja la cola.</summary>
        public async Task ExhaustReplyAsync(Guid messageId)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
                UPDATE identity."WhatsAppMessages" SET "NextAttemptAtUtc" = NULL, "Status" = 'Failed' WHERE "Id" = {messageId}
                """, Ct);
        }

        /// <summary>Una vuelta del trabajo sin la guarda del anillo, como la corren las pruebas.</summary>
        public Task RunWorkerAsync() => Job(host.Services, clock).RunOnceAsync(Ct);

        /// <summary>La ejecución programada en esa copia, con la guarda del anillo.</summary>
        public Task RunIterationAsync(WebApplicationFactory<Program> copy) => Job(copy.Services, clock).RunAsync(Ct);

        /// <summary>Las veces que Meta recibió el pedido de deprecar ese Flow; los de otras organizaciones de la base no cuentan.</summary>
        public int DeprecationsOf(WhatsAppFlowBinding binding) => meta.Deprecations.Count(call => call.MetaFlowId == binding.MetaFlowId);

        public async Task SetDeprecationAsync(Guid bindingId, WhatsAppFlowDeprecationState state, DateTime? deprecatedAtUtc)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
                UPDATE tenant."WhatsAppFlowBindings" SET "DeprecationState" = {state.ToString()}, "DeprecatedAtUtc" = {deprecatedAtUtc}
                WHERE "Id" = {bindingId}
                """, Ct);
        }

        // Como lo pregunta Forms: por organización y fuera de toda transacción.
        public async Task<IReadOnlyList<StructuredRetirementState>> RetirementAsync(IReadOnlyCollection<Guid> versionIds)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            return await scope.ServiceProvider.GetRequiredService<IStructuredFormChannel>().GetRetirementAsync(versionIds, Ct);
        }

        public async Task<T> RunAsync<T>(Func<IWhatsAppFlowDeprecationService, Task<T>> action)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            return await action(scope.ServiceProvider.GetRequiredService<IWhatsAppFlowDeprecationService>());
        }

        public async Task<Result> RunAsync(Func<IWhatsAppFlowPublicationService, Task<Result>> action)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            return await action(scope.ServiceProvider.GetRequiredService<IWhatsAppFlowPublicationService>());
        }

        public async Task<WhatsAppFlowBinding> ReadBindingAsync(Guid bindingId)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppFlowBinding>().AsNoTracking()
                .SingleAsync(row => row.Id == bindingId, Ct);
        }

        public async Task<WhatsAppFlowBindingRow?> FindSendableBindingAsync(Guid versionId, string wabaId)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            WhatsAppFlowBindingRow? row = null;
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                row = await scope.ServiceProvider.GetRequiredService<IWhatsAppFlowBindingReader>().FindPublishedAsync(versionId, wabaId, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            return row;
        }

        private async Task<T> InTenantAsync<T>(Func<ApplicationDbContext, T> seed)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            T value = default!;
            var result = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                value = seed(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(result.IsSuccess);
            return value;
        }
    }

    private static string NewHex64() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    internal sealed class FakeFormSource : IStructuredFormSource
    {
        public HashSet<Guid> Retired { get; } = [];

        /// <summary>Las versiones de cada formulario; cuáles ya no se usan lo dice <see cref="Retired"/>.</summary>
        public ConcurrentDictionary<Guid, Guid[]> Versions { get; } = new();

        public Task<bool> IsAvailableAsync(CancellationToken ct) => Task.FromResult(true);

        public Task<PagedResult<StructuredFormChoice>> ListSendableAsync(StructuredRecipient recipient, PagedRequest page, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<StructuredSendableForm?> FindSendableAsync(StructuredRecipient recipient, Guid definitionId, Guid versionId,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> FilterRetiredAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>([.. versionIds.Where(Retired.Contains)]);

        public Task<StructuredRetiredVersions> ListRetiredVersionsAsync(Guid definitionId, Guid? after, int limit, CancellationToken ct)
        {
            Guid[] page = [.. Versions.GetValueOrDefault(definitionId, []).Order().Where(id => after is null || id.CompareTo(after.Value) > 0).Take(limit)];
            return Task.FromResult(new StructuredRetiredVersions([.. page.Where(Retired.Contains)], page.Length == limit ? page[^1] : null));
        }
    }

    internal sealed record MetaCall(string WabaId, string MetaFlowId, string FlowName, string Token);

    internal sealed class FakeFlowClient : IWhatsAppFlowClient
    {
        private readonly ConcurrentQueue<MetaCall> deprecations = new();
        private readonly ConcurrentQueue<MetaCall> checks = new();
        private readonly ConcurrentDictionary<string, byte> failOnce = new(StringComparer.Ordinal);

        public WhatsAppFlowDeprecationOutcome DeprecateOutcome { get; set; } = WhatsAppFlowDeprecationOutcome.Deprecated;
        public WhatsAppFlowDeprecationCheck CheckResult { get; set; } = WhatsAppFlowDeprecationCheck.Uncertain;
        public IReadOnlyList<MetaCall> Deprecations => [.. deprecations];
        public IReadOnlyList<MetaCall> Checks => [.. checks];

        /// <summary>Cuánto tarda Meta en contestar el pedido de deprecar.</summary>
        public TimeSpan Delay { get; set; }

        /// <summary>El pedido queda colgado hasta que quien llama lo corta.</summary>
        public bool NeverAnswers { get; set; }

        /// <summary>Se completa con el primer pedido de deprecar.</summary>
        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>El primer pedido para cualquiera de estos Flows se cae con una excepción; los demás responden normal.</summary>
        public void FailFirstOf(params string[] metaFlowIds)
        {
            foreach (var id in metaFlowIds) failOnce[id] = 0;
        }

        public async Task<WhatsAppFlowDeprecationOutcome> DeprecateAsync(string wabaId, string metaFlowId, string flowName, string token,
            CancellationToken ct)
        {
            deprecations.Enqueue(new MetaCall(wabaId, metaFlowId, flowName, token));
            Asked.TrySetResult();
            if (NeverAnswers) await Task.Delay(Timeout.Infinite, ct);
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct);
            if (failOnce.TryRemove(metaFlowId, out _))
            {
                failOnce.Clear();
                throw new HttpRequestException("Meta no responde");
            }

            return DeprecateOutcome;
        }

        public Task<WhatsAppFlowDeprecationCheck> CheckDeprecationAsync(string wabaId, string metaFlowId, string flowName, string token,
            CancellationToken ct)
        {
            checks.Enqueue(new MetaCall(wabaId, metaFlowId, flowName, token));
            return Task.FromResult(CheckResult);
        }

        /// <summary>Cómo contesta Meta el pedido de publicar un Flow nuevo y su verificación.</summary>
        public WhatsAppFlowHttpOutcome PublishOutcome { get; set; } = WhatsAppFlowHttpOutcome.Success;

        private readonly ConcurrentDictionary<string, string> assets = new(StringComparer.Ordinal);

        public Task<WhatsAppFlowAccountCheckResult> CheckWabaPhonesAsync(string wabaId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.Success));

        public Task<WhatsAppFlowCreateResult> CreateAsync(string wabaId, string token, string flowName, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowCreateResult(WhatsAppFlowHttpOutcome.Success,
                "77" + Random.Shared.NextInt64(1_000_000_000, 10_000_000_000).ToString(CultureInfo.InvariantCulture)));

        public Task<WhatsAppFlowUploadResult> UploadFlowJsonAsync(string metaFlowId, string token, byte[] flowJsonUtf8, CancellationToken ct)
        {
            assets[metaFlowId] = Convert.ToHexStringLower(SHA256.HashData(flowJsonUtf8));
            return Task.FromResult(new WhatsAppFlowUploadResult(WhatsAppFlowHttpOutcome.Success, []));
        }

        public Task<WhatsAppFlowPublishResult> PublishAsync(string metaFlowId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowPublishResult(PublishOutcome, []));

        public Task<WhatsAppFlowVerifyResult> VerifyAsync(string wabaId, string metaFlowId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowVerifyResult(PublishOutcome, WhatsAppFlowRemoteStatus.Published, assets.GetValueOrDefault(metaFlowId)));

        public Task<WhatsAppFlowPreviewResult> GetPreviewAsync(string metaFlowId, string token, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}

/// <summary>Las fases como las llama una prueba que mira un paso suelto: la primera página, y un turno sin haber mirado nada antes.</summary>
internal static class FlowDeprecationPhases
{
    internal static async Task<Result> MarkRetiredAsync(this IWhatsAppFlowDeprecationService service, CancellationToken ct) =>
        await service.MarkRetiredAsync(after: null, ct);

    internal static Task<Result<WhatsAppFlowDeprecationWork?>> ReserveAsync(this IWhatsAppFlowDeprecationService service, CancellationToken ct) =>
        service.ReserveAsync(new HashSet<Guid>(), ct);
}

using System.Collections.Concurrent;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// ADR 0080 (KAN-700): las acciones de las respuestas se reparten por organización. Acme recibe 25 respuestas y Beta una, con un
/// PDF lento: en la cola hay un solo turno de cada una, el de Acme hace un tramo de 10 y vuelve al final, y el PDF de Beta sale
/// antes que el último de Acme. Un turno que no es el vigente termina sin trabajar, el sobre por ejecución de la versión anterior
/// solo despierta la fila, y el rescate vuelve a encolar el turno que se perdió sin sumarle otro a quien ya tiene uno.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormActionFairnessTests(ApiFactory factory)
{
    private const int AcmeRecords = 25;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Twenty_five_responses_of_one_organization_do_not_hold_back_the_pdf_of_another()
    {
        var built = new ConcurrentQueue<Guid>();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFormActionEffect>();
            services.AddScoped<IFormActionEffect>(_ => new SlowPdf(built));
        }));
        var (acmeOwner, acme, acmeOwnerId) = await FormsTestData.BusinessAsync(factory, host, "Turnos de Acme");
        var (betaOwner, beta, betaOwnerId) = await FormsTestData.BusinessAsync(factory, host, "Turnos de Beta");
        using var acmeClient = acmeOwner;
        using var betaClient = betaOwner;

        // Llegan las 25 de Acme y, después, la de Beta: cada respuesta deja su fila y la organización, un solo turno.
        var acmeRecords = await CaptureAsync(host, acme, acmeOwnerId, AcmeRecords);
        var betaRecord = Assert.Single(await CaptureAsync(host, beta, betaOwnerId, 1));
        Assert.Equal(1, await TurnsAsync(host, acme));
        Assert.Equal(1, await TurnsAsync(host, beta));

        // La cola los atiende en orden: el turno de Acme hace un tramo de 10 y vuelve al final, detrás del de Beta.
        Assert.True((await FormActionTurns.RunQueuedAsync(host, acme, Ct)).IsSuccess);
        Assert.Equal(10, built.Count);
        Assert.Equal(1, await TurnsAsync(host, acme));
        Assert.True((await FormActionTurns.RunQueuedAsync(host, beta, Ct)).IsSuccess);
        Assert.Equal(betaRecord, built.Last());
        Assert.Equal(0, await TurnsAsync(host, beta));
        Assert.Equal(AcmeRecords - 10, await CountAsync(host, acme, FormActionExecutionState.Pending));

        // Un turno de más (con el id de una marca vieja, o de la versión anterior, sin id) termina sin trabajar ni encolar.
        var before = built.Count;
        Assert.True((await RunAsync(host, new ExecuteFormAction(acme, Guid.NewGuid()))).IsSuccess);
        Assert.True((await RunAsync(host, new ExecuteFormAction(acme))).IsSuccess);
        Assert.Equal(before, built.Count);
        Assert.Equal(1, await TurnsAsync(host, acme));

        // El rescate no le suma otro turno a Acme, que tiene el suyo en la cola, ni a Beta, que no tiene nada pendiente.
        await RescueAsync(host);
        Assert.Equal(1, await TurnsAsync(host, acme));
        Assert.Equal(0, await TurnsAsync(host, beta));

        // El turno se pierde y su marca vence (la cola de muertos, una copia caída): el rescate lo vuelve a encolar.
        await FormActionTurns.LoseAsync(host, acme, Ct);
        Assert.Equal(0, await TurnsAsync(host, acme));
        await RescueAsync(host);
        Assert.Equal(1, await TurnsAsync(host, acme));

        // Lo que queda de Acme sale en dos tramos más y la cadena termina sin dejar turno.
        Assert.True((await FormActionTurns.RunQueuedAsync(host, acme, Ct)).IsSuccess);
        Assert.True((await FormActionTurns.RunQueuedAsync(host, acme, Ct)).IsSuccess);
        Assert.Equal(AcmeRecords + 1, built.Count);
        Assert.Equal(acmeRecords.Order(), built.Where(id => id != betaRecord).Order());
        Assert.Equal(AcmeRecords, await CountAsync(host, acme, FormActionExecutionState.Done));
        Assert.Equal(0, await TurnsAsync(host, acme));
        Assert.Equal(0, await DueAsync(host, acme));
    }

    [Fact]
    public async Task An_old_version_envelope_only_wakes_its_row_and_the_turn_runs_it()
    {
        var built = new ConcurrentQueue<Guid>();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFormActionEffect>();
            services.AddScoped<IFormActionEffect>(_ => new SlowPdf(built));
        }));
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Sobres viejos");
        using var client = owner;
        var recordId = Assert.Single(await CaptureAsync(host, tenantId, ownerId, 1));
        await FormActionTurns.LoseAsync(host, tenantId, Ct);
        var executionId = await InTenantAsync(host, tenantId, async sp =>
        {
            var row = await Db(sp).Set<FormActionExecution>().SingleAsync(action => action.RecordId == recordId, Ct);
            // Como una fila que la versión anterior dejó sin próxima vez: solo la despierta su sobre.
            await Db(sp).Set<FormActionExecution>().Where(action => action.Id == row.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(action => action.NextAttemptAtUtc, (DateTime?)null), Ct);
            return row.Id;
        });

        var woke = await InTenantAsync(host, tenantId, sp => sp.GetRequiredService<IQueuedMessageConsumer<NotifyStalledFormAction>>()
            .ConsumeAsync(new NotifyStalledFormAction(tenantId, executionId), Ct));
        Assert.True(woke.IsSuccess);
        Assert.Empty(built);
        Assert.Equal(1, await TurnsAsync(host, tenantId));
        Assert.True((await FormActionTurns.RunQueuedAsync(host, tenantId, Ct)).IsSuccess);
        Assert.Equal([recordId], built.ToArray());
        Assert.Equal(0, await TurnsAsync(host, tenantId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_activation_resumes_101_actions_and_pages_publications_across_hosts(bool startup)
    {
        // Sin rescate al arrancar la segunda copia ni por calendario. Solo escucha RabbitMQ.
        await using var isolated = new ApiFactory { BackgroundJobs = false };
        await isolated.InitializeAsync();
        var built = new ConcurrentQueue<Guid>();
        WebApplicationFactory<Program> Host(bool consume) => isolated.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Forms:ActionWorkerEnabled", consume ? "true" : "false");
            builder.UseSetting("Forms:PublicationWorkerEnabled", "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IFormActionEffect>();
                services.AddScoped<IFormActionEffect>(_ => new SlowPdf(built));
            });
        });

        await using var producer = Host(false);
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(isolated, producer, "Reactivación por páginas");
        using var client = owner;
        var records = await CaptureAsync(producer, tenantId, ownerId, 101);
        await FormActionTurns.LoseAsync(producer, tenantId, Ct);
        var ids = Enumerable.Range(0, 103).Select(_ => Guid.NewGuid()).Order().ToArray();
        var nowUtc = producer.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var dueUtc = nowUtc.AddHours(1);
        await InTenantAsync(producer, tenantId, sp => sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = Db(sp);
            await db.Set<FormActionExecution>().Where(action => action.TenantId == tenantId)
                .ExecuteUpdateAsync(set => set.SetProperty(action => action.NextAttemptAtUtc, (DateTime?)null), ct);
            foreach (var id in ids.Take(100))
                db.Add(FormPublicationWork.Create(id, tenantId, ownerId, "es-AR", "UTC"));
            // La segunda página recupera el lease vencido, respeta el vigente y conserva el horario futuro.
            var expired = FormPublicationWork.Create(ids[100], tenantId, ownerId, "es-AR", "UTC");
            var held = FormPublicationWork.Create(ids[101], tenantId, ownerId, "es-AR", "UTC");
            Assert.True(expired.Claim(nowUtc.AddMinutes(-2), TimeSpan.FromMinutes(1)));
            Assert.True(held.Claim(nowUtc, TimeSpan.FromHours(1)));
            db.AddRange(expired, held, FormPublicationWork.Create(ids[102], tenantId, ownerId, "es-AR", "UTC", dueUtc));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));

        if (startup)
        {
            await using var scope = producer.Services.CreateAsyncScope();
            foreach (var participant in scope.ServiceProvider.GetServices<IBackgroundSafetyNetParticipant>()
                .Where(item => item is FormActionSafetyNetParticipant or FormPublicationSafetyNetParticipant))
                await participant.RunAsync(nowUtc, Ct);
        }
        else
        {
            await InTenantAsync(producer, tenantId, sp => sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                foreach (var observer in sp.GetServices<IModuleActivationObserver>())
                    await observer.OnModuleActivatedAsync(tenantId, "forms", ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct));
            // El guardado central solo emite la señal. La primera página la arma el consumidor.
            Assert.Equal(0, await DueAsync(producer, tenantId));
            Assert.Equal(0, await TurnsAsync(producer, tenantId));
            Assert.Equal(0, await PublicationCountAsync());
            var first = Assert.Single(await DispatchTestEvents.PendingAsync(producer.Services, "forms.resume-activation", Ct));
            var message = first.Message.Deserialize<ResumeFormActivation>()!;
            Assert.Equal(tenantId, message.TenantId);
            Assert.Equal(Guid.Empty, message.AfterPublicationId);
            Assert.Equal(Guid.AllBitsSet, message.LastPublicationId);
            Assert.Equal(Guid.Empty, message.AfterActionId);
            var applied = await InTenantAsync(producer, tenantId, sp =>
                sp.GetRequiredService<IQueuedMessageConsumer<ResumeFormActivation>>().ConsumeAsync(message, Ct));
            Assert.True(applied.IsSuccess, applied.Error.Code);
            await DispatchTestEvents.TakeAsync(producer.Services, "forms.resume-activation", first.EventId, Ct);
        }
        Assert.Equal(100, await DueAsync(producer, tenantId));
        Assert.Equal(1, await TurnsAsync(producer, tenantId));
        Assert.Equal(startup ? 101 : 100, await PublicationCountAsync());
        var resume = Assert.Single(await DispatchTestEvents.PendingAsync(producer.Services, "forms.resume-activation", Ct));
        Assert.Equal(tenantId, resume.TenantId);
        Assert.Null(resume.DeliveryAt);

        await using var consumer = Host(true);
        using var start = consumer.CreateClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(90));
        while (built.Count < records.Length || await CountAsync(producer, tenantId, FormActionExecutionState.Done) < records.Length)
            await Task.Delay(150, timeout.Token);

        Assert.Equal(records.Order(), built.Order());
        Assert.Equal(101, await PublicationCountAsync());
        Assert.Equal(0, await DueAsync(producer, tenantId));
        var scheduled = (await DispatchTestEvents.PendingAsync(producer.Services, "forms.execute-publication", Ct))
            .Where(row => row.DeliveryAt.HasValue).Select(row => row.DeliveryAt!.Value);
        if (startup) Assert.Empty(scheduled);
        else Assert.InRange(Assert.Single(scheduled), dueUtc.AddSeconds(-5), dueUtc.AddSeconds(5));

        // Un sobre demorado no reabre un módulo que Plataforma volvió a apagar.
        await FormPublicationExecutionTests.SetFormsEnabledAsync(producer.Services, tenantId, enabled: false);
        var late = new ResumeFormActivation(tenantId, nowUtc, ids[99], ids[100], null);
        var stopped = await InTenantAsync(producer, tenantId, sp =>
            sp.GetRequiredService<IQueuedMessageConsumer<ResumeFormActivation>>().ConsumeAsync(late, Ct));
        Assert.True(stopped.IsSuccess);
        Assert.Equal(101, await PublicationCountAsync());

        async Task<int> PublicationCountAsync() =>
            (await DispatchTestEvents.PendingAsync(producer.Services, "forms.execute-publication", Ct))
                .Count(row => row.DeliveryAt is null);
    }

    internal static async Task<Guid[]> CaptureAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid ownerId, int count)
    {
        var capture = await FormActionExecutionTests.PrepareCaptureAsync(host.Services, tenantId, ownerId,
            [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.BuildPdf)])]);
        var records = new Guid[count];
        for (var index = 0; index < count; index++)
        {
            var input = capture with { SourceKey = $"whatsapp:{Guid.NewGuid():N}" };
            var saved = await FormActionExecutionTests.AsCaptureScopeAsync(host.Services, tenantId,
                services => services.GetRequiredService<IFormRecordService>().CaptureAsync(input, Ct));
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
            records[index] = saved.Value.RecordId;
        }
        return records;
    }

    private static async Task<Result> RunAsync(WebApplicationFactory<Program> host, ExecuteFormAction turn) =>
        await InTenantAsync(host, turn.TenantId!.Value,
            sp => sp.GetRequiredService<IQueuedMessageConsumer<ExecuteFormAction>>().ConsumeAsync(turn, Ct));

    private static async Task RescueAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetServices<IBackgroundSafetyNetParticipant>().OfType<FormActionSafetyNetParticipant>().Single()
            .RunAsync(scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, Ct);
    }

    internal static Task<int> CountAsync(WebApplicationFactory<Program> host, Guid tenantId, FormActionExecutionState state) =>
        InTenantAsync(host, tenantId, sp => Db(sp).Set<FormActionExecution>().CountAsync(row => row.State == state, Ct));

    private static Task<int> DueAsync(WebApplicationFactory<Program> host, Guid tenantId) =>
        InTenantAsync(host, tenantId, sp => Db(sp).Set<FormActionExecution>().CountAsync(row => row.NextAttemptAtUtc != null, Ct));

    private static async Task<int> TurnsAsync(WebApplicationFactory<Program> host, Guid tenantId) =>
        (await FormActionTurns.QueuedAsync(host, tenantId, Ct)).Count;

    private static ApplicationDbContext Db(IServiceProvider sp) => sp.GetRequiredService<ApplicationDbContext>();

    private static async Task<T> InTenantAsync<T>(WebApplicationFactory<Program> host, Guid id, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id);
        return await work(scope.ServiceProvider);
    }

    /// <summary>Un PDF lento: tarda en prepararse y anota la respuesta al confirmarse.</summary>
    internal sealed class SlowPdf(ConcurrentQueue<Guid> built) : IFormActionEffect
    {
        public FormRuleActionKind Kind => FormRuleActionKind.BuildPdf;

        public async Task<IFormPreparedAction> PrepareAsync(FormActionContext context, CancellationToken ct)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), ct);
            return new Built(built);
        }

        public Task<IFormPreparedAction> ReconcileAsync(FormActionContext context, CancellationToken ct) =>
            Task.FromResult<IFormPreparedAction>(new Built(built));
    }

    private sealed class Built(ConcurrentQueue<Guid> built) : IFormPreparedAction
    {
        public Task<FormActionOutcome> ApplyAsync(FormRecord record, FormActionExecution execution, CancellationToken ct)
        {
            built.Enqueue(record.Id);
            return Task.FromResult(FormActionOutcome.Done);
        }
    }
}

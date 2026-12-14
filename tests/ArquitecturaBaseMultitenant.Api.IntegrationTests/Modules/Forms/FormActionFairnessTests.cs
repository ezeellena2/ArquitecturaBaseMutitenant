using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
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

    private static async Task<Guid[]> CaptureAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid ownerId, int count)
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

    private static Task<int> CountAsync(WebApplicationFactory<Program> host, Guid tenantId, FormActionExecutionState state) =>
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
    private sealed class SlowPdf(ConcurrentQueue<Guid> built) : IFormActionEffect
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

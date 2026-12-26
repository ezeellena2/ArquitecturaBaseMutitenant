using System.Linq.Expressions;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

[Collection(ApiTestGroup.Name)]
public sealed class AssistantFinanceTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTime NowUtc = new(2026, 10, 10, 12, 0, 0, DateTimeKind.Utc);
    private static Money Usd(decimal amount) => new(amount, CurrencyCode.Create("USD").Value);
    private static AssistantPriceSnapshot Price() => AssistantPriceSnapshot.Create(Guid.CreateVersion7(), "fixture-haiku", "price-v1",
        Usd(.1m), Usd(.5m), Usd(.125m), Usd(.2m), Usd(.01m), null, null, null, null, null, null);
    private static FakeTimeProvider Clock(DateTime nowUtc) => new(new DateTimeOffset(nowUtc));

    [Fact]
    public async Task Platform_fifty_is_per_organization_shared_by_personal_and_operator_and_own_is_independent()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var personalId = await AssistantTestData.ActiveTenantAsync(client);
        var firstId = await OrganizationJourney.StageAsync(factory, account, "Finance shared first", Ct);
        var secondId = await OrganizationJourney.StageAsync(factory, account, "Finance shared second", Ct);
        var personal = new AssistantFinancialBinding(account.UserId, Access.Consumer, personalId);
        var first = new AssistantFinancialBinding(account.UserId, Access.Business, firstId);
        var second = new AssistantFinancialBinding(account.UserId, Access.Business, secondId);
        for (var i = 0; i < 40; i++) await AdmitAndCompleteAsync(factory, personal);
        using (var scope = factory.Services.CreateScope())
        {
            var quota = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantPlatformKeyDailyQuota>()
                .AsNoTracking().SingleAsync(row => row.UserId == account.UserId && row.DayUtc == DateOnly.FromDateTime(NowUtc), Ct);
            Assert.Null(quota.OrganizationId);
            Assert.Equal(10, AssistantLimitGuard.Describe(quota.ConsumedQueries, quota.ReservedQueries, 50, NowUtc).Remaining);
        }
        for (var i = 0; i < 10; i++) await AdmitAndCompleteAsync(factory, personal);
        var exhausted = await ReserveAsync(factory, personal, Guid.CreateVersion7());
        Assert.Equal(AssistantErrors.LimitDailyReachedCode, exhausted.Error.Code);
        Assert.Equal(new DateTime(2026, 10, 11, 0, 0, 0, DateTimeKind.Utc), exhausted.Error.Metadata!["dailyResetAtUtc"]);
        // 271: fuera de una organización el cupo es uno, también para Plataforma. This technical assertion exercises the
        // global key only; it does not grant a personal account operator access.
        var globalBinding = new AssistantFinancialBinding(account.UserId, Access.Platform, null);
        Assert.Equal(AssistantErrors.LimitDailyReachedCode, (await ReserveAsync(factory, globalBinding, Guid.CreateVersion7())).Error.Code);
        // Cada organización tiene su propio cupo con la clave de la plataforma, intacto aunque el personal se haya agotado.
        Assert.True((await ReserveAsync(factory, first, Guid.CreateVersion7())).IsSuccess);
        Assert.True((await ReserveAsync(factory, second, Guid.CreateVersion7())).IsSuccess);
        using (var scope = factory.Services.CreateScope())
        {
            var quotas = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantPlatformKeyDailyQuota>()
                .AsNoTracking().Where(row => row.UserId == account.UserId).ToArrayAsync(Ct);
            Assert.Equal(3, quotas.Length);
            Assert.Equal(1, Assert.Single(quotas, row => row.OrganizationId == firstId).ReservedQueries);
            Assert.Equal(1, Assert.Single(quotas, row => row.OrganizationId == secondId).ReservedQueries);
            Assert.Equal(50, Assert.Single(quotas, row => row.OrganizationId is null).ConsumedQueries);
        }
        Assert.True((await ReserveAsync(factory, first, Guid.CreateVersion7(), mode: AssistantMode.OwnKey)).IsSuccess);
        Assert.True((await ReserveAsync(factory, second, Guid.CreateVersion7(), mode: AssistantMode.OwnKey)).IsSuccess);
        // 271: fuera de una organización el día corta a la medianoche de la zona del perfil (Nueva York, UTC-4), no a la de UTC.
        var stillToday = await ReserveAsync(factory, personal, Guid.CreateVersion7(), NowUtc.Date.AddDays(1), zone: "America/New_York");
        Assert.Equal(AssistantErrors.LimitDailyReachedCode, stillToday.Error.Code);
        Assert.Equal(new DateTime(2026, 10, 11, 4, 0, 0, DateTimeKind.Utc), stillToday.Error.Metadata!["dailyResetAtUtc"]);
        var nextDay = await ReserveAsync(factory, personal, Guid.CreateVersion7(), NowUtc.Date.AddDays(1).AddHours(4), zone: "America/New_York");
        Assert.True(nextDay.IsSuccess);
        Assert.Equal(Usd(1000m), nextDay.Value.MonthlyBudget); // KAN-49: Consumer binds the global Personal monthly budget (scope Global/Personal).
    }

    [Theory]
    [InlineData(Access.Business, AssistantMode.PlatformKey)]
    [InlineData(Access.Business, AssistantMode.OwnKey)]
    [InlineData(Access.Consumer, AssistantMode.PlatformKey)]
    public async Task Changing_the_time_zone_in_the_middle_of_the_day_never_opens_another_quota(Access access, AssistantMode mode)
    {
        const string here = "America/Argentina/Buenos_Aires", ahead = "Pacific/Kiritimati";
        var binding = access == Access.Business ? await BusinessAsync() : await PersonalAsync();
        var hereMidnightUtc = new DateTime(2026, 10, 11, 3, 0, 0, DateTimeKind.Utc);
        var consumed = (await ReserveLimitedAsync(factory, binding, mode, here)).Value;
        Assert.True((await CompleteAsync(factory, binding, consumed.Id, invoke: true)).IsSuccess);
        Assert.True((await ReserveLimitedAsync(factory, binding, mode, here)).IsSuccess);

        // En la zona nueva ya es el día siguiente: otra fila, con lo gastado y lo reservado en el día que no terminó.
        var moved = (await ReserveLimitedAsync(factory, binding, mode, ahead)).Value;
        Assert.Equal(consumed.DayUtc.AddDays(1), moved.DayUtc);
        foreach (var zone in new[] { ahead, here })
        {
            var refused = await ReserveLimitedAsync(factory, binding, mode, zone);
            Assert.Equal(AssistantErrors.LimitDailyReachedCode, refused.Error.Code);
            // Una subida se rechaza igual que el turno, con la misma hora.
            var upload = await CheckLimitedAsync(factory, binding, mode, zone);
            Assert.Equal(refused.Error.Metadata!["dailyResetAtUtc"], upload.Error.Metadata!["dailyResetAtUtc"]);
            if (zone == ahead) Assert.Equal(hereMidnightUtc, refused.Error.Metadata["dailyResetAtUtc"]);
        }

        // Lo que se le prometió a la persona se cumple: a esa hora termina el día anterior y vuelven esas dos consultas, no más.
        Assert.True((await CheckLimitedAsync(factory, binding, mode, ahead, hereMidnightUtc)).IsSuccess);
        Assert.True((await ReserveLimitedAsync(factory, binding, mode, ahead, hereMidnightUtc)).IsSuccess);
        Assert.True((await ReserveLimitedAsync(factory, binding, mode, ahead, hereMidnightUtc)).IsSuccess);
        Assert.Equal(AssistantErrors.LimitDailyReachedCode, (await ReserveLimitedAsync(factory, binding, mode, ahead, hereMidnightUtc)).Error.Code);
    }

    [Fact]
    public async Task Two_hosts_that_see_different_time_zones_compete_for_the_same_quota()
    {
        using var replica = factory.WithWebHostBuilder(_ => { });
        _ = replica.Services;
        for (var round = 0; round < 5; round++)
        {
            var binding = await BusinessAsync();
            var attempts = await Task.WhenAll(
                ReserveLimitedAsync(factory, binding, AssistantMode.PlatformKey, "UTC", limit: 1),
                ReserveLimitedAsync(replica, binding, AssistantMode.PlatformKey, "Pacific/Kiritimati", limit: 1));
            Assert.Single(attempts, attempt => attempt.IsSuccess);
        }
    }

    /// <summary>Mientras conviven dos versiones, la anterior no guarda el fin del día: su fila cuenta en su fecha y no frena otra.</summary>
    [Fact]
    public async Task A_quota_row_written_by_the_previous_version_still_counts_on_its_own_date()
    {
        var binding = await BusinessAsync();
        for (var index = 0; index < 3; index++) Assert.True((await ReserveLimitedAsync(factory, binding, AssistantMode.PlatformKey, "UTC")).IsSuccess);
        using (var scope = factory.Services.CreateScope())
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantPlatformKeyDailyQuota>()
                .Where(row => row.UserId == binding.UserId).ExecuteUpdateAsync(set => set.SetProperty(row => row.ExpiresAtUtc, (DateTime?)null), Ct));

        Assert.Equal(AssistantErrors.LimitDailyReachedCode, (await ReserveLimitedAsync(factory, binding, AssistantMode.PlatformKey, "UTC")).Error.Code);
        Assert.True((await ReserveLimitedAsync(factory, binding, AssistantMode.PlatformKey, "UTC", NowUtc.AddDays(1))).IsSuccess);
    }

    [Fact]
    public async Task Two_hosts_serialize_daily_quota_and_budget_without_overspending()
    {
        var binding = await BusinessAsync();
        using var replica = factory.WithWebHostBuilder(_ => { });
        _ = replica.Services;
        var attempts = await Task.WhenAll(Enumerable.Range(0, 51).Select(index =>
            ReserveAsync(index % 2 == 0 ? factory : replica, binding, Guid.CreateVersion7())));
        Assert.Equal(50, attempts.Count(row => row.IsSuccess));
        Assert.Equal(AssistantErrors.LimitDailyReachedCode, Assert.Single(attempts, row => row.IsFailure).Error.Code);
        foreach (var admitted in attempts.Where(row => row.IsSuccess)) await CompleteAsync(factory, binding, admitted.Value.Id, invoke: false);
        using var client = AssistantTestData.Client(factory);
        var another = await AccountJourney.RegisterAsync(factory, client, Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, binding.ScopeTenantId!.Value, another.UserId, Ct);
        var otherBinding = binding with { UserId = another.UserId };
        var budgetAttempts = await Task.WhenAll(ReserveAsync(factory, binding, Guid.CreateVersion7(), budget: .06m),
            ReserveAsync(replica, otherBinding, Guid.CreateVersion7(), budget: .06m));
        Assert.Single(budgetAttempts, row => row.IsSuccess);
        Assert.Equal(AssistantErrors.LimitMonthlyReachedCode, Assert.Single(budgetAttempts, row => row.IsFailure).Error.Code);
        var active = Assert.Single(budgetAttempts, row => row.IsSuccess).Value;
        Assert.Equal(.05632m, active.ReservedCost.Amount);
        Assert.True((await CompleteAsync(factory, active.IsBoundTo(binding) ? binding : otherBinding, active.Id, invoke: true)).IsSuccess);
        Assert.True((await ReserveAsync(replica, otherBinding, Guid.CreateVersion7(), budget: .06m)).IsSuccess);
    }

    [Fact]
    public async Task Before_invocation_releases_but_after_invocation_consumes_and_double_completion_does_not_duplicate()
    {
        var binding = await BusinessAsync();
        var before = (await ReserveAsync(factory, binding, Guid.CreateVersion7())).Value;
        await CompleteAsync(factory, binding, before.Id, invoke: false);
        var replay = await ReserveAsync(factory, binding, before.Id);
        Assert.Equal(AssistantFinancialState.Released, replay.Value.State);
        var cannotInvoke = await WriteAsync(factory, binding, async services =>
        {
            var result = await Writer(services).BeginCallAsync(binding, before.Id, 1, false, Ct);
            return result.IsSuccess ? Result.Success() : result.Error;
        });
        Assert.Equal(AssistantErrors.TurnInProgressCode, cannotInvoke.Error.Code);
        var after = (await ReserveAsync(factory, binding, Guid.CreateVersion7())).Value;
        await CompleteAsync(factory, binding, after.Id, invoke: true);
        await CompleteAsync(factory, binding, after.Id, invoke: false);
        using var scope = factory.Services.CreateScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(binding.ScopeTenantId!.Value);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var quota = await db.Set<AssistantPlatformKeyDailyQuota>().AsNoTracking().SingleAsync(row => row.UserId == binding.UserId, Ct);
        Assert.Equal(0, quota.ReservedQueries); Assert.Equal(1, quota.ConsumedQueries);
        Assert.Single(await db.Set<AssistantUsageFact>().Where(row => row.OperationId == after.Id).ToArrayAsync(Ct));
        Assert.Equal(.00015m, (await db.Set<AssistantFinancialCall>().AsNoTracking().SingleAsync(row => row.OperationId == after.Id, Ct)).Cost.Amount);
    }

    [Fact]
    public async Task Mirror_and_private_fact_rollback_together_and_RLS_hides_other_organization_and_platform_has_no_chat_content()
    {
        var binding = await BusinessAsync();
        var other = await BusinessAsync();
        var operation = (await ReserveAsync(factory, binding, Guid.CreateVersion7())).Value;
        var rollback = await CompleteAsync(factory, binding, operation.Id, invoke: true, rollback: true);
        Assert.True(rollback.IsFailure);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(AssistantFinancialState.Reserved, (await db.Set<AssistantFinancialOperation>().AsNoTracking().SingleAsync(row => row.Id == operation.Id, Ct)).State);
            Assert.Empty(await db.Set<AssistantFinancialCall>().Where(row => row.OperationId == operation.Id).ToArrayAsync(Ct));
        }
        await CompleteAsync(factory, binding, operation.Id, invoke: true);
        using (var scope = factory.Services.CreateScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(other.ScopeTenantId!.Value);
            var services = scope.ServiceProvider;
            Assert.Empty(await services.GetRequiredService<ApplicationDbContext>().Set<AssistantUsageFact>().Where(row => row.OperationId == operation.Id).ToArrayAsync(Ct));
            Assert.Empty(await services.GetRequiredService<IAssistantFinanceReader>().ListBusinessAsync(NowUtc.Date, NowUtc.Date.AddDays(1), Ct));
        }
        using (var scope = factory.Services.CreateScope())
        {
            var row = Assert.Single((await scope.ServiceProvider.GetRequiredService<IAssistantFinanceReader>()
                .ListPlatformAsync(NowUtc.Date, NowUtc.Date.AddDays(1), Ct)), row => row.OrganizationId == binding.ScopeTenantId);
            Assert.Equal(.00015m, row.Cost.Amount); Assert.Equal(1, row.Queries);
            Assert.Equal(1000, row.InputTokens); Assert.Equal(100, row.OutputTokens);
            Assert.Equal(1000m, row.MonthlyBudget!.Amount);
        }
        await using var runtime = new NpgsqlConnection(factory.RuntimeConnectionString);
        await runtime.OpenAsync(Ct);
        await using var privacy = new NpgsqlCommand("""
            SELECT count(*) FROM information_schema.columns WHERE table_schema='platform'
            AND table_name IN ('AssistantFinancialOperations','AssistantFinancialCalls','AssistantBudgetMonths','AssistantPlatformKeyDailyQuotas')
            AND (column_name ILIKE '%Conversation%' OR column_name ILIKE '%Text%' OR column_name ILIKE '%PromptJson%')
            -- El correlativo UUID del canal de E23 permite atribuir uso sin exponer contenido de la conversación.
            AND NOT (table_name = 'AssistantFinancialOperations' AND column_name = 'ChannelConversationId' AND data_type = 'uuid');
            """, runtime);
        Assert.Equal(0L, await privacy.ExecuteScalarAsync(Ct));
        await using var rls = new NpgsqlCommand("SELECT count(*) FROM tenant.\"AssistantUsageFacts\" WHERE \"OperationId\"=@id", runtime);
        rls.Parameters.AddWithValue("id", operation.Id);
        Assert.Equal(0L, await rls.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task Civil_month_uses_real_DST_boundaries_and_zone_change_keeps_the_existing_snapshot()
    {
        var binding = await BusinessAsync();
        var marchUtc = new DateTime(2026, 3, 15, 12, 0, 0, DateTimeKind.Utc);
        var first = (await ReserveAsync(factory, binding, Guid.CreateVersion7(), marchUtc, zone: "America/New_York")).Value;
        var changed = (await ReserveAsync(factory, binding, Guid.CreateVersion7(), marchUtc, zone: "America/Argentina/Buenos_Aires")).Value;
        Assert.Equal(first.BudgetMonthId, changed.BudgetMonthId);
        using var scope = factory.Services.CreateScope();
        var month = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantBudgetMonth>().AsNoTracking()
            .SingleAsync(row => row.Id == first.BudgetMonthId, Ct);
        Assert.Equal(new DateTime(2026, 3, 1, 5, 0, 0, DateTimeKind.Utc), month.StartUtc);
        Assert.Equal(new DateTime(2026, 4, 1, 4, 0, 0, DateTimeKind.Utc), month.EndUtc);
        Assert.Equal("America/New_York", month.TimeZoneId);
    }

    [Fact]
    public async Task Technical_reconciliation_survives_content_deletion_without_recreating_private_content()
    {
        var binding = await BusinessAsync();
        var operation = (await ReserveAsync(factory, binding, Guid.CreateVersion7())).Value;
        await WriteAsync(factory, binding, async services =>
        {
            Assert.True((await Writer(services).BeginCallAsync(binding, operation.Id, 1, false, Ct)).IsSuccess);
            return Result.Success();
        });
        await WriteAsync(factory, binding, async services =>
        {
            var participant = services.GetRequiredService<IEnumerable<IAccountDeletionParticipant>>()
                .Single(row => row.GetType().Name == "AssistantAccountDeletionParticipant");
            await participant.ExecuteAsync(new AccountDeletionContext(binding.UserId!.Value, NowUtc, binding.ScopeTenantId), Ct);
            return Result.Success();
        });
        // Deletion completes accounting before anonymizing its identity; a retry must not rebind the old account.
        var rebinding = await Assert.ThrowsAsync<InvalidOperationException>(() => CompleteAsync(factory, binding, operation.Id, invoke: false));
        Assert.Equal("A financial identity cannot be rebound.", rebinding.Message);
        await WriteAsync(factory, binding, async services =>
        {
            var participant = services.GetRequiredService<IEnumerable<IAccountDeletionParticipant>>()
                .Single(row => row.GetType().Name == "AssistantAccountDeletionParticipant");
            await participant.ExecuteAsync(new AccountDeletionContext(binding.UserId!.Value, NowUtc, binding.ScopeTenantId), Ct);
            return Result.Success();
        });
        using var scope = factory.Services.CreateScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(binding.ScopeTenantId!.Value);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Empty(await db.Set<AssistantUsageFact>().Where(row => row.OperationId == operation.Id).ToArrayAsync(Ct));
        var accounting = await db.Set<AssistantFinancialOperation>().AsNoTracking().SingleAsync(row => row.Id == operation.Id, Ct);
        Assert.True(accounting.ContentDeleted);
        Assert.Equal(AssistantFinancialState.Completed, accounting.State);
        Assert.NotNull(accounting.CompletedAtUtc);
        Assert.NotEqual(Guid.Empty, accounting.UserId);
        Assert.NotEqual(binding.UserId, accounting.UserId);
        var technical = await db.Set<AssistantFinancialCall>().AsNoTracking().SingleAsync(row => row.OperationId == operation.Id, Ct);
        Assert.True(technical.IsEstimated); Assert.Equal(.011264m, technical.Cost.Amount);
        Assert.Equal(1, (await db.Set<AssistantPlatformKeyDailyQuota>().SingleAsync(row => row.UserId == binding.UserId, Ct)).ConsumedQueries);
    }

    /// <summary>
    /// Quien usó el Asistente por años tiene miles de consultas cerradas. Su baja las desvincula juntas, como lo haría el dominio con cada
    /// una, y sin una sola consulta de más: de a una, no entraría en el plazo del aviso y no se borraría nunca. La que quedó abierta se cierra
    /// antes, y la fila técnica de cada una se borra. Sus grabaciones y sus archivos salen igual, todos juntos, y la grabación que quedó a medio
    /// transcribir cierra antes su cobro. Lo de otra persona y lo de otra organización no se toca.
    /// </summary>
    [Theory]
    [InlineData(Access.Business)]
    [InlineData(Access.Consumer)]
    public async Task Deleting_an_account_unlinks_its_closed_operations_as_the_domain_does_however_many_there_are(Access access)
    {
        var sql = new QueryCounter();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(sql))));
        var few = await OwnerAsync();
        var many = await OwnerAsync();
        AssistantFinancialBinding[] others = [access == Access.Business ? many with { UserId = few.UserId } : await PersonalAsync(),
            new(many.UserId, Access.Business, (await BusinessAsync()).ScopeTenantId)];
        Guid?[] scopes = [few.ScopeTenantId, many.ScopeTenantId, .. others.Select(other => other.ScopeTenantId)];
        string[] gone = [.. await UseAsync(few, closed: 1), .. await UseAsync(many, closed: 6)];
        List<string> stays = [];
        foreach (var other in others)
        {
            await AdmitAndCompleteAsync(factory, other);
            stays.AddRange(await AddContentAsync(other));
        }

        Guid[] kept = [.. await Task.WhenAll(others.Select(AddWorkAsync))];
        Guid[] works = [await AddWorkAsync(few), await AddWorkAsync(many), await AddWorkAsync(many), .. kept];
        var before = await OperationsAsync(row => scopes.Contains(row.ScopeTenantId));

        Assert.Equal(await DeleteAsync(few), await DeleteAsync(many));

        Guid[] ids = [.. before.Keys];
        var after = await OperationsAsync(row => ids.Contains(row.Id));
        var identity = Assert.Single(after.Where(row => IsOf(many, before[row.Key])).Select(row => row.Value.UserId).Distinct());
        Assert.NotEqual(many.UserId, identity);
        Assert.Equal(9, before.Values.Count(row => IsOf(many, row)));
        foreach (var (id, operation) in before.Where(row => !IsOf(few, row.Value)))
        {
            if (IsOf(many, operation))
            {
                operation.Complete(after[id].CompletedAtUtc!.Value);
                operation.MarkContentDeleted();
                operation.Anonymize(identity!.Value);
            }

            Assert.Equal(JsonSerializer.Serialize(operation), JsonSerializer.Serialize(after[id]));
        }

        using var read = factory.Services.CreateScope();
        Assert.Equal(kept.Order(), (await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantTurnWork>().AsNoTracking()
            .Where(row => works.Contains(row.Id)).Select(row => row.Id).ToArrayAsync(Ct)).Order());
        await AssistantReleasedFiles.AssertGoneAsync(factory.Services, gone);
        Assert.All(stays, key => Assert.True(AssistantReleasedFiles.IsStored(factory.Services, key)));
        foreach (var owner in new[] { few, many }) Assert.Equal(0, await RecordingsAsync(owner));
        foreach (var other in others) Assert.Equal(other.Access == Access.Business ? 1 : 0, await RecordingsAsync(other));

        Task<AssistantFinancialBinding> OwnerAsync() => access == Access.Business ? BusinessAsync() : PersonalAsync();

        async Task<Guid> AddWorkAsync(AssistantFinancialBinding owner)
        {
            var work = AssistantTurnWork.Create(Guid.CreateVersion7(), owner.UserId!.Value, owner.Access, owner.ScopeTenantId,
                owner.Access == Access.Business ? TenantKind.Business : TenantKind.Personal, "es-AR", "UTC", null, Guid.CreateVersion7(), "fixture-haiku",
                "medium", AssistantKeyFunding.PlatformKey, NowUtc, NowUtc.AddMinutes(5));
            Assert.True((await WriteAsync(factory, owner, services =>
            {
                services.GetRequiredService<ApplicationDbContext>().Add(work);
                return Task.FromResult(Result.Success());
            })).IsSuccess);
            return work.Id;
        }

        // Con su consulta cortada a mitad de camino, una reserva que no llegó a usarse y una grabación a medio transcribir.
        async Task<string[]> UseAsync(AssistantFinancialBinding owner, int closed)
        {
            List<string> files = [];
            for (var query = 0; query < closed; query++)
            {
                await AdmitAndCompleteAsync(factory, owner);
                files.AddRange(await AddContentAsync(owner));
            }

            var recording = (await ReserveAsync(factory, owner, Guid.CreateVersion7())).Value;
            files.AddRange(await AddContentAsync(owner, recording.Id));
            var released = (await ReserveAsync(factory, owner, Guid.CreateVersion7())).Value;
            Assert.True((await CompleteAsync(factory, owner, released.Id, invoke: false)).IsSuccess);
            var open = (await ReserveAsync(factory, owner, Guid.CreateVersion7())).Value;
            Assert.True((await WriteAsync(factory, owner, async services =>
                await Writer(services).BeginCallAsync(owner, open.Id, 1, false, Ct) is { IsFailure: true } refused ? refused.Error : Result.Success())).IsSuccess);
            return [.. files];
        }

        // Una conversación con un archivo y, en una organización, una grabación: ya transcripta o, con su cobro reservado, a medio transcribir.
        // Son de hoy: lo que queda no es algo vencido que otra prueba vaya a limpiar.
        async Task<string[]> AddContentAsync(AssistantFinancialBinding owner, Guid? reservedId = null)
        {
            var createdAtUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var conversation = AssistantConversation.Create(owner.UserId!.Value, owner.Access, createdAtUtc);
            List<string> keys = [await AssistantReleasedFiles.StoreAsync(factory.Services)];
            List<object> rows = [conversation, AssistantAttachment.Create(conversation.Id, "planilla.pdf", "application/pdf", keys[0], 3, createdAtUtc)];
            if (owner.Access == Access.Business)
            {
                keys.Add(await AssistantReleasedFiles.StoreAsync(factory.Services));
                rows.AddRange(AssistantReleasedFiles.Recording(keys[1], owner.UserId.Value, createdAtUtc, reservedId is null ? conversation.Id : null, reservedId));
            }

            Assert.True((await WriteAsync(factory, owner, services =>
            {
                services.GetRequiredService<ApplicationDbContext>().AddRange(rows);
                return Task.FromResult(Result.Success());
            })).IsSuccess);
            return [.. keys];
        }

        async Task<int> RecordingsAsync(AssistantFinancialBinding owner)
        {
            using var scope = factory.Services.CreateScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(owner.ScopeTenantId!.Value);
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantAudio>()
                .CountAsync(row => row.OwnerUserId == owner.UserId, Ct);
        }

        async Task<int> DeleteAsync(AssistantFinancialBinding owner)
        {
            var commands = 0;
            Assert.True((await WriteAsync(host, owner, async services =>
            {
                var participant = Assert.Single(services.GetServices<IAccountDeletionParticipant>().OfType<AssistantAccountDeletionParticipant>());
                sql.Target = services.GetRequiredService<ApplicationDbContext>();
                sql.Reset();
                await participant.ExecuteAsync(new AccountDeletionContext(owner.UserId!.Value, NowUtc, owner.ScopeTenantId), Ct);
                commands = sql.Commands;
                return Result.Success();
            })).IsSuccess);
            return commands;
        }

        async Task<Dictionary<Guid, AssistantFinancialOperation>> OperationsAsync(Expression<Func<AssistantFinancialOperation, bool>> which)
        {
            using var scope = factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantFinancialOperation>().AsNoTracking()
                .Where(which).ToDictionaryAsync(row => row.Id, Ct);
        }

        static bool IsOf(AssistantFinancialBinding owner, AssistantFinancialOperation operation) =>
            operation.UserId == owner.UserId && operation.ScopeTenantId == owner.ScopeTenantId;
    }

    private async Task<AssistantFinancialBinding> PersonalAsync()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        return new(account.UserId, Access.Consumer, await AssistantTestData.ActiveTenantAsync(client));
    }

    private async Task<AssistantFinancialBinding> BusinessAsync()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var id = await OrganizationJourney.StageAsync(factory, account, "Finance organization", Ct);
        return new(account.UserId, Access.Business, id);
    }

    [Fact]
    public async Task Zone_change_at_old_month_end_never_assigns_an_operation_to_an_expired_interval()
    {
        var binding = await BusinessAsync();
        var first = (await ReserveAsync(factory, binding, Guid.CreateVersion7(), new DateTime(2026, 10, 31, 12, 0, 0, DateTimeKind.Utc),
            zone: "America/Argentina/Buenos_Aires")).Value;
        var gapUtc = new DateTime(2026, 11, 1, 3, 30, 0, DateTimeKind.Utc);
        var admission = await ReserveAsync(factory, binding, Guid.CreateVersion7(), gapUtc, zone: "America/New_York");
        Assert.True(admission.IsSuccess);
        using var scope = factory.Services.CreateScope();
        var month = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantBudgetMonth>()
            .AsNoTracking().SingleAsync(row => row.Id == admission.Value.BudgetMonthId, Ct);
        Assert.True(month.StartUtc <= gapUtc && gapUtc < month.EndUtc,
            $"Operation {gapUtc:O} is outside frozen {month.TimeZoneId} interval [{month.StartUtc:O}, {month.EndUtc:O}).");
        Assert.Equal(new DateOnly(2026, 11, 1), month.Month);
        Assert.Equal(new DateTime(2026, 11, 1, 3, 0, 0, DateTimeKind.Utc), month.StartUtc);
        Assert.Equal(new DateTime(2026, 12, 1, 5, 0, 0, DateTimeKind.Utc), month.EndUtc);
        var previous = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantBudgetMonth>()
            .AsNoTracking().SingleAsync(row => row.Id == first.BudgetMonthId, Ct);
        Assert.Equal("America/Argentina/Buenos_Aires", previous.TimeZoneId); Assert.Equal(month.StartUtc, previous.EndUtc);
        await CompleteAsync(factory, binding, admission.Value.Id, invoke: true);
        var global = Assert.Single(await scope.ServiceProvider.GetRequiredService<IAssistantFinanceReader>()
            .ListPlatformAsync(month.StartUtc, month.EndUtc, Ct), row => row.OrganizationId == binding.ScopeTenantId);
        Assert.Equal(.00015m, global.Cost.Amount); Assert.Equal(month.StartUtc, global.MonthStartUtc);
        using var privateScope = factory.Services.CreateScope();
        using var tenant = privateScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(binding.ScopeTenantId!.Value);
        var privateRow = Assert.Single(await privateScope.ServiceProvider.GetRequiredService<IAssistantFinanceReader>()
            .ListBusinessAsync(month.StartUtc, month.EndUtc, Ct));
        Assert.Equal(global.Cost, privateRow.Cost); Assert.Equal(global.MonthStartUtc, privateRow.MonthStartUtc);
        Assert.Equal(global.MonthEndUtc, privateRow.MonthEndUtc);
    }

    [Fact]
    public async Task Reverse_transition_exact_border_and_successive_zone_changes_preserve_unique_consecutive_periods()
    {
        var binding = await BusinessAsync();
        var october = (await ReserveAsync(factory, binding, Guid.CreateVersion7(), new DateTime(2026, 10, 31, 12, 0, 0, DateTimeKind.Utc),
            zone: "America/New_York")).Value;
        var before = (await ReserveAsync(factory, binding, Guid.CreateVersion7(), new DateTime(2026, 11, 1, 3, 30, 0, DateTimeKind.Utc),
            zone: "America/Argentina/Buenos_Aires")).Value;
        Assert.Equal(october.BudgetMonthId, before.BudgetMonthId);
        var exact = (await ReserveAsync(factory, binding, Guid.CreateVersion7(), new DateTime(2026, 11, 1, 4, 0, 0, DateTimeKind.Utc),
            zone: "America/Argentina/Buenos_Aires")).Value;
        var changed = (await ReserveAsync(factory, binding, Guid.CreateVersion7(), new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc), zone: "UTC")).Value;
        Assert.Equal(exact.BudgetMonthId, changed.BudgetMonthId);
        var december = (await ReserveAsync(factory, binding, Guid.CreateVersion7(), new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc), zone: "UTC")).Value;
        using var scope = factory.Services.CreateScope();
        var months = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantBudgetMonth>().AsNoTracking()
            .Where(row => row.OrganizationId == binding.ScopeTenantId).OrderBy(row => row.Month).ToArrayAsync(Ct);
        Assert.Equal(3, months.Length);
        Assert.Equal(months[0].EndUtc, months[1].StartUtc); Assert.Equal(months[1].EndUtc, months[2].StartUtc);
        Assert.Equal(new DateTime(2026, 11, 1, 4, 0, 0, DateTimeKind.Utc), months[1].StartUtc);
        Assert.Equal("America/Argentina/Buenos_Aires", months[1].TimeZoneId);
        Assert.Equal(new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc), months[2].StartUtc);
        Assert.Equal(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), months[2].EndUtc);
        Assert.Equal(months[2].Id, december.BudgetMonthId);
    }

    [Fact]
    public async Task Skipped_empty_months_are_consecutive_and_late_completion_stays_in_the_original_DST_period()
    {
        var binding = await BusinessAsync();
        var march = (await ReserveAsync(factory, binding, Guid.CreateVersion7(), new DateTime(2026, 3, 15, 12, 0, 0, DateTimeKind.Utc),
            zone: "America/New_York")).Value;
        var july = (await ReserveAsync(factory, binding, Guid.CreateVersion7(), new DateTime(2026, 7, 2, 12, 0, 0, DateTimeKind.Utc), zone: "UTC")).Value;
        await WriteAsync(factory, binding, async services =>
        {
            var writer = new AssistantUsageWriter(services.GetRequiredService<IAssistantFinanceRepository>(), Clock(new DateTime(2026, 7, 3, 12, 0, 0, DateTimeKind.Utc)));
            Assert.True((await writer.BeginCallAsync(binding, march.Id, 1, false, Ct)).IsSuccess);
            Assert.True((await writer.RecordUsageAsync(binding, march.Id, 1, new(1000, 100, 0, 0, 0, 0, null, true), Ct)).IsSuccess);
            return await writer.CompleteAsync(binding, march.Id, Ct);
        });
        using var scope = factory.Services.CreateScope();
        var months = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantBudgetMonth>().AsNoTracking()
            .Where(row => row.OrganizationId == binding.ScopeTenantId).OrderBy(row => row.Month).ToArrayAsync(Ct);
        Assert.Equal(5, months.Length);
        for (var index = 1; index < months.Length; index++)
        {
            Assert.Equal(months[index - 1].Month.AddMonths(1), months[index].Month);
            Assert.Equal(months[index - 1].EndUtc, months[index].StartUtc);
        }
        Assert.Equal(new DateTime(2026, 4, 1, 4, 0, 0, DateTimeKind.Utc), months[0].EndUtc);
        Assert.Equal(months[^1].Id, july.BudgetMonthId);
        var reader = scope.ServiceProvider.GetRequiredService<IAssistantFinanceReader>();
        var original = Assert.Single(await reader.ListPlatformAsync(months[0].StartUtc, months[0].EndUtc, Ct), row => row.OrganizationId == binding.ScopeTenantId);
        Assert.Equal(.00015m, original.Cost.Amount); Assert.Equal(months[0].Month, original.Month);
        Assert.DoesNotContain(await reader.ListPlatformAsync(months[^1].StartUtc, months[^1].EndUtc, Ct), row => row.OrganizationId == binding.ScopeTenantId);
    }

    [Fact]
    public async Task Five_calls_including_title_replace_cumulative_usage_and_persist_twelve_decimal_places()
    {
        var binding = await BusinessAsync();
        var price = AssistantPriceSnapshot.Create(Guid.CreateVersion7(), "fixture-low", "revision-frozen",
            Usd(.000001m), Usd(.000001m), Usd(.000001m), Usd(.000001m), Usd(.000001m), null, null, null, null, null, null);
        var operation = (await ReserveCoreAsync(factory, binding,
            new(Guid.CreateVersion7(), binding, AssistantMode.PlatformKey, 50, Usd(1000), "UTC", price, price), NowUtc)).Value;
        await WriteAsync(factory, binding, async services =>
        {
            var writer = Writer(services);
            for (var sequence = 1; sequence <= 5; sequence++)
            {
                var call = await writer.BeginCallAsync(binding, operation.Id, sequence, sequence == 5, Ct);
                Assert.True(call.IsSuccess); Assert.True(call.Value.IsNew);
                Assert.True((await writer.RecordUsageAsync(binding, operation.Id, sequence, new(1, 0, 0, 0, 0, 0, null, true), Ct)).IsSuccess);
                Assert.True((await writer.RecordUsageAsync(binding, operation.Id, sequence, new(2, 0, 0, 0, 0, 0, null, true), Ct)).IsSuccess);
            }
            Assert.False((await writer.BeginCallAsync(binding, operation.Id, 6, false, Ct)).IsSuccess);
            var replay = await writer.BeginCallAsync(binding, operation.Id, 5, true, Ct);
            Assert.True(replay.IsSuccess); Assert.False(replay.Value.IsNew);
            return await writer.CompleteAsync(binding, operation.Id, Ct);
        });
        using var scope = factory.Services.CreateScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(binding.ScopeTenantId!.Value);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var calls = await db.Set<AssistantFinancialCall>().AsNoTracking().Where(row => row.OperationId == operation.Id).ToArrayAsync(Ct);
        Assert.Equal(5, calls.Length);
        Assert.All(calls, call => { Assert.Equal(2, call.InputTokens); Assert.Equal(.000000000002m, call.Cost.Amount); Assert.Equal("revision-frozen", call.Price.Revision); });
        Assert.Single(calls, call => call.IsTitle);
        var facts = await db.Set<AssistantUsageFact>().Where(row => row.OperationId == operation.Id).ToArrayAsync(Ct);
        Assert.Equal(5, facts.Length); Assert.All(facts, fact => Assert.Equal(.000000000002m, fact.Cost.Amount));
        Assert.Equal(1, (await db.Set<AssistantPlatformKeyDailyQuota>().SingleAsync(row => row.UserId == binding.UserId, Ct)).ConsumedQueries);
    }

    [Fact]
    public async Task Persisted_month_of_eight_people_exceeds_int32_without_exceeding_the_allowed_budget()
    {
        var binding = await BusinessAsync();
        var source = (await ReserveAsync(factory, binding, Guid.CreateVersion7())).Value;
        await CompleteAsync(factory, binding, source.Id, invoke: true);
        var startUtc = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        var endUtc = startUtc.AddMonths(1);
        var month = AssistantBudgetMonth.Create(binding.ScopeTenantId!.Value, new DateOnly(2026, 4, 1), "UTC", startUtc, endUtc);
        await WriteAsync(factory, binding, async services =>
        {
            services.GetRequiredService<IAssistantFinanceRepository>().Add(month);
            return await Task.FromResult(Result.Success());
        });
        // Technical fixture bulk-loads allowed bounded facts, never provider calls or authorization evidence.
        await WriteAsync(factory, binding, async services =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            // Only this bounded 48,000-fact seed gets extra time; readers keep their normal timeout. With the collections in
            // parallel on the 4-core CI it took more than three minutes, so the margin only catches a hang.
            db.Database.SetCommandTimeout(600);
            await db.Database.ExecuteSqlAsync($"""
                CREATE TEMP TABLE finance_capacity_users ON COMMIT DROP AS
                    SELECT gen_random_uuid() AS id FROM generate_series(1,8);
                CREATE TEMP TABLE finance_capacity_operations ON COMMIT DROP AS
                    SELECT gen_random_uuid() AS id, u.id AS user_id, {startUtc} + d * interval '1 day' AS occurred
                    FROM finance_capacity_users u CROSS JOIN generate_series(0,29) d CROSS JOIN generate_series(1,50) q;
                INSERT INTO platform."AssistantFinancialOperations"
                    SELECT (jsonb_populate_record(NULL::platform."AssistantFinancialOperations", to_jsonb(s)
                        || jsonb_build_object('Id', c.id, 'UserId', c.user_id, 'DayUtc', c.occurred::date,
                            'CreatedAtUtc', c.occurred, 'CompletedAtUtc', c.occurred, 'BudgetMonthId', {month.Id}))).*
                    FROM finance_capacity_operations c CROSS JOIN platform."AssistantFinancialOperations" s WHERE s."Id"={source.Id};
                CREATE TEMP TABLE finance_capacity_calls ON COMMIT DROP AS
                    SELECT gen_random_uuid() AS id, o.id AS operation_id, o.user_id, o.occurred, seq
                    FROM finance_capacity_operations o CROSS JOIN generate_series(1,4) seq;
                INSERT INTO platform."AssistantFinancialCalls"
                    SELECT (jsonb_populate_record(NULL::platform."AssistantFinancialCalls", to_jsonb(s)
                        || jsonb_build_object('Id', c.id, 'OperationId', c.operation_id, 'Sequence', c.seq,
                            'InputTokens', 51200, 'OutputTokens', 2048, 'ReasoningTokens', NULL, 'CostAmount', 0.006144))).*
                    FROM finance_capacity_calls c CROSS JOIN platform."AssistantFinancialCalls" s WHERE s."OperationId"={source.Id};
                INSERT INTO tenant."AssistantUsageFacts"
                    SELECT (jsonb_populate_record(NULL::tenant."AssistantUsageFacts", to_jsonb(s)
                        || jsonb_build_object('Id', gen_random_uuid(), 'CallId', c.id, 'OperationId', c.operation_id,
                            'UserId', c.user_id, 'DayUtc', c.occurred::date, 'BudgetMonthId', {month.Id},
                            'InputTokens', 51200, 'OutputTokens', 2048, 'CostAmount', 0.006144))).*
                    FROM finance_capacity_calls c CROSS JOIN tenant."AssistantUsageFacts" s WHERE s."OperationId"={source.Id};
                """, Ct);
            return Result.Success();
        });
        // Bulk fixtures bypass the ordinary cadence of autovacuum/analyze; plan against the actual bounded data.
        await using (var seedConnection = new NpgsqlConnection(factory.AdminConnectionString))
        {
            await seedConnection.OpenAsync(Ct);
            await using var statistics = new NpgsqlCommand("""
                ANALYZE platform."AssistantFinancialOperations";
                ANALYZE platform."AssistantFinancialCalls";
                ANALYZE tenant."AssistantUsageFacts";
                """, seedConnection);
            await statistics.ExecuteNonQueryAsync(Ct);
        }
        using (var scope = factory.Services.CreateScope())
        {
            var row = Assert.Single(await scope.ServiceProvider.GetRequiredService<IAssistantFinanceReader>().ListPlatformAsync(startUtc, endUtc, Ct));
            Assert.Equal(12_000, row.Queries); Assert.Equal(8, row.PeopleCount);
            Assert.Equal(2_457_600_000L, row.InputTokens); Assert.Equal(98_304_000, row.OutputTokens);
            Assert.Equal(294.912m, row.Cost.Amount); Assert.Equal(1000m, row.MonthlyBudget!.Amount);
            Assert.True(row.InputTokens > int.MaxValue);
            Assert.Throws<OverflowException>(() => checked((int)row.InputTokens));
        }
        using (var scope = factory.Services.CreateScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(binding.ScopeTenantId!.Value);
            var row = Assert.Single(await scope.ServiceProvider.GetRequiredService<IAssistantFinanceReader>().ListBusinessAsync(startUtc, endUtc, Ct));
            Assert.Equal(2_457_600_000L, row.InputTokens); Assert.Equal(294.912m, row.Cost.Amount);
        }
    }

    [Fact]
    public async Task New_price_revision_does_not_reprice_an_already_admitted_operation()
    {
        var binding = await BusinessAsync();
        var original = Price();
        var old = (await ReserveCoreAsync(factory, binding,
            new(Guid.CreateVersion7(), binding, AssistantMode.PlatformKey, 50, Usd(1000), "UTC", original, null), NowUtc)).Value;
        var changed = AssistantPriceSnapshot.Create(original.ModelId, original.ProviderModelId, "price-v2", Usd(.2m), Usd(1m),
            Usd(.25m), Usd(.4m), Usd(.02m), null, null, null, null, null, null);
        var next = (await ReserveCoreAsync(factory, binding,
            new(Guid.CreateVersion7(), binding, AssistantMode.PlatformKey, 50, Usd(1000), "UTC", changed, null), NowUtc.AddMinutes(1))).Value;
        await CompleteAsync(factory, binding, old.Id, invoke: true);
        await CompleteAsync(factory, binding, next.Id, invoke: true);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var oldCall = await db.Set<AssistantFinancialCall>().AsNoTracking().SingleAsync(row => row.OperationId == old.Id, Ct);
        var newCall = await db.Set<AssistantFinancialCall>().AsNoTracking().SingleAsync(row => row.OperationId == next.Id, Ct);
        Assert.Equal("price-v1", oldCall.Price.Revision); Assert.Equal(.00015m, oldCall.Cost.Amount);
        Assert.Equal("price-v2", newCall.Price.Revision); Assert.Equal(.0003m, newCall.Cost.Amount);
        var row = Assert.Single(await scope.ServiceProvider.GetRequiredService<IAssistantFinanceReader>()
            .ListPlatformAsync(NowUtc.Date, NowUtc.Date.AddDays(1), Ct), row => row.OrganizationId == binding.ScopeTenantId);
        Assert.Equal(.00045m, row.Cost.Amount); Assert.Equal(2, row.Queries);
    }
    [Theory]
    [InlineData(AssistantMode.PlatformKey, AssistantKeyFunding.PlatformKey)]
    [InlineData(AssistantMode.OwnKey, AssistantKeyFunding.OwnKey)]
    public async Task Budget_snapshot_uses_the_same_requested_range_in_both_readers(AssistantMode mode, AssistantKeyFunding funding)
    {
        var binding = await BusinessAsync();
        var other = await BusinessAsync();
        await CompleteAtAsync(binding, NowUtc, 1000);
        await CompleteAtAsync(binding, NowUtc.AddDays(1), 2000);
        await CompleteAtAsync(other, NowUtc, 9000);
        await AssertRangeAsync(NowUtc.Date, NowUtc.Date.AddDays(1), 1, .00015m, 1000);
        await AssertRangeAsync(new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), 2, .0003m, 2000);

        async Task CompleteAtAsync(AssistantFinancialBinding original, DateTime admittedAtUtc, decimal budget)
        {
            var admitted = await ReserveAsync(factory, original, Guid.CreateVersion7(), admittedAtUtc, mode, budget);
            Assert.True(admitted.IsSuccess, admitted.Error.Code);
            Assert.True((await WriteAsync(factory, original, async services =>
            {
                var writer = new AssistantUsageWriter(services.GetRequiredService<IAssistantFinanceRepository>(), Clock(admittedAtUtc.AddMinutes(1)));
                Assert.True((await writer.BeginCallAsync(original, admitted.Value.Id, 1, false, Ct)).IsSuccess);
                Assert.True((await writer.RecordUsageAsync(original, admitted.Value.Id, 1, new(1000, 100, 0, 0, 0, 0, 30, true), Ct)).IsSuccess);
                return await writer.CompleteAsync(original, admitted.Value.Id, Ct);
            })).IsSuccess);
        }
        async Task AssertRangeAsync(DateTime startUtc, DateTime endUtc, long queries, decimal cost, decimal budget)
        {
            using var scope = factory.Services.CreateScope();
            var reader = scope.ServiceProvider.GetRequiredService<IAssistantFinanceReader>();
            var platform = Assert.Single(await reader.ListPlatformAsync(startUtc, endUtc, Ct),
                row => row.OrganizationId == binding.ScopeTenantId && row.Funding == funding);
            Assert.Equal(queries, platform.Queries); Assert.Equal(cost, platform.Cost.Amount);
            Assert.Equal(budget, platform.MonthlyBudget!.Amount);
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(binding.ScopeTenantId!.Value);
            var business = Assert.Single(await reader.ListBusinessAsync(startUtc, endUtc, Ct));
            Assert.Equal(platform.OrganizationId, business.OrganizationId); Assert.Equal(funding, business.Funding);
            Assert.Equal(platform.Queries, business.Queries); Assert.Equal(platform.Cost, business.Cost);
            Assert.Equal(platform.InputTokens, business.InputTokens); Assert.Equal(platform.OutputTokens, business.OutputTokens);
            Assert.Equal(platform.Month, business.Month); Assert.Equal(platform.MonthStartUtc, business.MonthStartUtc);
            Assert.Equal(platform.MonthEndUtc, business.MonthEndUtc);
            Assert.Equal(platform.MonthlyBudget, business.MonthlyBudget);
        }
    }

    [Fact]
    public async Task Listings_read_the_month_and_budget_of_every_row_in_a_single_query()
    {
        // Marzo y abril de 2031, lejos de las fechas de las demás pruebas: los listados ven solo estas operaciones.
        var march = new DateTime(2031, 3, 10, 12, 0, 0, DateTimeKind.Utc);
        var first = await BusinessAsync();
        var second = await BusinessAsync();
        await CompleteAtAsync(first, march, AssistantMode.PlatformKey, 100m);
        await CompleteAtAsync(first, march.AddMinutes(5), AssistantMode.PlatformKey, 150m);
        await CompleteAtAsync(first, march, AssistantMode.OwnKey, 300m);
        await CompleteAtAsync(first, march.AddMonths(1), AssistantMode.PlatformKey, 400m);
        await CompleteAtAsync(second, march.AddDays(1), AssistantMode.PlatformKey, 500m);
        var (marchStart, aprilStart, mayStart) = (Utc(2031, 3), Utc(2031, 4), Utc(2031, 5));

        var sql = new QueryCounter();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(sql))));
        var (platformOne, platformOneQueries) = await ListAsync(null, aprilStart, mayStart);
        var (platform, platformQueries) = await ListAsync(null, marchStart, mayStart);
        var (businessOne, businessOneQueries) = await ListAsync(first, aprilStart, mayStart);
        var (business, businessQueries) = await ListAsync(first, marchStart, mayStart);

        Assert.Equal(platformOneQueries, platformQueries);
        Assert.Equal(businessOneQueries, businessQueries);
        // Cada fila con su mes y el presupuesto de la última operación de ese mes y esa forma de pago.
        (Guid?, AssistantKeyFunding, DateOnly?, string?, DateTime?, DateTime?, decimal?)[] expected =
        [
            (first.ScopeTenantId, AssistantKeyFunding.PlatformKey, new(2031, 3, 1), "UTC", marchStart, aprilStart, 150m),
            (first.ScopeTenantId, AssistantKeyFunding.OwnKey, new(2031, 3, 1), "UTC", marchStart, aprilStart, 300m),
            (first.ScopeTenantId, AssistantKeyFunding.PlatformKey, new(2031, 4, 1), "UTC", aprilStart, mayStart, 400m),
            (second.ScopeTenantId, AssistantKeyFunding.PlatformKey, new(2031, 3, 1), "UTC", marchStart, aprilStart, 500m),
        ];
        Assert.Equal(Sorted(expected), Sorted(Shape(platform)));
        Assert.Equal(Sorted(expected.Where(row => row.Item1 == first.ScopeTenantId)), Sorted(Shape(business)));
        Assert.Equal([expected[2]], Shape(platformOne));
        Assert.Equal([expected[2]], Shape(businessOne));

        async Task<(IReadOnlyList<AssistantFinancialAggregateRow> Rows, int Queries)> ListAsync(AssistantFinancialBinding? binding,
            DateTime startUtc, DateTime endUtc)
        {
            using var scope = host.Services.CreateScope();
            var services = scope.ServiceProvider;
            using var tenant = binding?.ScopeTenantId is { } id ? services.GetRequiredService<ITenantScope>().Enter(id) : null;
            var reader = services.GetRequiredService<IAssistantFinanceReader>();
            sql.Target = services.GetRequiredService<ApplicationDbContext>();
            sql.Reset();
            var rows = binding is null ? await reader.ListPlatformAsync(startUtc, endUtc, Ct) : await reader.ListBusinessAsync(startUtc, endUtc, Ct);
            return (rows, sql.Count);
        }
        async Task CompleteAtAsync(AssistantFinancialBinding binding, DateTime admittedAtUtc, AssistantMode mode, decimal budget)
        {
            var admitted = await ReserveAsync(factory, binding, Guid.CreateVersion7(), admittedAtUtc, mode, budget);
            Assert.True(admitted.IsSuccess, admitted.Error.Code);
            Assert.True((await WriteAsync(factory, binding, async services =>
            {
                var writer = new AssistantUsageWriter(services.GetRequiredService<IAssistantFinanceRepository>(), Clock(admittedAtUtc.AddMinutes(1)));
                Assert.True((await writer.BeginCallAsync(binding, admitted.Value.Id, 1, false, Ct)).IsSuccess);
                Assert.True((await writer.RecordUsageAsync(binding, admitted.Value.Id, 1, new(1000, 100, 0, 0, 0, 0, 30, true), Ct)).IsSuccess);
                return await writer.CompleteAsync(binding, admitted.Value.Id, Ct);
            })).IsSuccess);
        }
        static DateTime Utc(int year, int month) => new(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
        static (Guid?, AssistantKeyFunding, DateOnly?, string?, DateTime?, DateTime?, decimal?)[] Shape(
            IEnumerable<AssistantFinancialAggregateRow> rows) => [.. rows.Select(row => (row.OrganizationId, row.Funding, row.Month,
                row.TimeZoneId, row.MonthStartUtc, row.MonthEndUtc, row.MonthlyBudget?.Amount))];
        static (Guid?, AssistantKeyFunding, DateOnly?, string?, DateTime?, DateTime?, decimal?)[] Sorted(
            IEnumerable<(Guid?, AssistantKeyFunding, DateOnly?, string?, DateTime?, DateTime?, decimal?)> rows) =>
            [.. rows.OrderBy(row => row.Item1).ThenBy(row => row.Item3).ThenBy(row => row.Item2)];
    }

    [Fact]
    public void Every_financial_money_column_has_a_restrict_foreign_key_to_the_currency_catalog()
    {
        using var scope = factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().GetService<IDesignTimeModel>().Model;
        foreach (var table in model.GetRelationalModel().Tables.Where(table => table.Name is
            "AssistantUsageFacts" or "AssistantFinancialCalls" or "AssistantFinancialOperations"))
        {
            var currencies = table.Columns.Where(column => column.Name.EndsWith("Currency", StringComparison.Ordinal)).ToArray();
            Assert.NotEmpty(currencies);
            foreach (var column in currencies)
                Assert.Contains(table.ForeignKeyConstraints, foreignKey => foreignKey.Columns.Contains(column)
                    && foreignKey.PrincipalTable.Schema == "platform" && foreignKey.PrincipalTable.Name == "Currencies"
                    && foreignKey.OnDeleteAction == Microsoft.EntityFrameworkCore.Migrations.ReferentialAction.Restrict);
        }
    }

    [Theory]
    [InlineData("tenant", "AssistantUsageFacts", 1)]
    [InlineData("platform", "AssistantFinancialCalls", 12)]
    [InlineData("platform", "AssistantFinancialOperations", 24)]
    public async Task Every_financial_currency_rejects_an_unknown_alpha3_even_when_the_money_is_optional(string schema, string table, int expectedColumns)
    {
        var (binding, operation) = await CompleteCurrencyFixtureAsync();
        await using var connection = new NpgsqlConnection(factory.RuntimeConnectionString);
        await connection.OpenAsync(Ct);
        await using var catalog = new NpgsqlCommand("SELECT count(*) FROM platform.\"Currencies\" WHERE \"Code\"='ZZZ'", connection);
        Assert.Equal(0L, await catalog.ExecuteScalarAsync(Ct));
        Assert.True(CurrencyCode.Create("ZZZ").IsSuccess);
        using var scope = factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().GetService<IDesignTimeModel>().Model;
        var columns = model.GetRelationalModel().FindTable(table, schema)!.Columns
            .Where(column => column.Name.EndsWith("Currency", StringComparison.Ordinal)).OrderBy(column => column.Name).ToArray();
        Assert.Equal(expectedColumns, columns.Length);
        foreach (var column in columns)
        {
            await using var transaction = await connection.BeginTransactionAsync(Ct);
            await using var tenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction);
            tenant.Parameters.AddWithValue("tenant", binding.ScopeTenantId!.Value.ToString());
            await tenant.ExecuteNonQueryAsync(Ct);
            // Identifiers come exclusively from this model's three explicit tables, never request input.
            var filter = table == "AssistantFinancialOperations" ? "Id" : "OperationId";
            await using var update = new NpgsqlCommand($"UPDATE {schema}.\"{table}\" SET \"{column.Name}\"=@code WHERE \"{filter}\"=@id AND \"{column.Name}\" IS NOT NULL", connection, transaction);
            update.Parameters.AddWithValue("code", "ZZZ"); update.Parameters.AddWithValue("id", operation.Id);
            var error = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync(Ct));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
            await transaction.RollbackAsync(Ct);
        }
    }

    [Fact]
    public async Task Disabling_a_currency_preserves_financial_history_and_both_readers()
    {
        var (binding, operation) = await CompleteCurrencyFixtureAsync();
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using var disable = new NpgsqlCommand("UPDATE platform.\"Currencies\" SET \"IsEnabled\"=false WHERE \"Code\"='USD'", connection, transaction);
        Assert.Equal(1, await disable.ExecuteNonQueryAsync(Ct));
        await transaction.CommitAsync(Ct);
        try
        {
            using var scope = factory.Services.CreateScope();
            var reader = scope.ServiceProvider.GetRequiredService<IAssistantFinanceReader>();
            Assert.Equal("USD", Assert.Single(await reader.ListPlatformAsync(NowUtc.Date, NowUtc.Date.AddDays(1), Ct), row => row.OrganizationId == binding.ScopeTenantId).Cost.Currency.Value);
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(binding.ScopeTenantId!.Value);
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var history = await db.Set<AssistantFinancialOperation>().AsNoTracking().SingleAsync(row => row.Id == operation.Id, Ct);
            Assert.Equal("USD", history.MonthlyBudget!.Currency.Value);
            Assert.Equal("USD", history.TitlePrice!.LongCacheRead!.Currency.Value);
            Assert.Equal("USD", Assert.Single(await reader.ListBusinessAsync(NowUtc.Date, NowUtc.Date.AddDays(1), Ct)).Cost.Currency.Value);
        }
        finally
        {
            await using var restore = new NpgsqlCommand("UPDATE platform.\"Currencies\" SET \"IsEnabled\"=true WHERE \"Code\"='USD'", connection);
            Assert.Equal(1, await restore.ExecuteNonQueryAsync(Ct));
        }
    }

    private async Task<(AssistantFinancialBinding Binding, AssistantFinancialOperation Operation)> CompleteCurrencyFixtureAsync()
    {
        var binding = await BusinessAsync();
        var price = AssistantPriceSnapshot.Create(Guid.CreateVersion7(), "fixture-currency", "currency-v1",
            Usd(.1m), Usd(.5m), Usd(.125m), Usd(.2m), Usd(.01m), 20000,
            Usd(.2m), Usd(1m), Usd(.25m), Usd(.4m), Usd(.02m));
        var operation = (await ReserveCoreAsync(factory, binding,
            new(Guid.CreateVersion7(), binding, AssistantMode.PlatformKey, 50, Usd(1000), "UTC", price, price), NowUtc)).Value;
        Assert.True((await CompleteAsync(factory, binding, operation.Id, invoke: true)).IsSuccess);
        return (binding, operation);
    }

    private static Task<Result<AssistantFinancialOperation>> ReserveAsync(WebApplicationFactory<Program> host,
        AssistantFinancialBinding binding, Guid operationId, DateTime? nowUtc = null, AssistantMode mode = AssistantMode.PlatformKey,
        decimal budget = 1000m, string zone = "UTC") => ReserveCoreAsync(host, binding,
            new(operationId, binding, mode, 50, Usd(budget), zone, Price(), null), nowUtc ?? NowUtc);
    private static Task<Result<AssistantFinancialOperation>> ReserveLimitedAsync(WebApplicationFactory<Program> host,
        AssistantFinancialBinding binding, AssistantMode mode, string zone, DateTime? nowUtc = null, int limit = 3) =>
        ReserveCoreAsync(host, binding, Limited(binding, mode, zone, limit), nowUtc ?? NowUtc);
    private static async Task<Result> CheckLimitedAsync(WebApplicationFactory<Program> host, AssistantFinancialBinding binding,
        AssistantMode mode, string zone, DateTime? nowUtc = null)
    {
        using var scope = host.Services.CreateScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(binding.ScopeTenantId!.Value);
        return await Guard(scope.ServiceProvider, nowUtc ?? NowUtc).CheckAsync(Limited(binding, mode, zone, 3), Ct);
    }
    private static AssistantFinanceAdmission Limited(AssistantFinancialBinding binding, AssistantMode mode, string zone, int limit) =>
        new(Guid.CreateVersion7(), binding, mode, limit, Usd(1000m), zone, Price(), null);
    private static AssistantLimitGuard Guard(IServiceProvider services, DateTime nowUtc) => new(
        services.GetRequiredService<IAssistantFinanceRepository>(), services.GetRequiredService<ITimeZoneService>(),
        services.GetRequiredService<AssistantQuotaDayResolver>(), Clock(nowUtc), services.GetRequiredService<IAssistantFinanceReader>());
    private static async Task<Result<AssistantFinancialOperation>> ReserveCoreAsync(WebApplicationFactory<Program> host,
        AssistantFinancialBinding binding, AssistantFinanceAdmission admission, DateTime nowUtc)
    {
        using var scope = host.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = binding.ScopeTenantId is { } id ? services.GetRequiredService<ITenantScope>().Enter(id) : null;
        var guard = Guard(services, nowUtc);
        return await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ => guard.ReserveAsync(admission, Ct), CommitPolicy.OnSuccess, Ct);
    }
    private static AssistantUsageWriter Writer(IServiceProvider services) => new(services.GetRequiredService<IAssistantFinanceRepository>(), Clock(NowUtc));
    private static async Task<Result> WriteAsync(WebApplicationFactory<Program> host, AssistantFinancialBinding binding, Func<IServiceProvider, Task<Result>> work)
    {
        using var scope = host.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = binding.ScopeTenantId is { } id ? services.GetRequiredService<ITenantScope>().Enter(id) : null;
        return await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ => work(services), CommitPolicy.OnSuccess, Ct);
    }
    private static Task<Result> CompleteAsync(WebApplicationFactory<Program> host, AssistantFinancialBinding binding, Guid operationId, bool invoke, bool rollback = false) =>
        WriteAsync(host, binding, async services =>
        {
            var writer = Writer(services);
            if (invoke)
            {
                var admission = await writer.BeginCallAsync(binding, operationId, 1, false, Ct);
                Assert.True(admission.IsSuccess, admission.Error.Code);
                await writer.RecordUsageAsync(binding, operationId, 1, new(1000, 100, 0, 0, 0, 0, 30, true), Ct);
            }
            var result = await writer.CompleteAsync(binding, operationId, Ct);
            return rollback ? AssistantErrors.ProviderUnavailable : result;
        });
    private static async Task AdmitAndCompleteAsync(WebApplicationFactory<Program> host, AssistantFinancialBinding binding)
    {
        var admission = await ReserveAsync(host, binding, Guid.CreateVersion7());
        Assert.True(admission.IsSuccess, admission.Error.Code);
        Assert.True((await CompleteAsync(host, binding, admission.Value.Id, invoke: true)).IsSuccess);
    }
}

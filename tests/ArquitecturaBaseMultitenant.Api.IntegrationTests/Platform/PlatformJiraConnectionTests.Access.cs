using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>El operador puede perder acceso después de consultar Jira, antes de registrar o entregar la prueba.</summary>
public sealed partial class PlatformJiraConnectionTests
{
    [Theory]
    [InlineData("lock", "permission")]
    [InlineData("lock", "expiry")]
    [InlineData("commit", "session")]
    [InlineData("commit", "permission")]
    [InlineData("commit", "expiry")]
    [InlineData("commit", "unchanged")]
    public async Task Current_probe_rechecks_access_after_lock_and_before_delivery(string stage, string change)
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira();
        var pause = new AccessChange();
        await using var original = jira.Start(database);
        await using var host = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(pause.Configure));
        using var manager = Client(host);
        var actor = await OperatorAsync(host, manager);
        var version = await SaveAsync(manager, 0, SuccessfulTest(await TestAsync(manager, Initial)));
        pause.Arm(host.Services, actor, stage, change);

        using var response = await PlatformJourney.PostAsync(manager, Path + "/test", new { version }, Ct);
        Assert.Equal(1, pause.Hits);
        Assert.Equal(new[] { First, First }, jira.Calls);
        await using var scope = host.Services.CreateAsyncScope();
        var row = await scope.ServiceProvider.GetRequiredService<IJiraConnectionRepository>().FindAsync(Ct);
        Assert.NotNull(row);
        var events = await SettingsEventsAsync(host.Services, actor);
        if (stage == "lock")
        {
            Assert.Equal(version, row.Version);
            Assert.Single(events);
        }
        else
        {
            // Una revocación posterior al commit impide la entrega, pero el control ya quedó registrado.
            Assert.NotEqual(version, row.Version);
            Assert.Single(events, item => item.Reason == "Jira.Test");
        }
        if (change == "unchanged")
        {
            var result = await ReadAsync(response);
            Assert.True(result.GetProperty("success").GetBoolean());
            Assert.Equal(row.Version, result.GetProperty("version").GetUInt32());
        }
        else await AssertProbeDeniedAsync(response, change);
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("session")]
    [InlineData("expiry")]
    [InlineData("unchanged")]
    public async Task Candidate_probe_rechecks_access_after_storage(string change)
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira();
        var pause = new AccessChange();
        await using var original = jira.Start(database);
        await using var host = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(pause.Configure));
        using var manager = Client(host);
        var actor = await OperatorAsync(host, manager);
        pause.Arm(host.Services, actor, "store", change);

        using var response = await PlatformJourney.PostAsync(manager, Path + "/test", Initial, Ct);
        Assert.Equal(1, pause.Hits);
        Assert.Equal(First, Assert.Single(jira.Calls));
        Assert.Empty(await SettingsEventsAsync(host.Services, actor));
        if (change == "unchanged")
            await SaveAsync(manager, 0, SuccessfulTest(await ReadAsync(response)));
        else
            await AssertProbeDeniedAsync(response, change);
    }

    private static async Task AssertProbeDeniedAsync(HttpResponseMessage response, string change)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(change == "permission" ? "Http.Forbidden" : PlatformReauthenticationErrors.RequiredCode,
            problem.GetProperty("code").GetString());
        Assert.False(problem.TryGetProperty("testId", out _));
        Assert.False(problem.TryGetProperty("site", out _));
        Assert.False(problem.TryGetProperty("email", out _));
    }

    private sealed class AccessChange
    {
        private readonly FakeTimeProvider clock = new(TimeProvider.System.GetUtcNow());
        private Func<string, Task> after = _ => Task.CompletedTask;
        public int Hits { get; private set; }

        public void Arm(IServiceProvider services, Guid actor, string stage, string change)
        {
            after = async point =>
            {
                if (point != stage) return;
                Hits++;
                if (change == "permission")
                    await PlatformOperators.GrantAsync(services, actor, [PlatformPermissions.Settings.Read], Ct);
                else if (change == "session")
                {
                    // La transacción protege la fila de sesión hasta confirmar. Solo se revoca fuera de ella.
                    await using var scope = services.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
                    Assert.Equal(1, await db.PlatformSessions.Where(row => row.UserId == actor)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.RevokedAtUtc, now), Ct));
                }
                else if (change == "expiry")
                    clock.SetUtcNow(services.GetRequiredService<TimeProvider>().GetUtcNow() + PlatformSession.RecentProofWindow);
            };
        }

        public void Configure(IServiceCollection services) =>
            services.AddScoped<IJiraConnectionService>(provider =>
            {
                // Solo se adelanta el reloj de la comprobación del segundo factor, sin vencer el token HTTP.
                var sessions = ActivatorUtilities.CreateInstance<PlatformSessionService>(provider, clock);
                var guard = ActivatorUtilities.CreateInstance<JiraConnectionGuard>(provider, sessions);
                var steps = new ProbeSteps(provider.GetRequiredService<IJiraConnectionRepository>(),
                    provider.GetRequiredService<IJiraConnectionProofStore>(), provider.GetRequiredService<IUnitOfWork>(), after);
                return ActivatorUtilities.CreateInstance<JiraConnectionService>(provider, steps, steps, guard, steps);
            });
    }

    private sealed class ProbeSteps(IJiraConnectionRepository repository, IJiraConnectionProofStore proofs,
        IUnitOfWork unitOfWork, Func<string, Task> after) : IJiraConnectionRepository, IJiraConnectionProofStore, IUnitOfWork
    {
        public Task<PlatformJiraConnection?> FindAsync(CancellationToken ct) => repository.FindAsync(ct);
        public Task<string?> FindSiteAsync(CancellationToken ct) => repository.FindSiteAsync(ct);
        public void Add(PlatformJiraConnection row) => repository.Add(row);
        public Task<PendingJiraConnection?> ReadAsync(Guid id, Guid userId, Guid sessionId, CancellationToken ct) =>
            proofs.ReadAsync(id, userId, sessionId, ct);

        public async Task<PlatformJiraConnection?> GetForUpdateAsync(uint expectedVersion, CancellationToken ct)
        {
            var row = await repository.GetForUpdateAsync(expectedVersion, ct);
            await after("lock");
            return row;
        }

        public async Task<bool> StoreAsync(PendingJiraConnection candidate, CancellationToken ct)
        {
            var stored = await proofs.StoreAsync(candidate, ct);
            if (stored) await after("store");
            return stored;
        }

        public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> work,
            CommitPolicy policy, CancellationToken cancellationToken) where TResult : Result
        {
            var result = await unitOfWork.ExecuteInTransactionAsync(work, policy, cancellationToken);
            if (result.IsSuccess) await after("commit");
            return result;
        }
    }
}

using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// Plataforma pregunta por cuentas, organizaciones y seguridad después de que alguien borró su cuenta, o mientras se está borrando: el
/// turno entero termina, sin su nombre ni su correo, y la charla no queda atada a quien ya se fue.
/// </summary>
public sealed class AssistantDeletedAccountReadTests(AssistantDeletedAccountReadTests.Stage stage) : IClassFixture<AssistantDeletedAccountReadTests.Stage>
{
    [Theory]
    [InlineData("platform_accounts", true)]
    [InlineData("platform_accounts", false)]
    [InlineData("platform_account", true)]
    [InlineData("platform_account", false)]
    [InlineData("platform_organization", false)]
    [InlineData("platform_security", true)]
    [InlineData("platform_security", false)]
    public async Task Platform_answers_about_an_account_that_was_deleted_or_is_being_deleted(string tool, bool finished)
    {
        var person = finished ? stage.Deleted : stage.BeingDeleted;
        var chat = await stage.Session.ConversationAsync();

        var answered = await stage.Session.AskAsync(chat.Id, tool, tool switch
        {
            "platform_accounts" => new() { ["status"] = finished ? "Deleted" : "PendingDeletion", ["page"] = 1, ["pageSize"] = 20 },
            "platform_account" => new() { ["accountId"] = person.Id.ToString("D") },
            "platform_organization" => new() { ["organizationId"] = stage.OrganizationId.ToString("D") },
            _ => [],
        });

        Assert.True(answered.Event == "done", answered.Data.ToString());
        var data = stage.Session.LastToolResult();
        Assert.Contains("Cuenta borrada", data, StringComparison.Ordinal);
        Assert.DoesNotContain(person.Name, data, StringComparison.Ordinal);
        Assert.DoesNotContain(person.Email, data, StringComparison.Ordinal);
        Assert.Equal("done", (await stage.Session.AskAsync(chat.Id)).Event);
    }

    internal sealed record Person(Guid Id, string Name, string Email);

    /// <summary>Un operador con una cuenta ya borrada y otra, dueña de una organización, con la baja tomada y sin terminar.</summary>
    public sealed class Stage : IAsyncLifetime
    {
        internal AssistantTurnTestSession Session { get; private set; } = null!;
        internal Person Deleted { get; private set; } = null!;
        internal Person BeingDeleted { get; private set; } = null!;
        internal Guid OrganizationId { get; private set; }

        public async ValueTask InitializeAsync()
        {
            Session = await AssistantTurnTestSession.CreateAsync("platform");
            Session.Provider.Release();
            Deleted = await RegisterAsync("Pedro Borrado Quiroga");
            await RequestDeletionAsync(Deleted.Id);
            await DueDeletions.RunAsync(Session.Host.Services, AssistantTurnTestSession.Ct);

            using var client = AssistantTurnTestSession.NewClient(Session.Host);
            var owner = await AccountJourney.RegisterAsync(Session.Host, client, AssistantTurnTestSession.Ct);
            OrganizationId = await OrganizationJourney.StageAsync(Session.Host, owner, "Organización con dueña en baja", AssistantTurnTestSession.Ct);
            BeingDeleted = await NameAsync(owner, "Lara Saliente Peralta");
            await RequestDeletionAsync(BeingDeleted.Id);
            await SaveAsync(async (services, _, nowUtc, ct) => Assert.True(await services.GetRequiredService<IAccountDeletionRepository>()
                .ClaimAsync(BeingDeleted.Id, Guid.CreateVersion7(), nowUtc, nowUtc.AddMinutes(30), ct)));
        }

        private async Task<Person> RegisterAsync(string name)
        {
            using var client = AssistantTurnTestSession.NewClient(Session.Host);
            return await NameAsync(await AccountJourney.RegisterAsync(Session.Host, client, AssistantTurnTestSession.Ct), name);
        }

        private async Task<Person> NameAsync(AccountJourney account, string name)
        {
            await SaveAsync(async (_, db, _, ct) => await db.Users.Where(user => user.Id == account.UserId)
                .ExecuteUpdateAsync(set => set.SetProperty(user => user.DisplayName, name), ct));
            return new(account.UserId, name, account.Email.Value);
        }

        private Task RequestDeletionAsync(Guid userId) => SaveAsync(async (services, _, nowUtc, ct) => Assert.True((await services
            .GetRequiredService<IUserRepository>().RequestDeletionAsync(userId, "Baja de prueba", nowUtc.AddDays(-31), 30, ct)).IsSuccess));

        private async Task SaveAsync(Func<IServiceProvider, ApplicationDbContext, DateTime, CancellationToken, Task> change)
        {
            await using var scope = Session.Host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await change(services, services.GetRequiredService<ApplicationDbContext>(),
                    services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, AssistantTurnTestSession.Ct)).IsSuccess);
        }

        public ValueTask DisposeAsync() => Session is null ? ValueTask.CompletedTask : Session.DisposeAsync();
    }
}

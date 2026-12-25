namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>Una sola base para la clase, sin trabajos por reloj, con otra organización que nunca consigue a quién avisar.</summary>
public sealed class AssistantBudgetFixture : IAsyncLifetime
{
    internal AssistantBudgetWorld World { get; private set; } = null!;
    internal Guid StrandedId { get; private set; }

    public async ValueTask InitializeAsync()
    {
        World = await AssistantBudgetWorld.StartAsync();
        StrandedId = (await World.StrandedAsync("Sin destinatario")).Id;
    }

    public ValueTask DisposeAsync() => World.DisposeAsync();
}

/// <summary>
/// El aviso del tope que nació sin a quién mandárselo sale una sola vez, apenas alguien puede recibirlo, sin otra consulta al Asistente
/// ni otro cambio después. Nada revisa por reloj.
/// </summary>
public sealed class AssistantBudgetSignalTests(AssistantBudgetFixture fixture) : IClassFixture<AssistantBudgetFixture>
{
    private AssistantBudgetWorld World => fixture.World;

    [Theory]
    [InlineData("verifies an email")]
    [InlineData("gets the account back")]
    [InlineData("cancels the deletion")]
    [InlineData("gets the membership back")]
    [InlineData("becomes an owner")]
    [InlineData("accepts an invitation")]
    [InlineData("gets the organization back")]
    [InlineData("gets the email manager back")]
    [InlineData("gets the module back")]
    public async Task The_last_change_that_gives_a_notice_its_recipient_sends_it_once(string change)
    {
        var owner = await World.PersonAsync();
        var organizationId = await World.OrganizationAsync(owner, "Acme " + Guid.NewGuid().ToString("N")[..6]);
        var (applyAsync, recipient) = await ObstructAsync(change, owner, organizationId);
        await World.SpendAsync(organizationId, owner.Id, 80);
        await World.QuietAsync();
        Assert.Empty(await World.NoticesAsync(organizationId));

        await applyAsync();

        var notice = Assert.Single(await World.WaitForNoticesAsync(organizationId, 1));
        Assert.Equal((80, recipient), (notice.Threshold, notice.To));
        Assert.Empty(await World.NoticesAsync(fixture.StrandedId));
    }

    [Fact]
    public async Task A_single_query_that_goes_from_nothing_to_the_limit_closes_and_sends_both_notices()
    {
        var owner = await World.PersonAsync();
        var organizationId = await World.OrganizationAsync(owner, "Con un tope chico");

        await World.SpendAsync(organizationId, owner.Id, 100);

        Assert.Equal([(80, owner.Email), (100, owner.Email)],
            (await World.WaitForNoticesAsync(organizationId, 2)).Select(notice => (notice.Threshold, notice.To)));
    }

    /// <summary>Deja el aviso sin destinatario por un solo motivo y devuelve el cambio que lo resuelve y quién lo tiene que recibir.</summary>
    private async Task<(Func<Task> Apply, string Recipient)> ObstructAsync(string change, AssistantBudgetWorld.Person owner, Guid organizationId)
    {
        switch (change)
        {
            case "verifies an email":
                {
                    var email = $"nuevo-{Guid.NewGuid():N}@example.test";
                    await World.RemoveEmailAsync(owner);
                    return (() => World.VerifyEmailAsync(owner, email), email);
                }

            case "gets the account back":
                await World.SetAccountAsync(owner.Id, isActive: false);
                return (() => World.SetAccountAsync(owner.Id, isActive: true), owner.Email);

            case "cancels the deletion":
                return (await World.RequestDeletionAsync(owner), owner.Email);

            case "gets the membership back":
                {
                    var (second, memberId) = await SecondOwnerAsync();
                    await AssistantBudgetWorld.SetMemberAsync(owner, memberId, isActive: false);
                    await World.RemoveEmailAsync(owner);
                    return (() => AssistantBudgetWorld.SetMemberAsync(owner, memberId, isActive: true), second.Email);
                }

            case "becomes an owner":
                {
                    var (second, memberId) = await SecondOwnerAsync();
                    await AssistantBudgetWorld.SaveRolesAsync(owner, memberId);
                    await World.RemoveEmailAsync(owner);
                    var ownerRole = await World.OwnerRoleAsync(organizationId);
                    return (() => AssistantBudgetWorld.SaveRolesAsync(owner, memberId, ownerRole), second.Email);
                }

            case "accepts an invitation":
                {
                    var email = $"invitada-{Guid.NewGuid():N}@example.test";
                    await AssistantBudgetWorld.InviteAsync(owner, email, await World.OwnerRoleAsync(organizationId));
                    await World.RemoveEmailAsync(owner);
                    return (() => World.AcceptInvitationAsync(email), email);
                }

            case "gets the organization back":
                await World.SetOrganizationAsync(organizationId, isActive: false);
                return (() => World.SetOrganizationAsync(organizationId, isActive: true), owner.Email);

            case "gets the email manager back":
                {
                    var managerId = await World.OrganizationAsync(await World.PersonAsync(), "Gestora de correos");
                    await World.ManageEmailAsync(owner, managerId);
                    await World.SetOrganizationAsync(managerId, isActive: false);
                    return (() => World.SetOrganizationAsync(managerId, isActive: true), owner.Email);
                }

            case "gets the module back":
                await World.SetModuleAsync(organizationId, enabled: false);
                return (() => World.SetModuleAsync(organizationId, enabled: true), owner.Email);

            default:
                throw new ArgumentOutOfRangeException(nameof(change), change, "Unknown change.");
        }

        async Task<(AssistantBudgetWorld.Person Person, Guid MemberId)> SecondOwnerAsync()
        {
            var person = await World.PersonAsync();
            var memberId = await World.AddMemberAsync(organizationId, person.Id);
            await AssistantBudgetWorld.SaveRolesAsync(owner, memberId, await World.OwnerRoleAsync(organizationId));
            return (person, memberId);
        }
    }
}

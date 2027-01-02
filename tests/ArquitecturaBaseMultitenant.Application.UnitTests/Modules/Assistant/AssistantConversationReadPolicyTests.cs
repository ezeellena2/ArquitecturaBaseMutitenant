using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// Qué le pasa a una conversación según cómo terminó alguien que nombra: una baja, o quien ya no está en la base, la esconde y la bloquea;
/// una invitación que terminó sin aceptarse solo hace que la exportación deje de nombrarlo.
/// </summary>
public sealed class AssistantConversationReadPolicyTests
{
    private static readonly Guid Owner = Guid.CreateVersion7();
    private static readonly Guid MemberId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid ConversationId = Guid.CreateVersion7();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public enum Person { Invited, InvitationEnded, InvitedAndDeleted, NotInTheDatabase, WithAccount, LeftWithAccount, AccountDeleted }

    [Theory]
    [InlineData(Person.Invited, false, false)]
    [InlineData(Person.InvitationEnded, false, true)]
    [InlineData(Person.InvitedAndDeleted, true, false)]
    [InlineData(Person.NotInTheDatabase, true, false)]
    [InlineData(Person.WithAccount, false, false)]
    [InlineData(Person.LeftWithAccount, false, false)]
    [InlineData(Person.AccountDeleted, true, false)]
    public async Task Only_a_deletion_hides_and_blocks_and_an_ended_invitation_is_only_left_out_of_the_export(Person person, bool deleted, bool ended)
    {
        var policy = Policy(person);
        var subjects = new AssistantConversationSubjectsRow([], [MemberId]);

        var saved = await policy.InspectAllSubjectsAsync(Owner, Access.Business, true, subjects, Ct);
        Assert.Equal(deleted, saved.Value.Deleted.Contains(MemberId));
        Assert.Equal(ended, saved.Value.EndedInvitations.Contains(MemberId));
        // A quien tiene cuenta también se lo tapa por ella: pudo quedar anotado de las dos maneras.
        Assert.Equal(person == Person.AccountDeleted, saved.Value.Deleted.Contains(UserId));

        var unsaved = await policy.InspectAllSubjectsAsync(Owner, Access.Business, false, subjects, Ct);
        Assert.Equal(deleted ? AssistantErrors.ConversationNotFound : null, unsaved.IsFailure ? unsaved.Error : null);
        Assert.Equal(deleted, (await policy.CheckMemberSubjectsAsync(Access.Business, [MemberId], Ct)).IsFailure);
    }

    [Theory]
    [InlineData(Person.InvitationEnded, false)]
    [InlineData(Person.InvitedAndDeleted, true)]
    [InlineData(Person.NotInTheDatabase, true)]
    public async Task The_list_follows_the_same_rule(Person person, bool deleted)
    {
        var policy = Policy(person);

        Assert.Equal(deleted ? [] : [ConversationId], (await ListAsync(saved: false)).Select(row => row.Id));
        Assert.Equal(deleted, Assert.Single(await ListAsync(saved: true)).HasDeletedAccount);

        async Task<IReadOnlyList<AssistantConversationSummaryResponse>> ListAsync(bool saved) => (await policy.FilterDeletedListAsync(Owner,
            Access.Business, [new AssistantConversationSummaryResponse(ConversationId, null, saved, 1, default, default)], Ct)).Value;
    }

    private static AssistantConversationReadPolicy Policy(Person person) => new(
        AssistantAccessPolicyTests.Stub.Of<IUserStatusReader>(new()
        {
            ["ListDeletionStatesAsync"] = arguments => Task.FromResult(Result.Success<IReadOnlyList<UserDeletionStateRow>>(
                [.. ((IReadOnlyCollection<Guid>)arguments[0]!).Select(id => new UserDeletionStateRow(id, id == UserId && person == Person.AccountDeleted))])),
        }),
        AssistantAccessPolicyTests.Stub.Of<IAssistantConversationReader>(new()
        {
            ["ListPageAllSubjectsAsync"] = _ => Task.FromResult<IReadOnlyDictionary<Guid, AssistantConversationSubjectsRow>>(
                new Dictionary<Guid, AssistantConversationSubjectsRow> { [ConversationId] = new([], [MemberId]) }),
        }),
        AssistantAccessPolicyTests.Stub.Of<IMemberReader>(new()
        {
            ["ListSubjectStatesAsync"] = _ => Task.FromResult<IReadOnlyList<MemberSubjectStateRow>>(person switch
            {
                Person.Invited => [new(MemberId, MemberStatus.Invited, null, null)],
                Person.InvitationEnded => [new(MemberId, MemberStatus.Removed, null, null)],
                Person.InvitedAndDeleted => [new(MemberId, MemberStatus.Removed, null, MemberRemovalReason.AccountDeleted)],
                Person.WithAccount => [new(MemberId, MemberStatus.Active, UserId, null)],
                Person.LeftWithAccount => [new(MemberId, MemberStatus.Removed, UserId, null)],
                Person.AccountDeleted => [new(MemberId, MemberStatus.Active, UserId, null)],
                _ => [],
            }),
        }),
        null!, null!);
}

using System.Reflection;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.AssistantActions;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>Las dos entradas llaman una vez al servicio con el mismo pedido, versión y cancelación.</summary>
public sealed class AssistantActionWriterTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Role_creation_returns_only_the_identifier_and_its_receipt()
    {
        var id = Guid.NewGuid();
        await CheckAsync<IRoleService, Result<Guid>>(
            new CreateRoleRequest("Rol", null, null, null, []),
            nameof(IRoleService.CreateAsync), Result.Success(id), new { id }, new("mcp.role", id, 201, null));
    }

    [Fact]
    public async Task Invitation_does_not_expose_the_service_expiration()
    {
        var invitationId = Guid.NewGuid();
        var issued = new OrganizationInvitationIssuedResponse(invitationId, DateTime.UnixEpoch);
        await CheckAsync<IOrganizationUserService, Result<OrganizationInvitationIssuedResponse>>(
            new InviteOrganizationUserRequest("test@example.test", [], []),
            nameof(IOrganizationUserService.InviteAsync), Result.Success(issued), new { invitationId },
            new("mcp.invitation", invitationId, 201, null));
    }

    [Fact]
    public async Task Edits_return_the_new_version_without_a_receipt()
    {
        var updated = new VersionResponse(19);
        await CheckAsync<IRoleService, Result<VersionResponse>>(
            new UpdateRoleRequest(Guid.NewGuid(), "Rol", null, null, null, [], 17),
            nameof(IRoleService.UpdateAsync), Result.Success(updated), updated);
        await CheckAsync<IOrganizationUserService, Result<VersionResponse>>(
            new UpdateOrganizationUserRequest(Guid.NewGuid(), [], [], 17),
            nameof(IOrganizationUserService.UpdateAsync), Result.Success(updated), updated);
    }

    [Fact]
    public async Task Only_removing_a_member_returns_a_receipt()
    {
        await CheckAsync<IRoleService, Result>(
            new DeleteRoleRequest(Guid.NewGuid(), 17),
            nameof(IRoleService.DeleteAsync), Result.Success(), new { removed = true });
        var memberId = Guid.NewGuid();
        await CheckAsync<IOrganizationUserService, Result>(
            new RemoveOrganizationUserRequest(memberId, 17),
            nameof(IOrganizationUserService.RemoveAsync), Result.Success(), new { removed = true },
            new("mcp.member-removal", memberId, 200, null));
    }

    [Fact]
    public async Task Rejected_requests_preserve_the_error_without_retrying()
    {
        var error = Error.Forbidden("Test.Denied", "Sin permiso");
        var service = DispatchProxy.Create<IRoleService, ServiceProbe>();
        var probe = (ServiceProbe)service;
        probe.Response = Task.FromResult(Result.Failure<Guid>(error));
        var mcp = new RoleMcpWriter(service);
        var result = await mcp.WriteAsync(new CreateRoleRequest("Rol", null, null, null, []), Ct);
        Assert.Equal(error, result.Error);
        Assert.Single(probe.Calls);
    }

    [Fact]
    public async Task A_request_for_another_area_never_reaches_the_service()
    {
        var service = DispatchProxy.Create<IOrganizationUserService, ServiceProbe>();
        var mcp = new OrganizationUserMcpWriter(service);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            mcp.WriteAsync(new DeleteRoleRequest(Guid.NewGuid(), 17), Ct));
        Assert.Empty(((ServiceProbe)service).Calls);
    }

    private static async Task CheckAsync<TService, TResult>(object request, string method, TResult response,
        object expected, IdempotentReference? reference = null) where TService : class
    {
        var service = DispatchProxy.Create<TService, ServiceProbe>();
        var probe = (ServiceProbe)(object)service;
        probe.Response = Task.FromResult(response);
        (IAssistantActionWriter Common, IMcpActionWriter Mcp) writers = service switch
        {
            IRoleService roles => (new RoleActionWriter(roles), new RoleMcpWriter(roles)),
            IOrganizationUserService users => (new OrganizationUserActionWriter(users), new OrganizationUserMcpWriter(users)),
            _ => throw new NotSupportedException(),
        };

        var direct = await writers.Common.WriteAsync(request, Ct);
        Assert.Single(probe.Calls);
        var adapted = await writers.Mcp.WriteAsync(request, Ct);
        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(direct.Value.Value));
        Assert.Equal(direct.Value.Value, adapted.Value.Value);
        Assert.Equal(reference, direct.Value.Reference);
        Assert.Equal(reference, adapted.Value.Reference);
        object?[] arguments = request is RemoveOrganizationUserRequest remove
            ? [remove.MemberId, remove.Version, Ct] : [request, Ct];
        Assert.Collection(probe.Calls, CheckCall, CheckCall);
        void CheckCall((string Method, object?[] Arguments) call)
        {
            Assert.Equal(method, call.Method);
            Assert.Equal(arguments, call.Arguments);
        }
    }

    public class ServiceProbe : DispatchProxy
    {
        public object? Response { get; set; }
        public List<(string Method, object?[] Arguments)> Calls { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls.Add((targetMethod!.Name, args!));
            return Response;
        }
    }
}

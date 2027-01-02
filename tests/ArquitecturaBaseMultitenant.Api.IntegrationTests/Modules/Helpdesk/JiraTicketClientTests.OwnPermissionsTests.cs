using System.Net;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Http;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Los permisos propios se preguntan una vez, después de la identidad esperada, y solo valen si Jira contesta los cuatro.</summary>
public sealed partial class JiraTicketClientTests
{
    private const string Asked = "/rest/api/3/mypermissions?projectKey=SOP&permissions=BROWSE_PROJECTS,CREATE_ISSUES,ADD_COMMENTS,TRANSITION_ISSUES";

    [Theory]
    [InlineData("true", "true", true)]
    [InlineData("false", "true", true)]
    [InlineData("true", "false", false)]
    public async Task Own_permissions_are_asked_once_after_the_identity_and_reported_as_Jira_answers(string browse, string transition, bool expectedTransition)
    {
        using var transport = new CloudTransport { Permissions = () => Raw(Four(browse, "true", "false", transition)) };
        var result = await ProbeAsync(transport, "cuenta");
        Assert.Equal("cuenta", result.AccountId);
        Assert.Equal(new JiraPermissionsResponse(true, browse == "true", true, false, expectedTransition), result.Permissions);
        Assert.Equal(1, transport.Lookups);
        Assert.Equal([Gateway + "/rest/api/3/myself", Gateway + Asked], transport.Authenticated);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"permissions\":null}")]
    [InlineData("{\"permissions\":{\"BROWSE_PROJECTS\":{\"havePermission\":true},\"CREATE_ISSUES\":{\"havePermission\":true},\"ADD_COMMENTS\":{\"havePermission\":true}}}")]
    [InlineData("{\"permissions\":{\"BROWSE_PROJECTS\":{\"havePermission\":true},\"CREATE_ISSUES\":null,\"ADD_COMMENTS\":{\"havePermission\":true},\"TRANSITION_ISSUES\":{}}}")]
    [InlineData("{\"permissions\":{\"BROWSE_PROJECTS\":{\"havePermission\":\"true\"},\"CREATE_ISSUES\":{\"havePermission\":true},\"ADD_COMMENTS\":{\"havePermission\":true},\"TRANSITION_ISSUES\":{\"havePermission\":true}}}")]
    [InlineData("{\"permissions\":{\"BROWSE_PROJECTS\":{\"havePermission\":false,\"havePermission\":true},\"CREATE_ISSUES\":{\"havePermission\":true},\"ADD_COMMENTS\":{\"havePermission\":true},\"TRANSITION_ISSUES\":{\"havePermission\":true}}}")]
    [InlineData("not json")]
    public async Task Own_permissions_with_an_incomplete_answer_are_inconclusive(string body)
    {
        using var transport = new CloudTransport { Permissions = () => Raw(body) };
        await AssertInconclusiveAsync(transport);
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.Redirect)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Own_permissions_rejected_by_Jira_are_inconclusive_and_not_retried(HttpStatusCode status)
    {
        using var transport = new CloudTransport { Permissions = () => Raw(Four("true", "true", "true", "true"), status) };
        await AssertInconclusiveAsync(transport);
    }

    [Fact]
    public async Task Own_permissions_lost_on_the_way_are_inconclusive()
    {
        using var broken = new CloudTransport { Permissions = () => throw new HttpRequestException("sintético") };
        await AssertInconclusiveAsync(broken);
        using var slow = new CloudTransport { Permissions = () => throw new TaskCanceledException("sintético") };
        await AssertInconclusiveAsync(slow);
        using var hanging = new CloudTransport { Hanging = () => { } };
        await AssertInconclusiveAsync(hanging);
    }

    [Fact]
    public async Task Own_permissions_stop_when_the_caller_cancels()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        using var transport = new CloudTransport { Hanging = caller.Cancel };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new JiraAccountClient(transport, [new Project("SOP")])
            .CheckAsync(new(CloudSite, Email.Create(NativeEmail).Value, "synthetic", null), caller.Token));
        Assert.Equal(2, transport.Authenticated.Count);
    }

    [Theory]
    [InlineData(false, "cuenta", null)]
    [InlineData(true, "otra", "cuenta")]
    public async Task Own_permissions_are_never_asked_without_the_expected_identity(bool active, string expected, string? account)
    {
        using var transport = new CloudTransport { Active = active, Permissions = () => throw new InvalidOperationException() };
        var result = await ProbeAsync(transport, expected);
        Assert.Equal(account, result.AccountId);
        Assert.Null(result.Permissions);
        Assert.Equal(Gateway + "/rest/api/3/myself", Assert.Single(transport.Authenticated));
    }

    [Theory]
    [InlineData(null, "SOP", true)]
    [InlineData("SOP", "SOP", true)]
    [InlineData("SOP", "OTRO", false)]
    [InlineData(null, "", false)]
    public async Task Own_permissions_need_a_single_project_among_the_consumers(string? first, string? second, bool asked)
    {
        using var transport = new CloudTransport { Permissions = () => Raw(Four("true", "true", "true", "true")) };
        var result = await new JiraAccountClient(transport, [new Project(first), new Project(second)])
            .CheckAsync(new(CloudSite, Email.Create(NativeEmail).Value, "synthetic", null), Ct);
        Assert.Equal("cuenta", result.AccountId);
        Assert.Equal(asked, result.Permissions is not null);
        Assert.Equal(asked ? 2 : 1, transport.Authenticated.Count);
    }

    private static async Task AssertInconclusiveAsync(CloudTransport transport)
    {
        var result = await ProbeAsync(transport, null);
        Assert.Equal("cuenta", result.AccountId);
        Assert.Equal(JiraPermissionsResponse.Unknown, result.Permissions);
        Assert.Equal(2, transport.Authenticated.Count);
    }

    private static Task<JiraAccountCheck> ProbeAsync(CloudTransport transport, string? expected) =>
        new JiraAccountClient(transport, [new Project("SOP")]).CheckAsync(new(CloudSite, Email.Create(NativeEmail).Value, "synthetic", expected), Ct);

    private sealed record Project(string? ProjectKey) : IJiraProjectSource;

    private static string Four(string browse, string create, string comment, string transition) =>
        "{\"permissions\":{" + string.Join(',', new[] { ("BROWSE_PROJECTS", browse), ("CREATE_ISSUES", create), ("ADD_COMMENTS", comment), ("TRANSITION_ISSUES", transition) }
            .Select(item => $"\"{item.Item1}\":{{\"key\":\"{item.Item1}\",\"havePermission\":{item.Item2}}}")) + "}}";

    private static HttpResponseMessage Raw(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

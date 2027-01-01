using System.Reflection;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>El acceso a la bandeja completa y la consulta personal de Soporte no son intercambiables.</summary>
public sealed class HelpdeskContractTests
{
    [Fact]
    public void Notice_settings_use_the_requesters_permission_and_distinguish_clearing_from_omitting_a_mute()
    {
        using var contract = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs/contracts/openapi.json")));
        var paths = contract.RootElement.GetProperty("paths");
        var preferences = paths.GetProperty("/api/organization/helpdesk/notice-preferences");
        var mute = paths.GetProperty("/api/organization/helpdesk/requests/{id}/mute").GetProperty("put");
        foreach (var operation in new[] { preferences.GetProperty("get"), preferences.GetProperty("put"), mute })
        {
            Assert.Equal(Permissions.Helpdesk.Request, Assert.Single(operation.GetProperty("x-permissions").EnumerateArray()).GetString());
            Assert.Equal("business", operation.GetProperty("x-access").GetString());
            Assert.Equal("feature:helpdesk", operation.GetProperty("x-module-gate").GetString());
        }

        var schemas = contract.RootElement.GetProperty("components").GetProperty("schemas");
        var choices = schemas.GetProperty("UpdateHelpdeskNoticePreferencesHttpRequest");
        Assert.Equal(["reopening", "reply", "resolution", "version"],
            choices.GetProperty("required").EnumerateArray().Select(name => name.GetString()).Order(StringComparer.Ordinal));
        var silence = schemas.GetProperty("MuteHelpdeskHttpRequest");
        Assert.Equal(["untilUtc", "version"],
            silence.GetProperty("required").EnumerateArray().Select(name => name.GetString()).Order(StringComparer.Ordinal));
        var until = silence.GetProperty("properties").GetProperty("untilUtc");
        Assert.Equal("date-time", until.GetProperty("format").GetString());
        Assert.Contains(until.GetProperty("type").EnumerateArray(), type => type.GetString() == "null");
    }

    [Fact]
    public void Participation_requires_the_bounded_title_for_search_and_only_the_version_for_joining()
    {
        using var contract = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs/contracts/openapi.json")));
        var schemas = contract.RootElement.GetProperty("components").GetProperty("schemas");
        var search = schemas.GetProperty("HelpdeskSimilarHttpRequest");
        var title = search.GetProperty("properties").GetProperty("title");
        Assert.Equal(3, title.GetProperty("minLength").GetInt32());
        Assert.Equal(120, title.GetProperty("maxLength").GetInt32());
        Assert.Equal("title", Assert.Single(search.GetProperty("required").EnumerateArray()).GetString());
        Assert.Equal("string", title.GetProperty("type").GetString());

        var join = schemas.GetProperty("HelpdeskJoinHttpRequest");
        Assert.Equal("version", Assert.Single(join.GetProperty("required").EnumerateArray()).GetString());
        var fields = join.GetProperty("properties");
        var version = fields.GetProperty("version");
        Assert.Equal("integer", version.GetProperty("type").GetString());
        Assert.Equal("uint32", version.GetProperty("format").GetString());
        var text = fields.GetProperty("text");
        Assert.Equal(4000, text.GetProperty("maxLength").GetInt32());
        Assert.Contains(text.GetProperty("type").EnumerateArray(), type => type.GetString() == "null");
    }

    [Fact]
    public void Business_routes_do_not_expand_the_request_grant()
    {
        var actions = typeof(BusinessHelpdeskController).GetMethods()
            .Where(method => method.IsDefined(typeof(HttpMethodAttribute))).ToArray();
        Assert.Equal(6, actions.Length);
        foreach (var action in actions)
        {
            var route = action.GetCustomAttribute<HttpMethodAttribute>()!;
            if (route.Template!.Contains("{id:guid}", StringComparison.Ordinal))
            {
                var any = Assert.IsType<HasAnyPermissionAttribute>(action.GetCustomAttribute<HasAnyPermissionAttribute>());
                Assert.Equal(Permissions.Helpdesk.Request, any.Permission);
                Assert.Equal(Permissions.Helpdesk.ReadAll, any.Alternative);
            }
            else
            {
                var permission = route is HttpGetAttribute && route.Template == "requests"
                    ? Permissions.Helpdesk.ReadAll
                    : Permissions.Helpdesk.Request;
                Assert.Equal(permission, action.GetCustomAttribute<HasPermissionAttribute>()?.Permission);
            }
        }
    }
}

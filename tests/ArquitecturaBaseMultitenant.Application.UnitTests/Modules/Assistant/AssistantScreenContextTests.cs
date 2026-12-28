using System.Text;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>Pruebas unitarias del contexto de pantalla del Asistente: validación, límite de 2 KiB, mezcla de fuentes y motor 6.</summary>
public sealed class AssistantScreenContextTests
{
    private static AssistantScreenContextPolicy Policy(bool writesEnabled) =>
        new(new AssistantScreenCatalog([new RoleScreenSource()]), null!, null!,
            Options.Create(new AssistantOptions { Context = new AssistantContextOptions { WritesEnabled = writesEnabled } }));

    [Fact]
    public void Choice_references_disambiguate_shared_prefixes_and_suffixes_without_touching_other_names()
    {
        var left = new AssistantMessageChoiceResponse("019badde-0011-7011-8000-4433aa111111", "Centro");
        var right = left with { Id = "019badde-0011-7011-8000-4433ab111111" };
        var single = new AssistantMessageChoiceResponse("019badde-0011-7011-8000-4433ac111111", "Sur");
        var labels = AssistantMessageContextStorage.Distinguish([left, right, single]);
        Assert.NotEqual(labels[0].Label, labels[1].Label);
        Assert.Equal(single, labels[2]);
        Assert.Equal(labels[0], AssistantMessageContextStorage.Distinguish([right, left])[1]);
    }

    [Fact]
    public void PrepareInput_rejects_mismatched_record_type_or_record_on_list_screen()
    {
        var policy = Policy(writesEnabled: true);

        var wrongType = policy.PrepareInput(Access.Business,
            new AssistantMessageContextInput("business.roles.detail", new("user", Guid.NewGuid().ToString("D"))));
        Assert.True(wrongType.IsFailure);
        Assert.Equal(AssistantErrors.ContextInvalidCode, wrongType.Error.Code);

        var unexpectedRecord = policy.PrepareInput(Access.Business,
            new AssistantMessageContextInput("business.roles", new("role", Guid.NewGuid().ToString("D"))));
        Assert.True(unexpectedRecord.IsFailure);
        Assert.Equal(AssistantErrors.ContextInvalidCode, unexpectedRecord.Error.Code);
    }

    [Fact]
    public void PrepareInput_ignores_unknown_or_foreign_access_screens_without_error()
    {
        var policy = Policy(writesEnabled: true);

        var unknown = policy.PrepareInput(Access.Business,
            new AssistantMessageContextInput("business.unknown.screen", new("anything", "123")));
        Assert.True(unknown.IsSuccess);
        Assert.Null(unknown.Value);

        var otherAccess = policy.PrepareInput(Access.Platform,
            new AssistantMessageContextInput("business.roles.detail", new("wrong", "123")));
        Assert.True(otherAccess.IsSuccess);
        Assert.Null(otherAccess.Value);
    }

    [Fact]
    public void PrepareInput_respects_WritesEnabled_switch_and_normalizes_flags()
    {
        var id = Guid.NewGuid().ToString("D");
        var disabled = Policy(writesEnabled: false).PrepareInput(Access.Business,
            new AssistantMessageContextInput("business.roles.detail", new("role", id), Filtered: true, Unsaved: false));
        Assert.True(disabled.IsSuccess);
        Assert.Null(disabled.Value);

        var enabled = Policy(writesEnabled: true).PrepareInput(Access.Business,
            new AssistantMessageContextInput("business.roles.detail", new("role", id), Filtered: true, Unsaved: false));
        Assert.True(enabled.IsSuccess);
        Assert.NotNull(enabled.Value);
        var parsed = AssistantMessageContextStorage.TryReadUser(enabled.Value);
        Assert.NotNull(parsed);
        Assert.Equal("business.roles.detail", parsed.Screen);
        Assert.Equal("role", parsed.Record?.Type);
        Assert.Equal(id, parsed.Record?.Id);
        Assert.True(parsed.Filtered);
        Assert.Null(parsed.Unsaved);
    }

    [Fact]
    public void MergeReply_deduplicates_sources_caps_limits_and_respects_two_kib_budget()
    {
        string? json = null;
        for (var i = 0; i < 5; i++)
        {
            json = AssistantMessageContextStorage.MergeReply(
                json,
                new AssistantStoredSource($"business.screen.{i}"),
                $"org_query_{i}@1",
                null);
        }

        // Duplicado no cuenta
        json = AssistantMessageContextStorage.MergeReply(json, new AssistantStoredSource("business.screen.0"), "org_query_0@1", null);
        Assert.NotNull(json);
        Assert.True(Encoding.UTF8.GetByteCount(json) <= AssistantMessageBase.MaxContextJsonBytes);

        var parsed = AssistantMessageContextStorage.TryReadReply(json);
        Assert.NotNull(parsed);
        Assert.Equal(AssistantTechnicalLimits.MaxMessageSources, parsed.Sources!.Count);
        Assert.Equal(5, parsed.Queries!.Count);
    }

    [Fact]
    public void Long_company_names_preserve_every_id_and_the_query_for_reauthorization()
    {
        const string key = "org_company_members@1";
        var choices = Enumerable.Range(0, AssistantTechnicalLimits.MaxMessageChoices)
            .Select(i => new AssistantMessageChoiceResponse(Guid.NewGuid().ToString("D"), new string('Á', 100) + i))
            .ToArray();
        var source = new AssistantStoredSource("business.companies");
        var old = AssistantMessageContextStorage.MergeReply(null, source, key, choices);
        Assert.Null(AssistantMessageContextStorage.TryReadReply(old)!.SelectableChoices());
        var origin = new AssistantChoiceOrigin(Guid.NewGuid(), System.Text.Json.JsonSerializer.SerializeToElement(new { page = 1, pageSize = 10 }));
        var json = AssistantMessageContextStorage.MergeReply(null, source, key, choices, origin);
        Assert.NotNull(json);
        Assert.True(Encoding.UTF8.GetByteCount(json) <= AssistantMessageBase.MaxContextJsonBytes);
        var reply = AssistantMessageContextStorage.TryReadReply(json);
        Assert.NotNull(reply);
        Assert.Equal(key, reply.ChoiceQuery);
        Assert.Equal(source, Assert.Single(reply.Sources!));
        Assert.Equal(origin.QuestionId, reply.Origin!.QuestionId);
        Assert.Equal(10, reply.Origin.Arguments.GetProperty("pageSize").GetInt32());
        Assert.Equal(choices.Select(item => item.Id), reply.SelectableChoices()!.Select(item => item.Id));
    }

    [Fact]
    public void BuildPath_substitutes_id_and_parentId_and_returns_null_when_missing()
    {
        Assert.Equal("/org/roles", AssistantScreenContextPolicy.BuildPath("/org/roles", null, null));
        Assert.Equal("/org/roles/abc-1", AssistantScreenContextPolicy.BuildPath("/org/roles/{id}", "abc-1", null));
        Assert.Null(AssistantScreenContextPolicy.BuildPath("/org/roles/{id}", null, null));
        Assert.Equal("/org/formularios/f1/respuestas/r2/completa",
            AssistantScreenContextPolicy.BuildPath("/org/formularios/{parentId}/respuestas/{id}/completa", "r2", "f1"));
        Assert.Null(AssistantScreenContextPolicy.BuildPath("/org/formularios/{parentId}/respuestas/{id}/completa", "r2", null));
    }

    [Fact]
    public void TurnWork_uses_engine_six_only_when_context_is_present_and_allows_handoff_seal_on_six()
    {
        var nowUtc = new DateTime(2026, 12, 27, 1, 0, 0, DateTimeKind.Utc);
        var withoutContext = AssistantTurnWork.Create(Guid.NewGuid(), Guid.NewGuid(), Access.Business, Guid.NewGuid(),
            Domain.Tenancy.TenantKind.Business, "es-AR", "America/Argentina/Buenos_Aires", null,
            Guid.NewGuid(), "model-1", "Medium", AssistantKeyFunding.PlatformKey, nowUtc, nowUtc.AddMinutes(3),
            offersAuthoringHandoff: true, hasContext: false);
        Assert.Equal(AssistantTurnWork.HomeAuthoringHandoffEngineVersion, withoutContext.EngineVersion);

        var withContext = AssistantTurnWork.Create(Guid.NewGuid(), Guid.NewGuid(), Access.Business, Guid.NewGuid(),
            Domain.Tenancy.TenantKind.Business, "es-AR", "America/Argentina/Buenos_Aires", null,
            Guid.NewGuid(), "model-1", "Medium", AssistantKeyFunding.PlatformKey, nowUtc, nowUtc.AddMinutes(3),
            offersAuthoringHandoff: true, hasContext: true);
        Assert.Equal(AssistantTurnWork.ContextEngineVersion, withContext.EngineVersion);

        var lease = Guid.NewGuid();
        Assert.True(withContext.Claim(lease, nowUtc, TimeSpan.FromSeconds(45)));
        withContext.BeginCall(1);
        withContext.EndCall();
        Assert.True(withContext.TrySealAuthoringHandoff(
            new AssistantHomeAuthoringHandoff(AssistantHomeAuthoringKind.Form, null, Guid.NewGuid(), "model-2", "High"),
            lease, 1, nowUtc.AddSeconds(1)));
        Assert.Equal(AssistantHomeAuthoringKind.Form, withContext.AuthoringHandoffKind);
    }
}

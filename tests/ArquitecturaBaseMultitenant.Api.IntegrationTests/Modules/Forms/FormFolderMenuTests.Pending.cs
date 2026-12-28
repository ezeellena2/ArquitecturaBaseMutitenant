using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// «¿Qué tengo para resolver?» con una respuesta por aprobar (E1a): el pendiente va con su área, su tipo y si es urgente, sin de
/// quién es, y la lectura avisa que es parcial en vez de negarse entera.
/// </summary>
public sealed partial class FormFolderMenuTests
{
    [Fact]
    public async Task Pending_work_with_a_form_waiting_for_approval_answers_without_its_subject()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Pendientes del Asistente");
        using var owner = client;
        var approver = await PersonAsync(factory, tenantId, Permissions.Forms.ApprovalsDecide);
        await SeedAsync(tenantId, ownerId, approver.MemberId);

        var result = await AssistantReadAsync(tenantId, approver.UserId, "org_pending", new { });

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : "");
        var data = Projection(result.Value);
        Assert.True(data.GetProperty("partial").GetBoolean());
        var item = Assert.Single(data.GetProperty("pending").EnumerateArray());
        Assert.Equal("forms", item.GetProperty("area").GetString());
        Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("kind").GetString()));
        Assert.Contains(item.GetProperty("urgent").ValueKind, new[] { JsonValueKind.True, JsonValueKind.False });
        Assert.Equal(JsonValueKind.Null, item.GetProperty("subject").ValueKind);
        Assert.Empty(result.Value.AssistantProjection!.Subjects);
    }
}

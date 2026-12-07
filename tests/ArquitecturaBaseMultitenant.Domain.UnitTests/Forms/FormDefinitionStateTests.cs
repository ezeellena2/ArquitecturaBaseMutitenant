using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

/// <summary>
/// El ciclo de vida en la fila de estado (E17, B1): dar de baja guarda quién y cuándo sin tocar la versión activa ni la numeración, y
/// activar una versión nueva, que es reactivar, limpia la baja. La fila no es <see cref="IVersioned"/> (T7): a quien edita el
/// borrador la baja no le da un 409 falso.
/// </summary>
public sealed class FormDefinitionStateTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 6, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Deactivating_a_published_form_records_who_and_when_and_keeps_the_active_version_and_numbering()
    {
        var versionId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var state = PublishedState(versionId);
        state.IssueNextNumber();

        Assert.False(state.IsDeactivated);
        var result = state.Deactivate(userId, NowUtc);

        Assert.True(result.IsSuccess);
        Assert.True(state.IsDeactivated);
        Assert.Equal(NowUtc, state.DeactivatedAtUtc);
        Assert.Equal(userId, state.DeactivatedByUserId);
        Assert.Equal(versionId, state.ActiveVersionId);
        Assert.Equal(1, state.LastRecordNumber);
        // Una respuesta que llega después de la baja se guarda y la numeración sigue.
        Assert.Equal(2, state.IssueNextNumber());
        Assert.False(typeof(IVersioned).IsAssignableFrom(typeof(FormDefinitionState)));
    }

    [Fact]
    public void Deactivating_twice_is_already_deactivated_and_keeps_the_first_author()
    {
        var first = Guid.CreateVersion7();
        var state = PublishedState(Guid.CreateVersion7());
        Assert.True(state.Deactivate(first, NowUtc).IsSuccess);

        var second = state.Deactivate(Guid.CreateVersion7(), NowUtc.AddMinutes(1));

        Assert.True(second.IsFailure);
        Assert.Equal(FormDefinitionErrors.AlreadyDeactivatedCode, second.Error.Code);
        Assert.Equal(first, state.DeactivatedByUserId);
        Assert.Equal(NowUtc, state.DeactivatedAtUtc);
    }

    [Fact]
    public void Deactivating_a_form_without_an_active_version_is_not_published()
    {
        var state = FormDefinitionState.Create(Guid.CreateVersion7());

        var result = state.Deactivate(Guid.CreateVersion7(), NowUtc);

        Assert.True(result.IsFailure);
        Assert.Equal(FormDefinitionErrors.NotPublishedCode, result.Error.Code);
        Assert.False(state.IsDeactivated);
        Assert.Null(state.DeactivatedByUserId);
    }

    [Fact]
    public void Activating_a_new_version_reactivates_and_clears_the_deactivation()
    {
        var state = PublishedState(Guid.CreateVersion7());
        Assert.True(state.Deactivate(Guid.CreateVersion7(), NowUtc).IsSuccess);
        var reactivated = Guid.CreateVersion7();

        state.Activate(reactivated);

        Assert.False(state.IsDeactivated);
        Assert.Null(state.DeactivatedAtUtc);
        Assert.Null(state.DeactivatedByUserId);
        Assert.Equal(reactivated, state.ActiveVersionId);
        // Se puede volver a dar de baja.
        Assert.True(state.Deactivate(Guid.CreateVersion7(), NowUtc.AddDays(1)).IsSuccess);
    }

    [Fact]
    public void Deactivation_needs_a_user_and_a_utc_timestamp()
    {
        var state = PublishedState(Guid.CreateVersion7());

        Assert.Throws<ArgumentException>(() => state.Deactivate(Guid.Empty, NowUtc));
        Assert.Throws<ArgumentException>(() => state.Deactivate(Guid.CreateVersion7(), DateTime.SpecifyKind(NowUtc, DateTimeKind.Unspecified)));
        Assert.False(state.IsDeactivated);
    }

    [Fact]
    public void A_form_definition_is_soft_deletable_and_starts_not_deleted()
    {
        var definition = FormDefinition.Create("Visita", "VIS", FormAudience.Employees, null, [], []).Value;

        Assert.IsAssignableFrom<ISoftDeletable>(definition);
        Assert.False(definition.IsDeleted);
        Assert.Null(definition.DeletedAtUtc);
        Assert.Null(definition.DeletedBy);
    }

    private static FormDefinitionState PublishedState(Guid versionId)
    {
        var state = FormDefinitionState.Create(Guid.CreateVersion7());
        state.Activate(versionId);
        return state;
    }
}

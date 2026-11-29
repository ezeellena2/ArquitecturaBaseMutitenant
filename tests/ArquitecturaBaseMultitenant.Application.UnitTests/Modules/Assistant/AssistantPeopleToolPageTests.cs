using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// Las herramientas que listan gente devuelven la misma página: el tope de filas, el total, si hay más y la copia del nombre
/// solo de quien tiene cuenta y nombre, atada a su fila.
/// </summary>
public sealed class AssistantPeopleToolPageTests
{
    [Fact]
    public void The_page_keeps_the_quick_rows_and_copies_only_the_names_of_people_with_an_account()
    {
        var rows = Enumerable.Range(0, AssistantTechnicalLimits.QuickRows + 1)
            .Select(index => new Row(Guid.CreateVersion7(), index % 3 == 0 ? null : Guid.CreateVersion7(), index == 1 ? null : $"Persona {index}", $"State{index}"))
            .ToArray();
        var page = new PagedResult<Row>(rows, 1, AssistantTechnicalLimits.QuickRows, 60);

        var result = AssistantPeopleToolPage.From(Result.Success(page), row => new(row.Id, row.Name, row.State), row => row.AccountId);

        var data = Assert.IsType<AssistantQuickToolData>(result.Value);
        var people = Assert.IsType<AssistantPeopleQuickDataResponse>(data.Data);
        var kept = rows.Take(AssistantTechnicalLimits.QuickRows).ToArray();
        Assert.Equal(kept.Select(row => new AssistantPersonRowResponse(row.Id, row.Name, row.State)), people.People);
        Assert.Equal(60, people.TotalCount);
        Assert.True(people.HasMore);
        Assert.Equal(kept.Where(row => row.AccountId != null && row.Name != null)
            .Select(row => new AssistantSnapshotSubjectCopy(row.AccountId!.Value, AssistantSnapshotCopyKind.PeopleDisplayName, row.Id)), data.SubjectCopies);
    }

    [Fact]
    public void A_failed_reader_returns_its_own_error()
    {
        var result = AssistantPeopleToolPage.From(Result.Failure<PagedResult<Row>>(CompanyErrors.NotFound), row => new(row.Id, row.Name, row.State), row => row.AccountId);

        Assert.Equal(CompanyErrors.NotFound, result.Error);
    }

    private sealed record Row(Guid Id, Guid? AccountId, string? Name, string State);
}

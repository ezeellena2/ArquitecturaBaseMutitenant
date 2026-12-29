using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El formulario con archivos no pasa por el conversor JSON. Se valida el texto que quedará guardado.</summary>
public sealed class CreateHelpdeskRequestValidatorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly CreateHelpdeskRequestValidator validator = new();

    [Fact]
    public async Task Clean_before_measuring_and_preserve_the_body_layout()
    {
        var title = new string('a', HelpdeskRequest.TitleMaxLength - 1) + "o\u0301";
        var body = "primera  línea\nsegunda";
        var request = new CreateHelpdeskRequest(HelpdeskRequestType.Problem, " " + title, "\u0001" + body + " ",
            HelpdeskVisibility.Private, null);

        Assert.True((await validator.ValidateAsync(request, Ct)).IsValid);
        Assert.Equal(title.Normalize(), request.Title);
        Assert.Equal(body, request.Description);
        Assert.Equal(nameof(CreateHelpdeskRequest), request.ToString());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData((HelpdeskRequestType)99, (HelpdeskVisibility)99)]
    public async Task Missing_or_invalid_fields_give_separate_errors(HelpdeskRequestType? type, HelpdeskVisibility? visibility)
    {
        var request = new CreateHelpdeskRequest(type, " \u0001", "\r\n", visibility, null);
        var result = await validator.ValidateAsync(request, Ct);
        Assert.Equal(["Description", "Title", "Type", "Visibility"], result.Errors.Select(e => e.PropertyName).Order());
    }

    [Fact]
    public async Task Do_not_silently_truncate_either_text()
    {
        var title = new string('a', HelpdeskRequest.TitleMaxLength);
        var body = new string('b', TextLimits.LongText);
        var valid = new CreateHelpdeskRequest(HelpdeskRequestType.Improvement, title, body, HelpdeskVisibility.Shared, null);
        Assert.True((await validator.ValidateAsync(valid, Ct)).IsValid);
        var tooLong = new CreateHelpdeskRequest(valid.Type, title + "x", body + "x", valid.Visibility, null);
        var result = await validator.ValidateAsync(tooLong, Ct);
        Assert.Equal(["Description", "Title"], result.Errors.Select(e => e.PropertyName).Order());
    }

    [Theory]
    [InlineData("00-aabbccddeeff00112233445566778899-0011223344556677-01", true)]
    [InlineData("00-00000000000000000000000000000000-0011223344556677-01", false)]
    [InlineData("00-aabbccddeeff00112233445566778899-0011223344556677-01-privado", false)]
    [InlineData("texto privado", false)]
    [InlineData(null, false)]
    public void Discard_foreign_data_in_the_error_reference(string? code, bool accepted)
    {
        var request = new CreateHelpdeskRequest(HelpdeskRequestType.Problem, "Título", "Detalle", HelpdeskVisibility.Shared, code);
        Assert.Equal(accepted ? code : null, request.LastTraceId);
    }
}

using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Features;

/// <summary>El formulario distingue las dos restricciones de fecha y conserva el día ya otorgado.</summary>
public sealed class ModuleRequestErrorsTests
{
    [Fact]
    public void Expiry_errors_target_the_civil_date_and_keep_the_current_end_date()
    {
        var expired = ModuleRequestErrors.ExpiryInPast;
        Assert.Equal(ErrorType.Validation, expired.Type);
        Assert.Equal(["Features.Request.ExpiryInPast"], expired.Errors["expiresOn"]);

        const string message = "El módulo ya está activo hasta el 31/01/2027.";
        var shortened = ModuleRequestErrors.ExpiryShortens(message);
        Assert.Equal(ErrorType.Validation, shortened.Type);
        Assert.Equal("Features.Request.ExpiryShortens", shortened.Code);
        Assert.Equal([message], shortened.Errors["expiresOn"]);
    }
}

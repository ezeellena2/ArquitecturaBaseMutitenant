using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Legal;

/// <summary>La ausencia de un pedido y la falta de acceso tienen el mismo error.</summary>
public static class DataExportErrors
{
    public static readonly Error EmailRequired = Error.Validation("Identity.DataExport.EmailRequired",
        "Add and verify an email address to request your data.");
    public static readonly Error EmailChanged = Error.Conflict("Identity.DataExport.EmailChanged",
        "The delivery email changed. Check the address before requesting your data again.");
    public static readonly Error AccountUnavailable = Error.Conflict("Identity.DataExport.AccountUnavailable",
        "Your account is unavailable for data export.");
    public static readonly Error NotFound = Error.NotFound("Identity.DataExport.NotFound",
        "We could not find this data in your account. If you requested it with another account, sign in with that one.");
    public static readonly Error Expired = Error.NotFound("Identity.DataExport.Expired",
        "This link has expired. Request your data again.");
    public static readonly Error NotReady = Error.Conflict("Identity.DataExport.NotReady",
        "We are still preparing your data.");
    public static readonly Error Failed = Error.Conflict("Identity.DataExport.Failed",
        "We could not prepare your data. Request it again.");
    public static readonly Error StorageUnavailable = Error.ServiceUnavailable("Identity.DataExport.StorageUnavailable",
        "We could not download your data. Try again.");
}

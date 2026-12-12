using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormRecordMutationPolicy
{
    internal static Result<string> ValidateReason(string? reason)
    {
        var clean = TextNormalizer.Clean(reason);
        if (clean is null) return FieldErrors.On(FormRecordErrors.ReasonRequired, nameof(reason));
        return clean.Length > TextLimits.Description ? FieldErrors.On(FormRecordErrors.ReasonTooLong, nameof(reason)) : clean;
    }

    internal static Error? CheckState(FormRecordState state, bool own) => state switch
    {
        FormRecordState.Superseded => FormRecordErrors.Superseded,
        FormRecordState.Voided => FormRecordErrors.AlreadyVoided,
        FormRecordState.Approved when own => FormRecordErrors.NotCorrectable,
        _ => null,
    };
}

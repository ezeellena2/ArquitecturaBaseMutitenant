using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormActionExecutionErrors
{
    public static readonly Error NotRetryable = Error.Conflict("Forms.Execution.NotRetryable",
        "This notice can't be retried.");
}

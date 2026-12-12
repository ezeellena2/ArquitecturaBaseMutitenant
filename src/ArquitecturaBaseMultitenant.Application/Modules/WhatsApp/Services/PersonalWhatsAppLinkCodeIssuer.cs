using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class PersonalWhatsAppLinkCodeIssuer(LoginCodeDeliveryIssuer delivery, LoginCodeVerifier verifier)
{
    public async Task<Result<RequestLoginCodeResponse>> SendAsync(AuthorizedPersonalChat chat, LoginCodeDestination destination, CancellationToken ct)
    {
        var issued = await delivery.EnqueueVerificationAsync(destination, chat.Account.Id, chat.Account.Culture, ct);
        if (issued.IsFailure) return issued.Error;

        var code = issued.Value;
        chat.Link.RequestLinkCode(code.LoginCode.Id);
        return new RequestLoginCodeResponse(code.ResendCooldownSeconds);
    }

    public Task<Result> VerifyAsync(AuthorizedPersonalChat chat, LoginCodeDestination destination, string code, CancellationToken ct) =>
        chat.Link.PendingCodeId is { } codeId
            ? verifier.VerifyAsync(destination, LoginCodePurpose.VerifyDestination, chat.Account.Id, code, ct, requiredCodeId: codeId)
            : Task.FromResult(Result.Failure(LoginCodeErrors.Invalid(attemptsLeft: null)));
}

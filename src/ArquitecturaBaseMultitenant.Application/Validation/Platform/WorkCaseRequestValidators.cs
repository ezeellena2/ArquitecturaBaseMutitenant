using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Platform;

/// <summary>El ámbito y la organización tienen que coincidir: Plataforma nunca lleva una.</summary>
internal sealed class OpenWorkScopeRequestValidator : AbstractValidator<OpenWorkScopeRequest>
{
    public OpenWorkScopeRequestValidator()
    {
        RuleFor(request => request.Kind).Cascade(CascadeMode.Stop).Required().IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Reason).Cascade(CascadeMode.Stop).Required().IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.TenantId).NotEmpty().When(request => request.Kind == WorkScopeKind.Business)
            .WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.TenantId).Null().When(request => request.Kind == WorkScopeKind.Platform)
            .WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}

/// <summary>Tomar o cerrar un caso deja un motivo y se compara con la versión que se vio.</summary>
internal sealed class FollowWorkCaseRequestValidator : AbstractValidator<FollowWorkCaseRequest>
{
    public FollowWorkCaseRequestValidator()
    {
        RuleFor(request => request.Version).Required();
        RuleFor(request => request.Reason).Required().Description();
    }
}

/// <summary>Una conciliación sin la prueba escrita no sirve para revisarla después.</summary>
internal sealed class ReconcileWorkCaseRequestValidator : AbstractValidator<ReconcileWorkCaseRequest>
{
    public ReconcileWorkCaseRequestValidator()
    {
        RuleFor(request => request.Version).Required();
        RuleFor(request => request.Outcome).Cascade(CascadeMode.Stop).Required().IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Reason).Required().Description();
    }
}

/// <summary>Solo se recupera lo que mostró una vista previa.</summary>
internal sealed class RecoverWorkCaseRequestValidator : AbstractValidator<RecoverWorkCaseRequest>
{
    public RecoverWorkCaseRequestValidator()
    {
        RuleFor(request => request.Preview).Required();
        RuleFor(request => request.Reason).Required().Description();
    }
}

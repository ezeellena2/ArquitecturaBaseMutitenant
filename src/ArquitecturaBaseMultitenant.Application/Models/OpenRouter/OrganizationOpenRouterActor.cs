namespace ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

/// <summary>Identidad de administración con referencia opaca a la sesión web verificada, sin credenciales.</summary>
internal sealed record OrganizationOpenRouterActor(Guid UserId, Guid OrganizationId, Guid PeriodId, Guid SessionId)
{
    public override string ToString() => nameof(OrganizationOpenRouterActor);
}

using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Qué parte de una baja toca a esa hora.</summary>
public enum AccountDeletionStage
{
    /// <summary>Terminó la gracia: se borra la cuenta.</summary>
    Account,

    /// <summary>Terminó la retención legal: se reemplazan las copias que la persona compartía con organizaciones.</summary>
    RetainedCopies,
}

/// <summary>
/// A esa hora hay que cumplir una parte de una baja (trabajo 2). Corre en Plataforma y lleva solo referencias: si la persona canceló o la
/// baja ya se cumplió, al consumirla no hay nada que hacer.
/// </summary>
/// <param name="Stage">Qué parte.</param>
/// <param name="SubjectId">La cuenta o, para las copias retenidas, su espacio personal.</param>
/// <param name="DueUtc">La hora en que toca.</param>
/// <param name="TenantId">Siempre null: es de Plataforma.</param>
public sealed record ProcessAccountDeletion(AccountDeletionStage Stage, Guid SubjectId, DateTime DueUtc, Guid? TenantId = null) : IQueuedMessage
{
    /// <summary>El de esa parte para esa hora, redondeada al segundo que sigue.</summary>
    public static ProcessAccountDeletion At(AccountDeletionStage stage, Guid subjectId, DateTime dueUtc) =>
        new(stage, subjectId, MessageQueueExtensions.NoticeTime(dueUtc, TimeSpan.FromSeconds(1)));
}

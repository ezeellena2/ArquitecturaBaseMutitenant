using System.Linq.Expressions;
using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using Microsoft.EntityFrameworkCore.Query;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>
/// El estado de entrega de una invitación pendiente, derivado al leer del mensaje de la cola que la lleva (B6, ADR 0066 §4),
/// como el de un mensaje en <c>WhatsAppConversationReader</c>: no se guarda en la invitación, porque la confirmación de la
/// cola corre sin organización. Es neutral: el correo y WhatsApp usan la misma regla.
/// </summary>
/// <remarks>
/// La regla vive solo acá, como expresión: <see cref="FromOutbox"/> y <see cref="MessageStatus"/> la evalúan en C# para la fila,
/// y <see cref="InSql{T}"/> la pone en lugar de cada llamada a ellos en una consulta, así el filtro y el orden de Personas,
/// Miembros y Cuentas siguen lo que muestra la fila.
/// </remarks>
internal static class InvitationDeliveryProjection
{
    /// <summary>
    /// En la cola, <see cref="InvitationDeliveryStatus.Pending"/>; salió, <see cref="InvitationDeliveryStatus.Sent"/>;
    /// «Sin confirmar», <see cref="InvitationDeliveryStatus.Uncertain"/>; no salió (agotó sus intentos, se canceló o venció),
    /// <see cref="InvitationDeliveryStatus.Failed"/>. Sin un mensaje asociado (las anteriores a guardarlo), enviada.
    /// </summary>
    private static readonly Expression<Func<OutboxStatus?, InvitationDeliveryStatus>> Rule = status =>
        status == OutboxStatus.Pending ? InvitationDeliveryStatus.Pending
        : status == OutboxStatus.Uncertain ? InvitationDeliveryStatus.Uncertain
        : status == OutboxStatus.Failed || status == OutboxStatus.Cancelled ? InvitationDeliveryStatus.Failed
        : InvitationDeliveryStatus.Sent;

    /// <summary>
    /// Un mensaje que ya no está se purgó: no queda cómo saber si salió, que es lo que dice <see cref="OutboxStatus.Uncertain"/>.
    /// </summary>
    private static readonly Expression<Func<Guid?, OutboxStatus?, OutboxStatus?>> MessageRule = (messageId, found) =>
        found ?? (messageId == null ? null : (OutboxStatus?)OutboxStatus.Uncertain);

    private static readonly Func<OutboxStatus?, InvitationDeliveryStatus> Compiled = Rule.Compile();

    private static readonly Func<Guid?, OutboxStatus?, OutboxStatus?> CompiledMessage = MessageRule.Compile();

    private static readonly Dictionary<MethodInfo, LambdaExpression> Rules = new()
    {
        [typeof(InvitationDeliveryProjection).GetMethod(nameof(FromOutbox))!] = Rule,
        [typeof(InvitationDeliveryProjection).GetMethod(nameof(MessageStatus))!] = MessageRule,
    };

    public static InvitationDeliveryStatus FromOutbox(OutboxStatus? status) => Compiled(status);

    /// <summary>
    /// El estado del mensaje al que apunta la invitación, para <see cref="FromOutbox"/>: el de su fila, <paramref name="found"/>, y
    /// null solo si no apunta a ninguno.
    /// </summary>
    public static OutboxStatus? MessageStatus(Guid? messageId, OutboxStatus? found) => CompiledMessage(messageId, found);

    /// <summary>La misma proyección, con la regla en lugar de cada llamada, para que EF la traduzca a SQL.</summary>
    internal static Expression<Func<TInput, TResult>> InSql<TInput, TResult>(Expression<Func<TInput, TResult>> projection) =>
        (Expression<Func<TInput, TResult>>)new Inliner().Visit(projection);

    /// <summary>La misma consulta, con la regla en lugar de cada llamada, para que EF la traduzca a SQL.</summary>
    internal static IQueryable<T> InSql<T>(IQueryable<T> query) => query.Provider.CreateQuery<T>(new Inliner().Visit(query.Expression));

    private sealed class Inliner : ExpressionVisitor
    {
        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (!Rules.TryGetValue(node.Method, out var rule)) return base.VisitMethodCall(node);
            Expression[] arguments = [.. node.Arguments.Select(argument => Visit(argument))];
            return new ReplacingExpressionVisitor(rule.Parameters, arguments).Visit(rule.Body);
        }
    }
}

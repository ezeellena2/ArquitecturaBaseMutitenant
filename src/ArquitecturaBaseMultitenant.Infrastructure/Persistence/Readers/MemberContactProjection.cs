using System.Linq.Expressions;
using System.Reflection;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using Microsoft.EntityFrameworkCore.Query;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>
/// El nombre y el correo con que Usuarios y Miembros de empresa muestran a una persona: el nombre de su cuenta y su correo
/// verificado, el principal primero. Se leen en SQL, como subconsultas de la fila.
/// </summary>
/// <remarks>
/// Como en <see cref="InvitationDeliveryProjection"/>, la regla vive solo acá, como expresión: una consulta llama a
/// <see cref="DisplayName"/> y a <see cref="Email"/>, e <see cref="InSql{T}"/> pone en su lugar la subconsulta, así la fila, el
/// filtro y el orden leen lo mismo. Fuera de una consulta pasada por <see cref="InSql{T}"/> no se llaman.
/// </remarks>
internal static class MemberContactProjection
{
    private static readonly Expression<Func<ApplicationDbContext, Guid?, string?>> DisplayNameRule = (context, userId) =>
        context.Users.Where(user => user.Id == userId).Select(user => user.DisplayName ?? string.Empty).FirstOrDefault();

    private static readonly Expression<Func<ApplicationDbContext, Guid?, string?>> EmailRule = (context, userId) =>
        context.LoginMethods
            .Where(method => method.UserId == userId && method.Type == LoginMethodType.Email && method.VerifiedAtUtc != null)
            .OrderByDescending(method => method.IsPrimary).ThenBy(method => method.Id)
            .Select(method => method.Value).FirstOrDefault();

    private static readonly Dictionary<MethodInfo, LambdaExpression> Rules = new()
    {
        [typeof(MemberContactProjection).GetMethod(nameof(DisplayName))!] = DisplayNameRule,
        [typeof(MemberContactProjection).GetMethod(nameof(Email))!] = EmailRule,
    };

    /// <summary>El nombre de la cuenta; vacío si no tiene, y null sin cuenta.</summary>
    public static string? DisplayName(ApplicationDbContext context, Guid? userId) =>
        throw new NotSupportedException("Database query only.");

    /// <summary>El correo verificado de la cuenta, el principal primero; null sin ninguno.</summary>
    public static string? Email(ApplicationDbContext context, Guid? userId) =>
        throw new NotSupportedException("Database query only.");

    /// <summary>La misma consulta, con la subconsulta en lugar de cada llamada, para que EF la traduzca a SQL.</summary>
    internal static IQueryable<T> InSql<T>(IQueryable<T> query) =>
        query.Provider.CreateQuery<T>(new Inliner().Visit(query.Expression));

    private sealed class Inliner : ExpressionVisitor
    {
        protected override Expression VisitMethodCall(MethodCallExpression node) =>
            Rules.TryGetValue(node.Method, out var rule)
                ? new ReplacingExpressionVisitor(rule.Parameters, [.. node.Arguments.Select(argument => Visit(argument))])
                    .Visit(rule.Body)
                : base.VisitMethodCall(node);
    }
}

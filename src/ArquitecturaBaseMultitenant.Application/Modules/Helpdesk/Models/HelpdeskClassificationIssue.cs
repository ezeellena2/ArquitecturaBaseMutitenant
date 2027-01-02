using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Por qué el proyecto de Jira no permite clasificar ningún pedido, de menor a mayor duda.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<HelpdeskClassificationIssue>))]
public enum HelpdeskClassificationIssue
{
    /// <summary>El alta no ofrece prioridades ni componentes.</summary>
    NoOptions,

    /// <summary>Las listas que ofrece el alta pasan las cincuenta opciones.</summary>
    TooManyOptions,

    /// <summary>Jira no respondió, o la cuenta no puede leer el alta. Todavía puede clasificarse.</summary>
    Unreadable,
}

# E21 · Reglas, aprobación, PDF y avisos: modelo y puertos (spec, parte)

**Estado:** cerrado · código listo · parte de la [spec de la E21](21-reglas-y-aprobacion.md), con el [contrato HTTP](21-parte-datos-y-contrato.md#contrato).

## Datos

Ocho migraciones de datos en orden: `<fecha>_SystemRoleFormRulesPermissions.cs` (K1), `<fecha>_FormRules.cs`, `<fecha>_FormRecordCorrections.cs` y `<fecha>_EnableFormRecordCorrections.cs` (B2), `<fecha>_FormActionWakeupDiscovery.cs` (B4) y, en WhatsApp, `<fecha>_WhatsAppTemplateHeader.cs` (B10), `<fecha>_WhatsAppFormActions.cs` (B17) y `<fecha>_WhatsAppChatMessageOrigin.cs` (B9). Las de B2 agregan las columnas y restricciones, crean los índices concurrentemente, y luego retiran los índices que reemplazan. Los valores nuevos (los estados de `FormRecords`, de la tarea y de las ejecuciones, el tipo `Email` y `Linked` y `Unlinked`) se agregan y se escriben en el mismo despliegue por la excepción de la [0060](../../decisions/0060-dos-versiones-conviven.md), anotada en cada migración, porque todavía no hay despliegue (123). Todo el modelo de Formularios de esta etapa es `ITenantOwned`, esquema `tenant`, con RLS. Wolverine guarda el trabajo técnico.

| Tabla | Qué guarda | Regla |
| --- | --- | --- |
| **FormRuleSets** | `DefinitionId`, `Revision`, `Rules` jsonb, preguntas al guardar, quién y cuándo | inmutable y único por definición y revisión. Las preguntas sellan las etiquetas del historial. Las acciones guardan códigos numéricos para que un consumidor que no conoce un código pueda dejarlo pendiente |
| **FormPdfDesigns** | `DefinitionId`, `Revision`, `Design` jsonb, quién y cuándo | inmutable; único por los dos |
| **FormApprovalTasks** (`IVersioned`) | `RecordId`, `DefinitionId`, `RoleId`, `State`, `RequestedAtUtc`, `SubmitterMayDecide`, `RejectReasonRequired`, decisión, motivo? | las dos casillas, copiadas al abrirse de la revisión con que llegó la respuesta (276); una abierta por respuesta, con índice único filtrado; índice por definición, rol, fecha e id |
| **FormActionExecutions** | `RecordId`, `DefinitionId`, `RuleSetId`, `Event`, `RuleId`, `ActionId`, `Position`, `Kind`, `State`, `FailureCode?`, `StallNoticedAtUtc?`, `LastRequestKind?`, `LastRequestedByUserId?`, `LastRequestedAtUtc?` y `TraceParent?` | único por respuesta, evento, regla y acción, que sirve al `EXISTS` de la marca; índice `(TenantId, DefinitionId, RecordId)` para la cuenta de «Por resolver» |
| **FormActionRecipients** | `ExecutionId`, `Kind`, `UserId?`, `ContactId?`, `Address?` cifrada, `State` (con «Sin confirmar»), `FailureCode?`, `RenderedText?`, `OutboxMessageId?`, `LocationAccountId?` si el aviso lleva la ubicación de una cuenta | uno por destinatario; el error de uno no toca a los otros; quién revisó lo «Sin confirmar» lo guarda WhatsApp, por el id del envío |
| **FormRecordDocuments** | `RecordId`, `ExecutionId`, `DesignId`, `FileId`, `Culture`, `TimeZoneId` y `LocationAccountId?` privado | único por ejecución e idioma. Guarda la atribución sellada de E20 solo si quedó una ubicación en el PDF. Si esa cuenta se da de baja, se retira el vínculo y se libera el uso dentro de la misma UoW. Se conserva la ejecución |

La señal por ejecución se guarda con el outbox de Wolverine en la misma unidad de trabajo. `FormActionExecutions` conserva el resultado de negocio bajo RLS. La cola controla las entregas pendientes y reintentos técnicos (ADR 0076). El consumidor revalida el estado bajo bloqueo al confirmar y enlaza una sola copia por ejecución e idioma.

**Columnas nuevas:**
- `FormDefinitionStates`: `ActiveRuleSetId` y `ActivePdfDesignId`, por T7;
- `FormRecords`: `RuleSetId?`, `State` (`Received` para las que ya existen), `Version` (`IVersioned`), `CorrectionOfRecordId?`, `CorrectionReason?`, `CorrectedByUserId?`, `CorrectedAtUtc?`, `SupersededAtUtc?`, y `VoidedAtUtc?`, `VoidedByUserId?` y `VoidReason?`. **El índice único `(DefinitionId, Number)` pasa a filtrar `SupersededAtUtc IS NULL`,** y la planilla, los conteos, la navegación, el Excel y el tablero filtran las vigentes;
- en WhatsApp, las plantillas suman `HeaderFormat` (B10), y el mensaje de chat, el origen «acción de formulario» (B9);
- `engagement.WhatsAppConversationLinks` suma `State`, `LastInboundAtUtc?` y `PendingCodeId?` (B17). `PendingCodeId` guarda solo el identificador de la prueba emitida para ese vínculo. Los vínculos existentes arrancan `Linked` y recuperan la última entrada solo cuando su cuenta era titular verificada del número al recibirla. La reversión rechaza vínculos `Unlinked` o con un código pendiente para conservar su privacidad.

## Puertos neutrales

```csharp
// Forms → WhatsApp (implementa WhatsApp)
public interface IStructuredRecordActionChannel
{
    Task<PagedResult<StructuredActionTemplate>> ListTemplatesAsync(PagedRequest page, CancellationToken ct);
    Task<StructuredActionReach> GetReachAsync(StructuredRecipient recipient, CancellationToken ct);
    Task<Result<StructuredActionReceipt>> SendAsync(StructuredActionMessage message, CancellationToken ct);
    Task<IReadOnlyList<StructuredActionState>> ReadStatesAsync(IReadOnlyCollection<Guid> keys, CancellationToken ct);
}
```

`StructuredActionMessage` sella un identificador por ejecución y destinatario, el texto y, cuando corresponde, la plantilla, el PDF o la referencia de ubicación. `ReadStatesAsync` recibe los ids del outbox y devuelve «Sin confirmar» y quién lo revisó (240). La zona y el idioma de una cuenta llegan por `IMemberNoticeReader`, y los de la organización, por `ITenantSettingsReader` (236). Sin WhatsApp, `GetReachAsync` dice que no hay canal y `ListTemplatesAsync` devuelve una lista vacía. El correo usa `IOutbox`, con el canal de correos. `IStructuredRecordSource.ReadAsync` lee por id, también las reemplazadas, y `StructuredRecordCard` suma `Corrected` y `Voided`, con el número, para la marca al pie de la tarjeta (166).

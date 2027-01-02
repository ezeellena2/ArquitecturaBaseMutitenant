---
title: "Auditoría"
sidebarTitle: "Quién hizo qué"
icon: "history"
---

<Info>
**Regla:** quién y cuándo se completan solos. Cada cambio a una entidad `IAuditable` de una organización deja un `AuditEntry` **en la misma transacción**; un cambio a una entidad global, como `PlatformSettings`, y toda acción de Plataforma dejan un `SecurityEvent` con motivo.
</Info>

**Cómo un cambio deja su registro:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se guarda un cambio en un dato auditado"] --> B["Se completa solo quién lo hizo y cuándo"]
  B --> C["¿El dato es de una organización o global?"]
  C -->|"De una organización"| D["Se agrega la entrada con lo que cambió"]
  C -->|"Global, o prender un módulo"| E["Exige un evento de seguridad con motivo"]
  D --> F["Se confirma junto con el cambio"]
  E --> F
```

## Cómo se hace
1. La entidad implementa `IAuditable` (y `ISoftDeletable` si se borra lógicamente). Nada más: `AuditableEntityInterceptor` completa las marcas y `AuditTrailInterceptor`, el diff.
2. Un dato sensible (un token, un hash) o un valor técnico que maneja el servidor (la `Position` de una opción de catálogo) lleva `[NotAudited]`: sale del diff, pero la fila igual recibe `ModifiedAtUtc` y `ModifiedBy`.
3. Un hecho que no es un cambio de entidad (una exportación, reenviar una invitación) va con `IAuditLog.Record(action, entityType, entityId, data)` **dentro** del límite, con su fecha real (`occurredAtUtc`) si pasó antes y a nombre del Sistema (`bySystem`) si pasó solo, aunque lo registre el pedido de una persona.
4. Una acción de un operador sobre una organización: `PlatformActionGuard` exige el motivo y registra el `SecurityEvent` **antes** de `Enter`.
5. Los textos: la acción, con `AuditAction.<código>` en `Audit.resx`; el «Qué», con `AuditSummary.<Entidad>.<variante>`, después `.<acción>` y después `AuditSummary.<Entidad>` (`AuditTexts.Summary`).
6. Al guardar una acción reservada, tanto el registro explícito como el automático verifican que el actor autenticado y la organización sigan siendo los de la reserva. El canal lo acredita el invocador del servidor. El campo `Origin`, el teléfono y el texto del pedido no sirven para atribuirlo. Recuperar un comprobante no deja otro evento de la misma escritura. El canal acreditado queda en `AuditEntries.Channel` (`AuditChannel`): `WhatsApp` o `Mcp`. Lo guardado desde la pantalla, lo del sistema y lo anterior quedan en `null`, y nunca se completa después.

### Qué deja cada guardado
- Una sola entrada por entidad: no se suma otra con `IAuditLog` para el mismo cambio. El diff lleva solo las propiedades que cambiaron de valor, sin las marcas de quién y cuándo; un cambio sin ningún valor distinto no deja entrada.
- Un cambio privado deja la entrada en su organización; uno público, en la organización que publica; uno compartido, una por cada parte.
- Para el compartido, `AuditTrailInterceptor` fija `app.audit_counterpart_tenant_ids` local a la transacción, y una política RLS permite solo esos INSERT. Las contrapartes salen del ChangeTracker, nunca de un parámetro HTTP.
- Excepción acotada al retirar un teléfono de WhatsApp. `WhatsAppConversationLinkRepository.RemoveByAccountAndPhoneAsync` borra vínculos por SQL sin pasar por el interceptor. Su `AuditAsync` usa las filas devueltas por el borrado para insertar un `Deleted` por vínculo y por parte en la misma transacción. Solo incluye los campos auditables. El rollback revierte tanto el borrado como las entradas.
- Un cambio de un solo campo usa el nombre del campo como variante del «Qué» solo si el tablero lo dibuja; si no, vale el texto de la acción.

### Eventos de seguridad
- Un cambio de `PlatformSettings` exige un `SecurityEvent` `PlatformSettingsChanged` con motivo en el mismo `IUnitOfWork`; el interceptor rechaza el guardado si falta.
- Un módulo marca sus entidades globales auditadas con `IGlobalSecurityAudited` ([ADR 0050](/decisions/0050-auditoria-global-de-modulos)): declara el tipo y el destino del evento, y el interceptor exige evento, destino y motivo en la misma transacción.
- Esa marca no se combina con una entidad privada, pública ni compartida.
- El `SecurityEvent` guarda `TargetTenantId` o `TargetAccountId` y un resumen `Changes` (`SecurityEventChanges`) con `before` y `after`: solo booleanos, cantidades, enums y fechas UTC, nunca nombres, contactos ni texto libre. El motivo va aparte y no sale en correos.
- En conexiones con secretos, el motivo tampoco puede copiar la clave vigente, la candidata ni el comprobante de prueba. Si no se puede abrir la clave anterior, la recuperación debe registrar un motivo fijo seguro y descartar el texto libre. La pérdida de la clave anterior no impide renovar con una candidata válida.
- La IP queda en `MaskedIpAddress`: una IPv4 sin el último octeto y una IPv6 sin los últimos 80 bits; ausente o inválida, `null`.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Asignar a mano `CreatedBy`, `ModifiedAtUtc` y las demás marcas | las completa el interceptor con el reloj y el actor | los setters privados; `AuditingTests` comprueba el sello |
| Insertar en `AuditEntries` fuera de `AuditTrailInterceptor`, `IAuditLog` o la excepción de borrado indicada arriba | se puede duplicar el cambio, omitir una parte o exponer datos | el [arnés de reglas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md#reglas-del-cambio) detecta escrituras directas reconocibles. La revisión verifica el contenido |
| Actualizar o borrar un `AuditEntry` o un `SecurityEvent` | son de solo agregar | `TenantColumnsImmutabilityTests`, `RuntimeRoleTableGrantsTests` (el trigger `prevent_update_delete` y los permisos de `mt_app`) |
| Un teléfono o un correo completos en el diff | es un dato personal: va con `PersonalDataMask` | la revisión; `AuditTrailTests` cubre lo marcado como sensible |
| `IGlobalSecurityAudited` en una entidad privada, pública o compartida | mezcla dos rastros | `AssistantPersistenceModelTests` |

## Copiá de
- `Infrastructure/Persistence/Interceptors/AuditTrailInterceptor.cs`

## Lo verifica
- Cada servicio que renueva credenciales debe probar con dobles que los secretos y el comprobante no llegan al evento y que la recuperación con la clave anterior ilegible funciona sin guardar el texto enviado. En Plataforma, `OpenRouterConnectionServiceTests` cubre ambos caminos de la conexión común de OpenRouter.
- En la revisión manual, identificar los servicios de conexión que cambian y comprobar que cada uno tenga su propio caso negativo. Las pruebas de un proveedor no acreditan las de otro.
- `AuditTrailTests`: las entradas y el diff al crear o editar, con los datos sensibles ocultos y sin lo `[NotAudited]`.
- `OrganizationAuditChannelTests`: el canal de una acción confirmada desde WhatsApp y de una escritura MCP, lo que queda sin canal y su filtro entre dos organizaciones.
- `ActionAuditTests`: contrasta persona y credencial, cambio de organización, canal incompatible y recuperación sin escritura en ambos caminos de auditoría.
- `AuditTrailRlsTests`: la política RLS de las contrapartes y el rollback junto con el caso de uso.
- `OrganizationAuditTests`: un vencimiento que registra el pedido de una persona queda a nombre del Sistema, con la fecha en que pasó, y su cierre, a nombre de quien lo pidió.
- `WhatsAppPhoneLinkObserverTests`: al retirar el teléfono se comprueban el rollback y el historial de ambas partes sin el texto del mensaje.
- `TenantColumnsImmutabilityTests`: ni la aplicación ni el dueño de la tabla pueden cambiar o borrar un `AuditEntry`.
- `RuntimeRoleTableGrantsTests`: `mt_app` no tiene `UPDATE` ni `DELETE` sobre ninguna tabla de solo agregar.
- `AssistantPersistenceModelTests`: la marca global se rechaza en una entidad privada.

## Detalle
[backend.md §10](/architecture/backend-datos#10-auditoría) · [ADR 0050](/decisions/0050-auditoria-global-de-modulos)

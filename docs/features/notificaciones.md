# Notificaciones

**Revisado:** 2027-01-02

La campana lista lo que espera a quien mira y, en Empresa, las novedades que ya pasaron. Los avisos en vivo ponen al día la pantalla sin recargar. Andan igual en los tres accesos: persona, empresa y Plataforma. Cómo se usa: [Avisos](../manual/identidad/avisos.mdx).

## El recorrido de un aviso

```mermaid
flowchart TD
  A["Algo cambia y se guarda"] --> B["Sale un aviso en vivo"]
  B --> C["La pantalla abierta vuelve a leer lo que cambió"]
  D["La persona abre la campana"] --> E["Se calcula qué le espera, con sus permisos"]
  A -.-> E
  E --> F["Toca un aviso y va a su pantalla"]
```

**Por ejemplo:** una organización nueva espera aprobación. Quien tiene `platform.tenants.read` la ve en la campana y llega a su ficha con un toque. Cuando otro operador la aprueba, el aviso desaparece: lo que espera se calcula cada vez que se lee y no se guarda.

**Lo que hoy no hace.** No recuerda, no junta avisos en un correo y no tiene reglas. La campana actual sigue mostrando los resultados disponibles si una fuente falla. El Asistente recibe también la indicación de cobertura parcial.

**Lo que viene** está en el [plan de Notificaciones](../plans/notificaciones/README.md): los recordatorios, las demoras, el correo y las reglas. Tres páginas cuentan ese diseño y no sirven para usar la app: [comunicaciones y pantallas](notificaciones-comunicaciones.md), [orígenes e integraciones](notificaciones-integracion.md) y [entrega y operación](notificaciones-entrega.md).

## La campana

- `GET /api/notifications` y `POST /api/notifications/{id}/read` (`NotificationsController`), con `[Access(Consumer, Business, Platform)]`, sin permiso propio ni idempotencia. Lo arma `NotificationService`.
- **Lo que espera atención no se guarda:** se calcula al leer, juntando lo que devuelve cada `INotificationSource` (`Application/Interfaces/Services/`). Solo se guarda qué abrió cada cuenta, en `identity.NotificationReads` (cuenta e `id` como clave única, `ReadAtUtc`).
- **El contexto** (`NotificationContext`) se calcula una vez por pedido: en Business, los permisos de la organización y de cada empresa en una sola lectura (`IPermissionService.GetBusinessPermissionsAsync`); en Platform, los del operador; en Consumer, ninguno. Cada fuente decide con él y devuelve solo lo que quien mira puede ver.
- **La lista:** hasta `NotificationListResponse.Limit` avisos, primero `Attention` y después `News`, cada grupo del más nuevo al más viejo, cada uno con `id`, `kind`, `params`, `occurredAtUtc`, `link` y `read`, más `unread`. El servidor agrega `text` en el idioma actual y `group`. El front sigue usando `kind` y `params`.
- **Una fuente rota no tumba a las demás:** las fuentes se leen de a una; si una falla o entrega un aviso fuera del contrato (un `id` vacío, de más de `TextLimits.NotificationId`, con barras; un instante no UTC; un `link` que no empieza con `/`), queda afuera y se registra en el log.
- **Marcar leído** no lleva cuerpo y responde 204. Vuelve a armar la lista: un `id` que no está entre los visibles se ignora sin distinguirlo. Un aviso agrupado conserva su `id` y está leído si nada pasó después de `ReadAtUtc`. Marcarlo otra vez reemplaza la fecha. Una novedad se busca por su fila y su período, así que también se marca una que ya no entra en los 50. Dos «leído» a la vez dejan una sola fila: el choque con el índice único (`UniqueKeys.NotificationRead`) se toma como éxito. Marcar leído manda además un aviso en vivo a la misma cuenta, para que sus otras pestañas se actualicen.
- **Limpieza:** `NotificationReadCleanupJob` (`notifications.read-cleanup`, todos los días a las 03:25 UTC) borra en tandas lo abierto hace más de `NotificationRead.RetentionDays` (90 días), hasta que no queda nada o se termina el presupuesto de `CleanupDrain`. La baja de la cuenta lo borra con `NotificationReadDeletionParticipant`.
- **Un aviso puede volver a figurar sin leer:** pasados 90 días desde que se abrió, si su hecho sigue visible y no cambió, conserva el mismo `id` y ya no tiene marca. Le pasa a todas las fuentes menos `integrationCredentialExpiring`, que solo se muestra los 7 días previos al vencimiento. A `documentsToReview` y `documentsSuggestion` solo les pasa si la organización configuró plazos de más de 90 días para los documentos.

### Novedades guardadas

- `GET /api/notifications/entries` (cursor, `search`, `state`, `kind`, `from`, `to`), `GET …/{id}` y `PUT` o `DELETE …/{id}/saved` (`NoticeEntriesController`, solo Business, sin permiso propio). La tabla es `tenant.NoticeEntries`, con RLS y una fila por período, tipo y hecho.
- **Escribir:** el área llama a `INoticeHistoryWriter.AddAsync` en la transacción de su hecho. El núcleo bloquea al miembro, relee su período y el plazo de Plataforma y avisa en vivo. Sin período vigente no escribe. Si la transacción se deshace, no queda nada. Hoy escribe Formularios al decidir una aprobación (`FormApprovalNoticeIssuer`), a quien cargó y no a quien decidió la propia.
- **Mostrar:** el área implementa `INoticeHistorySource`, que dice sus tipos, su módulo, qué orígenes ve todavía esa persona y a dónde lleva cada una. La consulta filtra por eso antes de paginar: no hay filas ocultas que se puedan contar.
- **El período** sale de la sesión. Lo ajeno, lo vencido, lo de otro período y lo de un módulo apagado contestan `Notifications.Entry.NotFound`. `moduleOff` nombra un módulo apagado solo a quien tenía novedades suyas.
- **El plazo** es `PlatformSettings.NoticeHistoryRetentionDays`, de 30 a 365 y 90 de entrada. Cada fila guarda su vencimiento y guardarla no lo extiende.
- **Se borran** al terminar la membresía (`NoticeEntriesMembershipEndParticipant`) y al vencer, en `notifications.read-cleanup`, que descubre las organizaciones con `tenant.list_organizations_with_expired_notices`.
- **El aviso en vivo** (`LiveNoticeKind.NoticeHistory`) lleva el período: `NoticeHistoryLiveNoticeGuard` no lo entrega a otra organización de la misma cuenta.

### Preguntas sobre la campana

`NoticeReadSource` expone `my_notice_history@1` en Empresa, con los filtros del historial, y `my_notices@1` al Asistente en Personal, Empresa y Plataforma. El acceso por WhatsApp requiere el canal de empleado habilitado. Una credencial MCP no representa a la persona. La consulta no marca leído, no confirma recepción y no resuelve el pendiente. La proyección para el modelo excluye enlaces, identificadores y parámetros de navegación.

`NotificationListBuilder` consulta las fuentes en serie. `IReadSavepoint` aísla cada lectura dentro de una transacción y ejecuta directamente por HTTP cuando no hay transacción. La lista `missing` identifica solo áreas que confirmaron acceso y módulo. Ante un fallo anterior a la autorización, el nombre se reemplaza por una indicación genérica.

### Fuentes

| `kind` | Fuente | Para quién | `link` |
|---|---|---|---|
| `personalLoginMethod` | `PersonalLoginMethodNotificationSource` | persona o empresa sin un [método propio](identidad.md#métodos-de-ingreso) disponible; nace con el último método verificado | `/cuenta` |
| `organizationPending` | `OrganizationPendingNotificationSource` | Plataforma con `platform.tenants.read`: una por organización pendiente de aprobación | la ficha de la organización |
| `recoveryRequested` | `RecoveryRequestedNotificationSource` | Plataforma con `platform.recoveries.manage`: uno por pedido de recuperación pendiente | `/plataforma/recuperaciones?status=Pending` |

Los módulos suman las suyas en su registro, sin que el núcleo los conozca: Formularios (`formApprovals`, `documentsToReview`, `documentsSuggestion`, `formPublicationFailed`, `ruleNoticeFailed`), WhatsApp (`assistantUnanswered`) e Integraciones (`integrationCredentialExpiring`). Cada una revisa que su módulo esté prendido. Ver [Formularios](formularios.md), [WhatsApp](whatsapp.md) y [Integraciones MCP](mcp.md).

## Avisos en vivo

- `GET /api/live-notices` (`LiveNoticesController`, Consumer y Business) y `GET /api/platform/live-notices` (`PlatformLiveNoticesController`, Platform). Es un stream SSE sin tiempo límite del pedido; el transporte, Redis y la reconexión están en la [ADR 0078](../decisions/0078-avisos-en-vivo-por-sse.md).
- **Se escriben dentro de la transacción** del caso de uso con `ILiveNoticeOutbox` y salen después del commit; un aviso nunca anuncia algo que no se guardó.
- **Cada aviso dice qué volver a leer, no el dato:** `LiveNoticeService` decide si quien escucha puede verlo según su destino (la cuenta, la organización o Plataforma), su acceso y los guardas de cada tema (`ILiveNoticeTopicGuard`).
- **El canal** (`LiveNoticeStreamResult`), con `Cache-Control: no-store`:

| Línea | Cuándo |
|---|---|
| `: connected` | al abrir |
| `event: notice` con `{topic, id, companyId?}` | un aviso que quien mira puede ver; `topic` es `whatsapp`, `assistant`, `forms`, `form-documents` o `notifications` |
| `: heartbeat` | cada 30 segundos con Redis sano; antes de cada uno se revalida la sesión (`LiveNoticeStreamAuthorizer`) |
| `event: resync` con `{}` | cada 30 segundos mientras Redis no responde |

- El servidor cierra el stream si la sesión, la membresía o la organización dejan de valer, y cuando Redis vuelve después de un corte: el cliente reconecta y relee lo activo. También lo cierra si la organización queda en mantenimiento o sin sus datos, o si la sesión es de antes de una mudanza (E10-H): la reconexión recibe el [503 con el motivo](contrato-http.md#la-organización-no-está-disponible). Cambiar de acceso u organización cierra la conexión anterior.

## Front

- La campana (`layouts/notifications/`) está en la barra de arriba en la compu y como botón que lleva a «Avisos» en el teléfono (`/avisos`, y `/plataforma/avisos` en Plataforma). Se lee al montarse, al volver el foco y al abrirse.
- Un `kind` que ni el núcleo ni un módulo instalado describen no se muestra ni cuenta. Tocar un aviso sin leer lo marca leído en la lista sin esperar al back y lleva a su `link`.
- Además de los avisos del back, el front suma «Hay una versión nueva del sistema» cuando no pudo cargar una pantalla nueva; tocarlo recarga.

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Application/Services/Notifications` | la campana, sus fuentes del núcleo y quién puede leer cada aviso en vivo |
| `src/ArquitecturaBaseMultitenant.Application/Models/Notifications` | la lista, el aviso y su contexto |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Notifications` | los streams de avisos en vivo |
| `src/ArquitecturaBaseMultitenant.Api/Notifications` | el formato SSE y la revalidación de la sesión |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Notifications` | el outbox de avisos en vivo |
| `src/ArquitecturaBaseMultitenant.Infrastructure/BackgroundJobs` | la limpieza de los leídos |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Notifications` | contexto, fuentes y contrato del aviso |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Notifications` | avisos en vivo entre copias |

## Lo verifica

- Domain: `NotificationReadTests`, la marca de leído.
- `NoticeReadTests` comprueba una falla SQL al principio y en el medio por HTTP y en el alcance del Asistente.
- Application: `NotificationServiceTests` (contexto por acceso, fuentes que fallan o salen del contrato, leído repetido) y `NotificationSourceTests` (quién recibe cada aviso del núcleo).
- Historial: `NoticeEntryTests`, `NoticeHistoryWriterTests`, `NoticeHistoryReaderTests` (el número visible) y `FormActionExecutionTests.DecisionNotices.cs` (una por decisión, búsqueda, guardado, módulo apagado, decisiones cruzadas y limpieza).
- API (Docker/Testcontainers): `NotificationsTests` (los tres accesos, aislamiento entre cuentas, dos «leído» a la vez, la baja y la limpieza), `NotificationReadsMigrationTests` y `LiveNoticesMultiCopyTests` (un aviso llega a quien escucha en otra copia de la Api).
- Front: `NotificationBell.test.tsx` y `NotificationsPage.test.tsx` (campana, lista, leído y textos), y `shared/api/liveNotices.test.ts` (reconexión y temas).

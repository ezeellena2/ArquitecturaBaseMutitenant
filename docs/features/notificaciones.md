# Notificaciones

**Revisado:** 2026-12-26

La campana lista lo que espera a quien mira, y los avisos en vivo ponen al día la pantalla sin recargar. Andan igual en los tres accesos: persona, empresa y Plataforma. Cómo se usa: [Avisos](../manual/identidad/avisos.mdx).

## El recorrido de un aviso

```mermaid
flowchart TD
  A["Algo cambia y se guarda"] --> B["Sale un aviso en vivo"]
  B --> C["La pantalla abierta vuelve a leer lo que cambió"]
  D["La persona abre la campana"] --> E["Se calcula qué le espera, con sus permisos"]
  A -.-> E
  E --> F["Toca un aviso y va a su pantalla"]
```

**Por ejemplo:** una organización nueva espera aprobación. Quien tiene `platform.tenants.read` la ve en la campana y llega a su ficha con un toque. Cuando otro operador la aprueba, el aviso desaparece: la lista se calcula cada vez que se lee y no se guarda.

## Qué está disponible y qué se está diseñando

El manual describe la campana que funciona hoy. El [programa N0–N12](../plans/notificaciones/plan-maestro.md) amplía ese circuito. Las páginas de diseño distinguen las piezas existentes de las previstas. Cada entrega incorpora su tarea al manual cuando se verifica en la aplicación.

| Para entender… | Consultá |
|---|---|
| Quién comunica, quién recibe, quién aprueba y cómo se administra | [Comunicaciones y pantallas](notificaciones-comunicaciones.md) |
| Cómo integrar un área nueva, el Asistente, catálogos y sistemas externos | [Orígenes e integraciones](notificaciones-integracion.md) |
| Qué se confirma, cómo se recupera un envío y cómo crece el sistema | [Entrega y operación](notificaciones-entrega.md) |
| Qué se aprobó en las cuatro marcas y qué se recorre por acceso | [61 pantallas aprobadas](../plans/notificaciones/diseno/general.md) |

**Diseño de las listas del Centro de avisos.** Rige la [decisión 327](../plans/formularios/hoja-de-ruta.md#decisiones-del-traspaso-22) y se programa con N0–N12. Abrir un aviso conserva el destino y los permisos vigentes, y separa la lectura, la resolución y la acción sobre el recurso.

### Cómo recorrer el diseño de Automatizaciones y campañas

El núcleo conserva la campana. El programa prevé sumar historial, recordatorios, comunicaciones de servicio y gestión de bajas aun sin contratar el módulo. La oferta comercial **Automatizaciones y campañas** agrega reglas de equipo, secuencias, públicos y canales configurables. Estas entregas siguen pendientes de implementación.

| Etapa | Resultado que se busca | Documentación |
|---|---|---|
| N0 · Preparación, identidad y contratos de extensión | Inventario N0–N12, claves alfanuméricas, lector de versiones y lienzo separado comprobables. Deja contratos de extensión, sin emisión. | [Spec](../plans/notificaciones/etapas/n00-cimientos/spec.md) · [Plan](../plans/notificaciones/etapas/n00-cimientos/plan.md) |
| N1 · Bandeja e historial del núcleo | Lectura propia en dos accesos, ciclo de membresía y actualización desde otra copia. | [Spec](../plans/notificaciones/etapas/n01-bandeja/spec.md) · [Plan](../plans/notificaciones/etapas/n01-bandeja/plan.md) |
| N2 · Recordatorios y escalamientos | El núcleo recuerda sin suscripción. Automations escalona una sola vez la tarea de aprobación todavía abierta. | [Spec](../plans/notificaciones/etapas/n02-escalamientos/spec.md) · [Plan](../plans/notificaciones/etapas/n02-escalamientos/plan.md) |
| N3 · Correo, resúmenes y diagnóstico | Aceptación idempotente por efecto, correo operativo separado de identidad y diagnóstico propio. | [Spec](../plans/notificaciones/etapas/n03-correo/spec.md) · [Plan](../plans/notificaciones/etapas/n03-correo/plan.md) |
| N4 · Políticas, plantillas y aprobaciones | Política efectiva, contenido revisado, doble control y simulación aislada utilizables por comunicados y campañas. | [Spec](../plans/notificaciones/etapas/n04-politicas/spec.md) · [Plan](../plans/notificaciones/etapas/n04-politicas/plan.md) |
| N5 · Plataforma comunica a organizaciones | Comunicación institucional, acuse por organización y control de cobertura independientes de la compra del módulo. | [Spec](../plans/notificaciones/etapas/n05-plataforma/spec.md) · [Plan](../plans/notificaciones/etapas/n05-plataforma/plan.md) |
| N6 · Clientes, consentimientos y campañas | Cortes verificables, preferencias independientes del módulo comercial, baja sin cuenta y campaña B2C con remitente autorizado. | [Spec](../plans/notificaciones/etapas/n06-clientes/spec.md) · [Plan](../plans/notificaciones/etapas/n06-clientes/plan.md) |
| N7 · WhatsApp y conversaciones | Canal de organización certificado y conversaciones enlazadas desde reglas o campañas sin motor de envío paralelo. | [Spec](../plans/notificaciones/etapas/n07-whatsapp/spec.md) · [Plan](../plans/notificaciones/etapas/n07-whatsapp/plan.md) |
| N8 · Catálogo de eventos, empresas y secuencias | Orígenes registrados, calendario, secuencia finita, seguimiento por objeto y variante de empresa con autoridad declarada. | [Spec](../plans/notificaciones/etapas/n08-secuencias/spec.md) · [Plan](../plans/notificaciones/etapas/n08-secuencias/plan.md) |
| N9 · Asistente y servidor MCP | Lectura, propuesta y ejecución autorizada por credencial con mandato vigente, mismo efecto aunque cambie la clave externa. | [Spec](../plans/notificaciones/etapas/n09-asistente-mcp/spec.md) · [Plan](../plans/notificaciones/etapas/n09-asistente-mcp/plan.md) |
| N10 · MCP saliente y bases externas | Lectura externa declarada, entrada de hechos registrada y reanudación segura por posición y versión. | [Spec](../plans/notificaciones/etapas/n10-fuentes-externas/spec.md) · [Plan](../plans/notificaciones/etapas/n10-fuentes-externas/plan.md) |
| N11 · Push, SMS, avisos internos, webhooks y chat | Seis familias adicionales certificables por separado. Configuración y salida diferenciadas por proveedor, canal, finalidad y contexto. | [Spec](../plans/notificaciones/etapas/n11-canales/spec.md) · [Plan](../plans/notificaciones/etapas/n11-canales/plan.md) |
| N12 · Resultados, operación y cierre integral | Matriz de certificación, métricas explicables, frenos mínimos y recuperación con resultados de los tres accesos. | [Spec](../plans/notificaciones/etapas/n12-operacion/spec.md) · [Plan](../plans/notificaciones/etapas/n12-operacion/plan.md) |

**Si administrás Plataforma**, empezá por [políticas y comunicaciones](notificaciones-comunicaciones.md) y seguí por [operación](notificaciones-entrega.md). **Si incorporás un área**, usá la [ficha para orígenes](notificaciones-integracion.md) y su caso de Soporte. **Si vas a dibujar**, el [pedido a Diseño](../plans/notificaciones/diseno/general.md) enlaza cada escena con su spec.

## Criterios de historial y acceso (N0 y N1)

Las 61 pantallas de escritorio y sus pares móviles tienen aprobación de diseño en Genérico, Nexobyte, Tower Travel y Del Sud. Cada una tiene un recorrido y un caso límite. La aplicación todavía ofrece la campana descrita abajo. Las pruebas que siguen corresponden al desarrollo previsto.

**Qué cuenta como novedad.** Una tarea que sigue abierta se calcula con los datos y permisos de su área. Una novedad histórica requiere una transición confirmada con identidad propia. Un mismo objeto puede generar ambas. Leer «Solicitud recibida» no aprueba la solicitud. Si un origen responde parcialmente, la ausencia de una fila no demuestra su resolución.

| Autoridad | Qué se consulta hoy | Qué se debe comprobar antes de guardar una novedad |
|---|---|---|
| Identidad | Método de acceso propio, alta de organización y recuperación pendientes | La condición se vuelve a evaluar en el acceso autorizado. Una alerta de Plataforma no se copia al historial de un miembro. |
| Formularios | Aprobaciones, revisión y sugerencias de documentos, publicación y aviso fallido | El área identifica la transición y el objeto visible. La decisión de una solicitud se conserva con el período habilitado, sin duplicar una tarea abierta. |
| WhatsApp | Temas sin respuesta | Mantener el vínculo con la conversación solo mientras exista acceso. El aviso no contiene el cuerpo del chat. |
| Integraciones | Credencial próxima a vencer | Revalidar permiso y estado. No guardar claves ni recuperar el aviso por el mero conocimiento de la referencia. |

### Preparación sin emisión (N0)

| Caso | Qué se cambia en la muestra | Resultado esperado |
|---|---|---|
| AV-00A · Inventario | Cruzar dos parejas de diseño o quitar una especificación | Se identifica el archivo faltante o el par incorrecto. Una búsqueda vacía no se interpreta como éxito. |
| AV-00B · Cierre | Cerrar una etapa anterior con el mismo número | Cada familia conserva su estado. Una operación temporal pendiente impide el cierre de su propia etapa. |
| AV-00C · Herramientas | Publicar por error una aprobación humana | Se detecta la exposición. La integración tampoco debe poder invocarla directamente. |
| AV-00D · Orígenes | Desconectar una fuente o conservar una versión anterior | Las demás siguen disponibles. La falta de datos no resuelve tareas. Las nueve fuentes concretas pueden producir más de un tipo de aviso. |

**Para probar en N1 · AV-01A y AV-01B.** Lucía tiene 51 novedades de Delta. Desde otra pestaña lee una de las 50 recientes. Al reconectar recupera la más antigua en el historial sin repetir las demás. Después abre desde Bosque un enlace de Delta. Puede cancelar sin ver el asunto. Si elige cambiar, se comprueba de nuevo el acceso antes de mostrar el detalle. Tras salir de Delta y volver a ingresar, el enlace del período anterior ya no abre el aviso.

## La campana

- `GET /api/notifications` y `POST /api/notifications/{id}/read` (`NotificationsController`), con `[Access(Consumer, Business, Platform)]`, sin permiso propio ni idempotencia. Lo arma `NotificationService`.
- **Los avisos no se guardan:** se calculan al leer, juntando lo que devuelve cada `INotificationSource` (`Application/Interfaces/Services/`). Solo se guarda qué abrió cada cuenta, en `identity.NotificationReads` (cuenta e `id` como clave única, `ReadAtUtc`).
- **El contexto** (`NotificationContext`) se calcula una vez por pedido: en Business, los permisos de la organización y de cada empresa en una sola lectura (`IPermissionService.GetBusinessPermissionsAsync`); en Platform, los del operador; en Consumer, ninguno. Cada fuente decide con él y devuelve solo lo que quien mira puede ver.
- **La lista:** hasta `NotificationListResponse.Limit` avisos, del más nuevo al más viejo, cada uno con `id`, `kind`, `params`, `occurredAtUtc`, `link` y `read`, más `unread`. El front arma el texto con `kind` y `params`, en el idioma de quien mira.
- **Una fuente rota no tumba a las demás:** las fuentes se leen de a una; si una falla o entrega un aviso fuera del contrato (un `id` vacío, de más de `TextLimits.NotificationId`, con barras; un instante no UTC; un `link` que no empieza con `/`), queda afuera y se registra en el log.
- **Marcar leído** no lleva cuerpo y responde 204. Vuelve a armar la lista: un `id` que no está entre los visibles se ignora sin distinguirlo. Dos «leído» a la vez dejan una sola fila: el choque con el índice único (`UniqueKeys.NotificationRead`) se toma como éxito. Marcar leído manda además un aviso en vivo a la misma cuenta, para que sus otras pestañas se actualicen.
- **Limpieza:** `NotificationReadCleanupJob` (`notifications.read-cleanup`, todos los días a las 03:25 UTC) borra en tandas lo abierto hace más de `NotificationRead.RetentionDays` (90 días), hasta que no queda nada o se termina el presupuesto de `CleanupDrain`. La baja de la cuenta lo borra con `NotificationReadDeletionParticipant`.
- **Un aviso puede volver a figurar sin leer:** pasados 90 días desde que se abrió, si su hecho sigue visible y no cambió, conserva el mismo `id` y ya no tiene marca. Le pasa a todas las fuentes menos `integrationCredentialExpiring`, que solo se muestra los 7 días previos al vencimiento. A `documentsToReview` y `documentsSuggestion` solo les pasa si la organización configuró plazos de más de 90 días para los documentos.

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
- Application: `NotificationServiceTests` (contexto por acceso, fuentes que fallan o salen del contrato, leído repetido) y `NotificationSourceTests` (quién recibe cada aviso del núcleo).
- API (Docker/Testcontainers): `NotificationsTests` (los tres accesos, aislamiento entre cuentas, dos «leído» a la vez, la baja y la limpieza), `NotificationReadsMigrationTests` y `LiveNoticesMultiCopyTests` (un aviso llega a quien escucha en otra copia de la Api).
- Front: `NotificationBell.test.tsx` y `NotificationsPage.test.tsx` (campana, lista, leído y textos), y `shared/api/liveNotices.test.ts` (reconexión y temas).

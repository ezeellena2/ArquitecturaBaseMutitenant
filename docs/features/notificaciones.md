# Notificaciones

**Revisado:** 2026-12-13

La campana y los avisos en vivo, en los tres accesos (persona, empresa y Plataforma). La campana lista lo que espera a quien mira; los avisos en vivo le dicen al front qué volver a leer sin recargar. Cómo se usa: [Avisos](../manual/identidad/avisos.mdx).

## Qué está disponible y qué se está diseñando

El manual describe la campana que funciona hoy. El [programa N0–N12](../plans/2026-12-15-notificaciones.md) amplía ese circuito. Las páginas de diseño distinguen las piezas existentes de las previstas. Cada entrega incorpora su tarea al manual cuando se verifica en la aplicación.

| Para entender… | Consultá |
|---|---|
| Quién comunica, quién recibe, quién aprueba y cómo se administra | [Comunicaciones y pantallas](notificaciones-comunicaciones.md) |
| Cómo integrar un área nueva, el Asistente, catálogos y sistemas externos | [Orígenes e integraciones](notificaciones-integracion.md) |
| Qué se confirma, cómo se recupera un envío y cómo crece el sistema | [Entrega y operación](notificaciones-entrega.md) |
| Qué tiene que dibujar Diseño y qué se recorre por acceso | [Encargo de pantallas](../plans/2026-12-15-notificaciones-diseno.md) |

### Cómo recorrer el diseño de Automatizaciones y campañas

El núcleo conserva la campana. El programa prevé sumar historial, recordatorios, comunicaciones de servicio y gestión de bajas aun sin contratar el módulo. La oferta comercial **Automatizaciones y campañas** agrega reglas de equipo, secuencias, públicos y canales configurables. Estas entregas siguen pendientes de implementación.

| Etapa | Resultado que se busca | Documentación |
|---|---|---|
| N0 · Preparación, identidad y contratos de extensión | Inventario N0–N12, claves alfanuméricas, lector de versiones y lienzo separado comprobables. Deja contratos de extensión, sin emisión. | [Spec](../plans/formularios/n0-cimientos.md) · [Plan](../plans/2026-12-16-etapa-n0-cimientos.md) |
| N1 · Bandeja e historial del núcleo | Lectura propia en dos accesos, ciclo de membresía y actualización desde otra copia. | [Spec](../plans/formularios/n1-bandeja.md) · [Plan](../plans/2026-12-15-etapa-n1-bandeja.md) |
| N2 · Recordatorios y escalamientos | El núcleo recuerda sin suscripción. Automations escalona una sola vez la tarea de aprobación todavía abierta. | [Spec](../plans/formularios/n2-escalamientos.md) · [Plan](../plans/2026-12-15-etapa-n2-escalamientos.md) |
| N3 · Correo, resúmenes y diagnóstico | Aceptación idempotente por efecto, correo operativo separado de identidad y diagnóstico propio. | [Spec](../plans/formularios/n3-correo.md) · [Plan](../plans/2026-12-15-etapa-n3-correo.md) |
| N4 · Políticas, plantillas y aprobaciones | Política efectiva, contenido revisado, doble control y simulación aislada utilizables por comunicados y campañas. | [Spec](../plans/formularios/n4-politicas.md) · [Plan](../plans/2026-12-15-etapa-n4-politicas.md) |
| N5 · Plataforma comunica a organizaciones | Comunicación institucional, acuse por organización y control de cobertura independientes de la compra del módulo. | [Spec](../plans/formularios/n5-plataforma.md) · [Plan](../plans/2026-12-15-etapa-n5-plataforma.md) |
| N6 · Clientes, consentimientos y campañas | Cortes verificables, preferencias independientes del módulo comercial, baja sin cuenta y campaña B2C con remitente autorizado. | [Spec](../plans/formularios/n6-clientes.md) · [Plan](../plans/2026-12-15-etapa-n6-clientes.md) |
| N7 · WhatsApp y conversaciones | Canal de organización certificado y conversaciones enlazadas desde reglas o campañas sin motor de envío paralelo. | [Spec](../plans/formularios/n7-whatsapp.md) · [Plan](../plans/2026-12-15-etapa-n7-whatsapp.md) |
| N8 · Catálogo de eventos, empresas y secuencias | Orígenes registrados, calendario, secuencia finita, seguimiento por objeto y variante de empresa con autoridad declarada. | [Spec](../plans/formularios/n8-secuencias.md) · [Plan](../plans/2026-12-15-etapa-n8-secuencias.md) |
| N9 · Asistente y servidor MCP | Lectura, propuesta y ejecución autorizada por credencial con mandato vigente, mismo efecto aunque cambie la clave externa. | [Spec](../plans/formularios/n9-asistente-mcp.md) · [Plan](../plans/2026-12-15-etapa-n9-asistente-mcp.md) |
| N10 · MCP saliente y bases externas | Lectura externa declarada, entrada de hechos registrada y reanudación segura por posición y versión. | [Spec](../plans/formularios/n10-fuentes-externas.md) · [Plan](../plans/2026-12-15-etapa-n10-fuentes-externas.md) |
| N11 · Push, SMS, avisos internos, webhooks y chat | Seis familias adicionales certificables por separado. Configuración y salida diferenciadas por proveedor, canal, finalidad y contexto. | [Spec](../plans/formularios/n11-canales.md) · [Plan](../plans/2026-12-15-etapa-n11-canales.md) |
| N12 · Resultados, operación y cierre integral | Matriz de certificación, métricas explicables, frenos mínimos y recuperación con resultados de los tres accesos. | [Spec](../plans/formularios/n12-operacion.md) · [Plan](../plans/2026-12-15-etapa-n12-operacion.md) |

**Si administrás Plataforma**, empezá por [políticas y comunicaciones](notificaciones-comunicaciones.md) y seguí por [operación](notificaciones-entrega.md). **Si incorporás un área**, usá la [ficha para orígenes](notificaciones-integracion.md) y su caso de Soporte. **Si vas a dibujar**, el [pedido a Diseño](../plans/2026-12-15-notificaciones-diseno.md) enlaza cada escena con su spec.

## La campana

- `GET /api/notifications` y `POST /api/notifications/{id}/read` (`NotificationsController`), con `[Access(Consumer, Business, Platform)]`, sin permiso propio ni idempotencia. Lo arma `NotificationService`.
- **Los avisos no se guardan:** se calculan al leer, juntando lo que devuelve cada `INotificationSource` (`Application/Interfaces/Services/`). Solo se guarda qué abrió cada cuenta, en `identity.NotificationReads` (cuenta e `id` como clave única, `ReadAtUtc`).
- **El contexto** (`NotificationContext`) se calcula una vez por pedido: en Business, los permisos de la organización y de cada empresa en una sola lectura (`IPermissionService.GetBusinessPermissionsAsync`); en Platform, los del operador; en Consumer, ninguno. Cada fuente decide con él y devuelve solo lo que quien mira puede ver.
- **La lista:** hasta `NotificationListResponse.Limit` avisos, del más nuevo al más viejo, cada uno con `id`, `kind`, `params`, `occurredAtUtc`, `link` y `read`, más `unread`. El front arma el texto con `kind` y `params`, en el idioma de quien mira.
- **Una fuente rota no tumba a las demás:** las fuentes se leen de a una; si una falla o entrega un aviso fuera del contrato (un `id` vacío, de más de `TextLimits.NotificationId`, con barras; un instante no UTC; un `link` que no empieza con `/`), queda afuera y se registra en el log.
- **Marcar leído** no lleva cuerpo y responde 204. Vuelve a armar la lista: un `id` que no está entre los visibles se ignora sin distinguirlo. Dos «leído» a la vez dejan una sola fila: el choque con el índice único (`UniqueKeys.NotificationRead`) se toma como éxito. Marcar leído manda además un aviso en vivo a la misma cuenta, para que sus otras pestañas se actualicen.
- **Limpieza:** `NotificationReadCleanupJob` (`notifications.read-cleanup`, a los 25 minutos de cada hora) borra en tandas lo abierto hace más de `NotificationRead.RetentionDays`. La baja de la cuenta lo borra con `NotificationReadDeletionParticipant`.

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

- El servidor cierra el stream si la sesión, la membresía o la organización dejan de valer, y cuando Redis vuelve después de un corte: el cliente reconecta y relee lo activo. Cambiar de acceso u organización cierra la conexión anterior.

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

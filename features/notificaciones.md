---
title: "Notificaciones"
sidebarTitle: "Resumen"
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/identidad/avisos) · [Recorridos de QA](/manual/pruebas/index)</Tip>

**Revisado:** 2026-12-16

**Referencia visual.** [Tandas aprobadas en Genérico](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/v7b-usuarios.md#listas-de-las-tandas-02-a-04). La apertura de un aviso conserva el destino y los permisos vigentes. Separar lectura, resolución y acción sobre el recurso. La adaptación de estas listas está pendiente.

La campana y los avisos en vivo, en los tres accesos (persona, empresa y Plataforma). La campana lista lo que espera a quien mira; los avisos en vivo le dicen al front qué volver a leer sin recargar. Cómo se usa: [Avisos](/manual/identidad/avisos).

## Qué está disponible y qué se está diseñando

El manual describe la campana que funciona hoy. El [programa N0–N12](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-notificaciones.md) amplía ese circuito. Las páginas de diseño distinguen las piezas existentes de las previstas. Cada entrega incorpora su tarea al manual cuando se verifica en la aplicación.

| Para entender… | Consultá |
|---|---|
| Quién comunica, quién recibe, quién aprueba y cómo se administra | [Comunicaciones y pantallas](/features/notificaciones-comunicaciones) |
| Cómo integrar un área nueva, el Asistente, catálogos y sistemas externos | [Orígenes e integraciones](/features/notificaciones-integracion) |
| Qué se confirma, cómo se recupera un envío y cómo crece el sistema | [Entrega y operación](/features/notificaciones-entrega) |
| Qué se aprobó en las cuatro marcas y qué se recorre por acceso | [61 pantallas aprobadas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-notificaciones-diseno.md) |

### Cómo recorrer el diseño de Automatizaciones y campañas

El núcleo conserva la campana. El programa prevé sumar historial, recordatorios, comunicaciones de servicio y gestión de bajas aun sin contratar el módulo. La oferta comercial **Automatizaciones y campañas** agrega reglas de equipo, secuencias, públicos y canales configurables. Estas entregas siguen pendientes de implementación.

| Etapa | Resultado que se busca | Documentación |
|---|---|---|
| N0 · Preparación, identidad y contratos de extensión | Inventario N0–N12, claves alfanuméricas, lector de versiones y lienzo separado comprobables. Deja contratos de extensión, sin emisión. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n0-cimientos.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-16-etapa-n0-cimientos.md) |
| N1 · Bandeja e historial del núcleo | Lectura propia en dos accesos, ciclo de membresía y actualización desde otra copia. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n1-bandeja.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-n1-bandeja.md) |
| N2 · Recordatorios y escalamientos | El núcleo recuerda sin suscripción. Automations escalona una sola vez la tarea de aprobación todavía abierta. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n2-escalamientos.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-n2-escalamientos.md) |
| N3 · Correo, resúmenes y diagnóstico | Aceptación idempotente por efecto, correo operativo separado de identidad y diagnóstico propio. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n3-correo.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-n3-correo.md) |
| N4 · Políticas, plantillas y aprobaciones | Política efectiva, contenido revisado, doble control y simulación aislada utilizables por comunicados y campañas. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n4-politicas.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-n4-politicas.md) |
| N5 · Plataforma comunica a organizaciones | Comunicación institucional, acuse por organización y control de cobertura independientes de la compra del módulo. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n5-plataforma.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-n5-plataforma.md) |
| N6 · Clientes, consentimientos y campañas | Cortes verificables, preferencias independientes del módulo comercial, baja sin cuenta y campaña B2C con remitente autorizado. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n6-clientes.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-n6-clientes.md) |
| N7 · WhatsApp y conversaciones | Canal de organización certificado y conversaciones enlazadas desde reglas o campañas sin motor de envío paralelo. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n7-whatsapp.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-n7-whatsapp.md) |
| N8 · Catálogo de eventos, empresas y secuencias | Orígenes registrados, calendario, secuencia finita, seguimiento por objeto y variante de empresa con autoridad declarada. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n8-secuencias.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-n8-secuencias.md) |
| N9 · Asistente y servidor MCP | Lectura, propuesta y ejecución autorizada por credencial con mandato vigente, mismo efecto aunque cambie la clave externa. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n9-asistente-mcp.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-n9-asistente-mcp.md) |
| N10 · MCP saliente y bases externas | Lectura externa declarada, entrada de hechos registrada y reanudación segura por posición y versión. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n10-fuentes-externas.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-n10-fuentes-externas.md) |
| N11 · Push, SMS, avisos internos, webhooks y chat | Seis familias adicionales certificables por separado. Configuración y salida diferenciadas por proveedor, canal, finalidad y contexto. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n11-canales.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-n11-canales.md) |
| N12 · Resultados, operación y cierre integral | Matriz de certificación, métricas explicables, frenos mínimos y recuperación con resultados de los tres accesos. | [Spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/n12-operacion.md) · [Plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-n12-operacion.md) |

**Si administrás Plataforma**, empezá por [políticas y comunicaciones](/features/notificaciones-comunicaciones) y seguí por [operación](/features/notificaciones-entrega). **Si incorporás un área**, usá la [ficha para orígenes](/features/notificaciones-integracion) y su caso de Soporte. **Si vas a dibujar**, el [pedido a Diseño](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-notificaciones-diseno.md) enlaza cada escena con su spec.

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
- **Limpieza:** `NotificationReadCleanupJob` (`notifications.read-cleanup`, a los 25 minutos de cada hora) borra en tandas lo abierto hace más de `NotificationRead.RetentionDays`. La baja de la cuenta lo borra con `NotificationReadDeletionParticipant`.

### Fuentes

| `kind` | Fuente | Para quién | `link` |
|---|---|---|---|
| `personalLoginMethod` | `PersonalLoginMethodNotificationSource` | persona o empresa sin un [método propio](/features/identidad#métodos-de-ingreso) disponible; nace con el último método verificado | `/cuenta` |
| `organizationPending` | `OrganizationPendingNotificationSource` | Plataforma con `platform.tenants.read`: una por organización pendiente de aprobación | la ficha de la organización |
| `recoveryRequested` | `RecoveryRequestedNotificationSource` | Plataforma con `platform.recoveries.manage`: uno por pedido de recuperación pendiente | `/plataforma/recuperaciones?status=Pending` |

Los módulos suman las suyas en su registro, sin que el núcleo los conozca: Formularios (`formApprovals`, `documentsToReview`, `documentsSuggestion`, `formPublicationFailed`, `ruleNoticeFailed`), WhatsApp (`assistantUnanswered`) e Integraciones (`integrationCredentialExpiring`). Cada una revisa que su módulo esté prendido. Ver [Formularios](/features/formularios), [WhatsApp](/features/whatsapp) y [Integraciones MCP](/features/mcp).

## Avisos en vivo

- `GET /api/live-notices` (`LiveNoticesController`, Consumer y Business) y `GET /api/platform/live-notices` (`PlatformLiveNoticesController`, Platform). Es un stream SSE sin tiempo límite del pedido; el transporte, Redis y la reconexión están en la [ADR 0078](/decisions/0078-avisos-en-vivo-por-sse).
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

# N10 · MCP saliente y bases externas (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n10-fuentes-externas.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

[Comunicaciones](../../features/notificaciones-comunicaciones.md), [orígenes](../../features/notificaciones-integracion.md), [entrega](../../features/notificaciones-entrega.md) y [contrato común](../2026-12-15-notificaciones-contratos.md). Contrastar con `Application/Modules/Integrations/Services/IntegrationCredentialService.cs` y `src/modules/integrations/components/IntegrationCredentialEditor.tsx` del front.

## Qué se construye

Usar observaciones externas de solo lectura como origen confiable únicamente después de validar contrato, autoridad local, caducidad y procedencia.

## Pantallas

`NT-Fuente-Externa`, `NT-Mapeo`, `NT-Sincronizacion` y sus pares móviles. El [encargo de Diseño](../2026-12-15-notificaciones-diseno.md) define las escenas, las referencias existentes y los estados de error de N10. Los nombres están pendientes de aprobación.

## Contrato

- CRUD R/observations {connectionRef,readRef,schemaRevision,mapping,scope,calendarId,maxAge,version?}.
- POST R/observations/{id}/preview, /baseline, /pause y /resume.
- GET R/observations/{id}/runs?after. notifications.sources.manage más mcp.manage o externaldatabases.manage y acceso de empresa.
- Notifications.Source.Drift (409), Notifications.Source.Unmapped (422), Notifications.Source.Stale (409).

Aplicar los prefijos, tipos, permisos, restricciones de escritura y respuestas del contrato común. K1 publica una operación por verbo y recurso con ejemplos de éxito, denegación y conflicto.

## Datos

NotificationObservations por referencia de conexión y revisión. NotificationObservationCheckpoints por partición y versión. NotificationObservedFacts única por organización, conexión, origen, clave externa protegida y versión. Retener huellas, no filas crudas. Marcar cobertura y último éxito. Separar reserva local, espera remota y confirmación local.

**Carga y aislamiento.** Esperas fuera de ApplicationDbContext y del scope READ ONLY, cola aislada, concurrencia por conector, timeout, circuito de recuperación y checkpoint durable. Una conexión lenta no retiene App.

## Pasos

1. Conexión MCP saliente de la organización con herramientas de lectura aprobadas y esquema sellado. El módulo dueño valida destino, autenticación, política de red y cambios de esquema. No transmitir información interna sensible a herramientas externas en el mismo turno. Una respuesta se trata como datos no confiables, nunca como instrucciones. No usar el permiso interactivo para automatizar sin mandato.

2. En bases externas, usar las consultas declaradas y selladas por Plataforma según KAN-477, parámetros tipados y la autorización de conexión y empresa. Reutilizar el túnel propio o administrado. No registrar SQL en la regla. Adquirir solo clave externa, revisión, estado, fecha y referencias permitidas. No importar datos personales para enriquecer públicos. Mapear a un recurso local único o dejar pendiente de revisión.

3. Primera lectura establece línea base sin envío histórico. Observar por páginas ordenadas con cursor estable de versión e ID. Releer la ventana de solapamiento con deduplicación. Avanzar posición y eventos juntos por página válida. Una baja exige tombstone explícita o fotografía completa verificada. Si falta orden fiable, aceptar solo instantáneas completas acotadas. Ante corte, resultado truncado, esquema cambiado o datos vencidos, frenar la automatización afectada y requerir resincronización. Nunca interpretar un vacío técnico como recuperación del caso.

## Acciones del asistente

notificationobservations.create/edit/pause/remove@1 prepara cambios de mapeo. org_notification_source_health@1 y notification_source_runs@1 sin parámetros, infraestructura ni secretos. No exponer en MCP una pasarela para invocar servidores o consultas arbitrarias. Línea base, credenciales y aprobación de lectura son humanas.

La [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp) define qué se puede guardar, listar e invocar. Los identificadores son de diseño hasta contrastar el catálogo en K1.

## Qué verificar al arrancar

N9. KAN-476 implementado y autorización explícita para observaciones programadas fuera del chat. KAN-477 con K0, ADR definitiva, dos túneles y lectura declarada habilitada. Hasta entonces, validar contratos con dobles y mantener cada conector real apagado.

## Decisiones tomadas

Lecturas declaradas y autorizadas. Ningún conector externo amplía el público. Ver [decisiones de producto y propuestas técnicas](../2026-12-15-notificaciones.md#decisiones-y-alcance) para distinguir su estado.

## Fuera de esta etapa

SQL o herramientas escritas por el modelo, escrituras remotas desde el conector de lectura y uso sin mandato.

## Cómo se cierra

Simular herramientas que cambian esquema y devuelven instrucciones. Cortar cada túnel en la segunda página, repetir filas y recibir datos viejos. Dos copias disputan la posición. Revocar conexión o empresa durante la lectura. Ningún caso dispara un envío duplicado.

Aplicar la [matriz de verificación](../2026-12-15-notificaciones-verificacion.md). Registrar por separado Código listo y Verificada.

## Requisitos previos

Validar los puntos del arranque en K0, el tablero de N10 con sus estados y el contrato de K1 antes de implementar en paralelo.

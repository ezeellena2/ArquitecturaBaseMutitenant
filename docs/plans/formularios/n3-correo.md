# N3 · Correo, resúmenes y diagnóstico (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n3-correo.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

[Comunicaciones](../../features/notificaciones-comunicaciones.md), [orígenes](../../features/notificaciones-integracion.md), [entrega](../../features/notificaciones-entrega.md) y [contrato común](../2026-12-15-notificaciones-contratos.md). Contrastar con `Application/Services/Messaging/OutboxDispatchService.cs` y `src/modules/assistant/components/AssistantReportCard.tsx` del front.

## Qué se construye

Enviar correo mínimo a miembros y un resumen diario autorizado. Distinguir rechazo comprobado, vencimiento y resultado incierto.

## Pantallas

`NT-Resumen`, `NT-Entregas`, `NT-Diagnostico`, `NT-Revision` y sus pares móviles. El [encargo de Diseño](../2026-12-15-notificaciones-diseno.md) define las escenas, las referencias existentes y los estados de error de N3. Los nombres están pendientes de aprobación.

## Contrato

- GET/PUT U/digest {mode,time,zone,quietFrom?,quietTo?,pausedUntilUtc?,version} → preferencia.
- GET H/diagnosis/{id} → motivo propio seguro.
- GET R/deliveries y /{id} con notifications.read.
- POST R/deliveries/{id}/retry y /review {reason,version} con notifications.manage y permiso del origen → 202 o revisión.
- Notifications.Delivery.Uncertain (409), Notifications.Delivery.Expired (409), Notifications.Delivery.NotApplicable (409).

Aplicar los prefijos, tipos, permisos, restricciones de escritura y respuestas del contrato común. K1 publica una operación por verbo y recurso con ejemplos de éxito, denegación y conflicto.

## Datos

NotificationDigestSubscriptions por miembro y período. NotificationDeliveries por clave lógica de efecto, canal e intento autorizado, referencia de aceptación, motivo, vigencia y estado. Índices de conciliación, período y limpieza. Reutilizar aceptación durable de E10 y propósito específico en WindowQuotaPurpose. Mantener evidencia mínima de efecto hasta cerrar el horizonte de reentrega.

**Carga y aislamiento.** Una página de referencias por resumen, sin cargar toda la historia. Devolver conexiones locales antes de esperar al proveedor. Rotar organizaciones y preservar orden por destino.

## Pasos

1. La regla de aprobación permite agregar correo verificado de un miembro elegible. Las comunicaciones opcionales admiten pausa, silencio que cruza medianoche y agrupación diaria por cuenta y organización. Una sola suscripción diaria. Resumen vacío se omite. Resolver referencias al preparar el correo y al enviar. Sin direcciones libres, adjuntos ni respuestas. URL interna canónica con pista de organización.

2. Separar «Mi diagnóstico» de los resultados organizacionales. Una cuenta consulta su propia autorización y preferencias. El administrador ve motivos operativos generales. Un resultado incierto conserva obligación y reserva hasta conciliación. Revisión humana con motivo no reenvía. Reintentar únicamente un rechazo confirmado y recuperable con nueva identidad causal.

3. Reservar presupuesto por efecto, canal y período. Proteger los cupos de códigos e invitaciones. Mantener KAN-475, prioridad Notice y vigencia original. No convertir un proveedor que aceptó el mensaje en entrega leída.

## Acciones del asistente

notificationdigest.edit@1 en NT-Resumen → PUT U/digest. Lecturas privadas excluidas de MCP. org_notification_delivery_status@1 y notification_deliveries@1 agregados por finalidad, canal y estado con notifications.read. Exportar exige notifications.export y autorización del origen. Revisión y reintento son humanos.

La [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp) define qué se puede guardar, listar e invocar. Los identificadores son de diseño hasta contrastar el catálogo en K1.

## Qué verificar al arrancar

N2 y aceptación idempotente del despacho aprobada en H07. Comprobar presupuesto SMTP, contratos de vigencia y observadores de salida.

## Decisiones tomadas

Primer canal externo por correo a miembro. WhatsApp tiene entrega propia en N7. Ver [decisiones de producto y propuestas técnicas](../2026-12-15-notificaciones.md#decisiones-y-alcance) para distinguir su estado.

## Fuera de esta etapa

Direcciones externas arbitrarias, WhatsApp y reporte nominal.

## Cómo se cierra

Cortar tras commit receptor, repetir recepción y verificar una obligación. Revocar correo, rol y módulo antes del despacho. Probar zona que repite hora, resumen vacío, suspensión, cuota agotada y entrega incierta sin fallback ni reintento MCP.

Aplicar la [matriz de verificación](../2026-12-15-notificaciones-verificacion.md). Registrar por separado Código listo y Verificada.

## Requisitos previos

Validar los puntos del arranque en K0, el tablero de N3 con sus estados y el contrato de K1 antes de implementar en paralelo.

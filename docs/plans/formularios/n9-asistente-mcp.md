# N9 · Asistente y servidor MCP (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n9-asistente-mcp.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

[Comunicaciones](../../features/notificaciones-comunicaciones.md), [orígenes](../../features/notificaciones-integracion.md), [entrega](../../features/notificaciones-entrega.md) y [contrato común](../2026-12-15-notificaciones-contratos.md). Contrastar con `Application/Services/Capabilities/CapabilityInvoker.cs` y `src/shared/assistant-actions/AssistantProposalDialog.tsx` del front.

## Qué se construye

Consultar externamente, preparar borradores y solicitar ejecuciones de reglas ya aprobadas sin delegar poderes de administración.

## Pantallas

`NT-Asistente`, `NT-Integraciones`, `NT-Ejecucion` y sus pares móviles. El [encargo de Diseño](../2026-12-15-notificaciones-diseno.md) define las escenas, las referencias existentes y los estados de error de N9. Los nombres están pendientes de aprobación.

## Contrato

- GET R/capabilities → disponibilidad por operación.
- POST R/executions {ruleId,revision,originRef,occurrenceRef} con notifications.execute y autoridad del hecho → 202 {executionId,state}.
- GET R/rules/{id}/mandates con notifications.read. POST R/rules/{id}/mandates {revision,actorRef,scope,purpose,limit,expiresAtUtc,approvalRef} y POST R/mandates/{id}/revoke {reason,version} con notifications.approve y prueba reciente del responsable. El mandato hereda los máximos de la aprobación y se invalida al cambiar la revisión o revocar la credencial. Operaciones humanas en NT-Integraciones.
- GET R/executions/{id} con permiso de lectura y del origen.
- POST /mcp mediante catálogo existente.
- Notifications.Execution.NotApproved (409), Notifications.Execution.OutsideMandate (403) solo para regla visible.

Aplicar los prefijos, tipos, permisos, restricciones de escritura y respuestas del contrato común. K1 publica una operación por verbo y recurso con ejemplos de éxito, denegación y conflicto.

## Datos

NotificationExecutionMandates por regla y revisión, emisor autorizado, ámbito, propósito, tope, caducidad y revocación. NotificationExecutionRequests con referencia durable de idempotencia, vínculo a credencial o actor, estado y efecto único. Índices por mandato, hecho y período. Sin prompt almacenado en el diagnóstico.

**Carga y aislamiento.** Descubrimiento por catálogo y permisos agrupados, filtros y límites del servidor, cuota integrationCall y sin esperar proveedores dentro del scope de lectura.

## Pasos

1. El Asistente responde preguntas sobre reglas, próximos disparos, causas seguras y costos estimados. Para un cambio abre el editor con comparación, efectos y alcance. En WhatsApp solo ofrece revisar en la app. Confirmar por la ruta ordinaria según ADR 0068. Una solicitud de disparo no aporta destinatarios ni cuerpo. Solo selecciona regla vigente y referencia a un hecho comprobable. Un disparo autónomo requiere mandato humano previo y contrato explícito de ejecución. No ampliar las facultades del chat por interpretación de texto.

2. El servidor MCP lista por credencial las herramientas autorizadas y repite los controles al invocar, al reanudar una clave y al consultar el resultado. Admitir disparo sin intervención manual por una integración exclusivamente dentro del mandato aprobado. El motor vuelve al origen para verificar vigencia, audiencia y causalidad. Una nueva clave de transporte para el mismo hecho no crea un segundo efecto.

3. Diferenciar lectura privada, reporte agregado, gestión de borrador y ejecución de revisión. Registro sin identidad humana para Integraciones. Sin herramienta de aprobación, reenviar inciertos, autorizar contactos, cambiar mínimos o sustituir cuenta. Documentar ejemplos exitosos y errores seguros en el inventario MCP.

## Acciones del asistente

notificationexecutions.create@1 → POST R/executions en NT-Ejecucion con efecto declarado. org_notification_execution@1 y notification_execution_totals@1. Registrar fuente de guardado, writer, binding durable, docs y ejemplos. Las herramientas propias requieren exclusión de lectura humana tanto en descubrimiento como ejecución.

La [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp) define qué se puede guardar, listar e invocar. Los identificadores son de diseño hasta contrastar el catálogo en K1.

## Qué verificar al arrancar

N8 y KAN-341. Inventariar por etapa las capacidades, acciones, reports, excepciones humanas y contratos vigentes. Confirmar el actor de integración y las restricciones de ADR 0064, 0068 y 0074.

## Decisiones tomadas

Asistente e integraciones preparan propuestas y disparan reglas aprobadas dentro de su autorización. Ver [decisiones de producto y propuestas técnicas](../2026-12-15-notificaciones.md#decisiones-y-alcance) para distinguir su estado.

## Fuera de esta etapa

Aprobar mediante una credencial o usar el chat como canal para transferir datos internos a un tercero.

## Cómo se cierra

Consultar con credencial de Delta y revocarla entre listado y llamada. Repetir solicitud tras perder respuesta. Cambiar el público por argumento extra y rechazar. Validar propuesta en chat web, enlace de WhatsApp y reporte sin dimensión empresarial explícita.

Aplicar la [matriz de verificación](../2026-12-15-notificaciones-verificacion.md). Registrar por separado Código listo y Verificada.

## Requisitos previos

Validar los puntos del arranque en K0, el tablero de N9 con sus estados y el contrato de K1 antes de implementar en paralelo.

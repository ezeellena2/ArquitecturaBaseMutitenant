# N12 · Resultados, operación y cierre integral (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n12-operacion.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

[Comunicaciones](../../features/notificaciones-comunicaciones.md), [orígenes](../../features/notificaciones-integracion.md), [entrega](../../features/notificaciones-entrega.md) y [contrato común](../2026-12-15-notificaciones-contratos.md). Contrastar con `Application/Services/Messaging/MessageQuotaGuard.cs` y `src/modules/assistant/components/AssistantReportCard.tsx` del front.

## Qué se construye

Administrar capacidad, calidad, auditoría y recuperación. Comprobar de punta a punta el programa en varias copias y destinos.

## Pantallas

`NT-Resultados`, `Plat-NT-Operacion`, `NT-Detalle-Ejecucion` y sus pares móviles. El [encargo de Diseño](../2026-12-15-notificaciones-diseno.md) define las escenas, las referencias existentes y los estados de error de N12. Los nombres están pendientes de aprobación.

## Contrato

- GET R/results {period,channel?,purpose?,scope?} y GET P/operations {period,family?,provider?} → métricas con denominador y cobertura.
- POST P/operations/{id}/freeze, /reconcile y /resume {reason,version} → 202. notifications.read/export con permiso vivo de origen. platform.notifications.read/operate con prueba reciente para escritura.
- Notifications.Operation.Unreconciled (409).

Aplicar los prefijos, tipos, permisos, restricciones de escritura y respuestas del contrato común. K1 publica una operación por verbo y recurso con ejemplos de éxito, denegación y conflicto.

## Datos

Proyecciones agregadas por ámbito, período, canal y moneda con posición comprobable. Reconstruibles desde efectos autorizados, sin destinatarios en el agregado de Plataforma. Incidentes y órdenes de operación centrales por versión, motivo y actor. Exportación temporal en StoredFiles con vencimiento y reautorización de descarga.

**Carga y aislamiento.** Agregados incrementales, consultas acotadas y exportación por lotes. Medir con tráfico mixto, pool reducido y convivencia de versiones. Diferenciar espera de cola, base y proveedor.

## Pasos

1. Panel de organización con período, zona, origen, canal y finalidad. Separar elegibles, excluidos, aceptados, entregados, inciertos, vencidos, bajas y acuses. Mostrar costo reservado y consumido por moneda. Un recibo faltante significa desconocido. Exponer objetivos y resultados cuando el módulo dueño los declare, sin inferir causalidad comercial por abrir un mensaje.

2. Panel de Plataforma por proveedor, familia, estado y organización autorizada. Mostrar pendiente más viejo, demora por fase, saturación de conexiones, cuotas, costo, conectores atrasados e incidentes. Permitir detener admisiones, congelar canal, solicitar conciliación y reabrir gradualmente con motivo, 2FA reciente y auditoría. No hay acceso a cuerpos privados. Emergencias de notificaciones nunca detienen identidad.

3. Validar restauración, migración en ambas direcciones, duplicados, corte de transporte, doble versión, cambios de identidad y bajas. Generar el manual de operación, la matriz de adaptadores certificados y el orden de recuperación. Mantener cerrada cualquier familia sin recibos reconciliados.

## Acciones del asistente

org_notification_results@1, notification_channel_performance@1 y notification_costs@1 por moneda. Consulta MCP agregada autorizada. No hay ABM de negocio nuevo. Operaciones críticas quedan fuera del Asistente y MCP por requerir prueba reciente y actor de Plataforma.

La [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp) define qué se puede guardar, listar e invocar. Los identificadores son de diseño hasta contrastar el catálogo en K1.

## Qué verificar al arrancar

N11 y matriz de certificación de canales. Reunir versiones habilitadas, cuotas, dependencias reales, telemetría y condiciones de recuperación de cada entrega.

## Decisiones tomadas

Cobertura medible por canal y recuperación sin repetir efectos. Ver [decisiones de producto y propuestas técnicas](../2026-12-15-notificaciones.md#decisiones-y-alcance) para distinguir su estado.

## Fuera de esta etapa

Administración de secretos desde reportes, acceso a mensajes privados o recuperación que fuerce un reenvío.

## Cómo se cierra

Comparar totales con efectos únicos y recibos tardíos. Consultar cohortes pequeñas y descargas después de revocación. Trasladar con dos copias y estados inciertos. Aislar una caída externa. Verificar los recorridos completos de las tres audiencias y la incorporación de un origen ficticio sin modificar el evaluador.

Aplicar la [matriz de verificación](../2026-12-15-notificaciones-verificacion.md). Registrar por separado Código listo y Verificada.

## Requisitos previos

Validar los puntos del arranque en K0, el tablero de N12 con sus estados y el contrato de K1 antes de implementar en paralelo.

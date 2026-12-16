# N1 · Bandeja e historial del núcleo (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n1-bandeja.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

[Comunicaciones](../../features/notificaciones-comunicaciones.md), [orígenes](../../features/notificaciones-integracion.md), [entrega](../../features/notificaciones-entrega.md) y [contrato común](../2026-12-15-notificaciones-contratos.md). Contrastar con `Application/Services/Notifications/NotificationService.cs` y `src/layouts/notifications/NotificationsPage.tsx` del front.

## Qué se construye

Separar atención, historia y lectura. Conservar la experiencia de Plataforma y permitir guardar una decisión más antigua que el resumen.

## Pantallas

`NT-Bandeja`, `NT-Preferencias` y sus pares móviles. El [encargo de Diseño](../2026-12-15-notificaciones-diseno.md) define las escenas, las referencias existentes y los estados de error de N1. Los nombres están pendientes de aprobación.

## Contrato

- GET /api/notifications → contrato vigente más información parcial opcional.
- POST /api/notifications/{id}/read conserva semántica para visibles.
- GET H/entries?after&area&state&kind&saved → cursor de {id,kind,params,occurredAtUtc,read,saved,link}.
- PUT H/entries/{id}/read, PUT y DELETE H/entries/{id}/saved → 204.
- GET U/preferences → {showOptionalInBell,version}. PUT U/preferences con ambos campos → {version}. H requiere sesión propia Persona u Organización para las entradas nuevas. U separa guardados por acceso para el Asistente.
- Notifications.Entry.NotFound (404) al consultar una entrada ajena.

Aplicar los prefijos, tipos, permisos, restricciones de escritura y respuestas del contrato común. K1 publica una operación por verbo y recurso con ejemplos de éxito, denegación y conflicto.

## Datos

NotificationEntries (OwnerId, MembershipEpoch?, Kind, OriginId, OccurrenceId, OccurredAtUtc, ReadAtUtc?, SavedAtUtc?, ExpiresAtUtc), única por ámbito, destinatario, período, tipo y ocurrencia. Índice de historial por propietario, fecha e ID y parcial de guardados. NotificationPreferences única por propietario y período. Destino central personal u operativo de organización. Platform conserva NotificationReads. Borrar al vencer, baja o fin del período.

**Carga y aislamiento.** Filtrar por propietario antes del cursor y reautorizar por lotes. Acotar el trabajo aunque haya páginas enteras invisibles y devolver continuación sin revelar cuántas se descartaron.

## Pasos

1. Forms produce una novedad para el autor humano autorizado al confirmar aprobación o rechazo, una por decisión. Sin motivo privado. Un rechazo revertido no deja entrada. El detalle lo vuelve a habilitar Forms. La referencia caduca si el caso se invalida. Una cuenta sin origen compatible ve la explicación de la vista vacía.

2. La campana conserva un máximo de 50. Reservar primero los pendientes vivos visibles y completar con novedades recientes, deduplicar por clase e identidad y ordenar el resultado por fecha e ID. El indicador cuenta únicamente lo visible sin leer. Conservar el aviso local de actualización del front. Separar la marca global de aviso vivo del estado personal de una entrada. El cliente anterior que abre una entrada visible mediante la ruta antigua debe actualizar la misma marca.

3. El historial usa cursor de fecha e ID. Guardar no extiende la vigencia ni concede visibilidad. La preferencia inicial permite incluir u ocultar novedades opcionales en el resumen, sin borrar el historial. Personal y Business independientes. Desde una señal SSE se invalidan las consultas del ámbito afectado. Una falla de una fuente deja indicador parcial sin nombrar orígenes ajenos.

## Acciones del asistente

notificationpreferences.edit@1 en NT-Preferencias → PUT U/preferences con requisito del acceso, acción independiente por acceso. Lectura propia exclusivamente humana. Ningún dataset nominal ni herramienta MCP personal. Marcar leído y guardar son estado de sesión.

La [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp) define qué se puede guardar, listar e invocar. Los identificadores son de diseño hasta contrastar el catálogo en K1.

## Qué verificar al arrancar

E10-H con destino personal, operativo, bajas y RLS resueltos. Confirmar contrato de campana, límite 50 y eventos de decisión de Forms.

## Decisiones tomadas

Bandeja, historial y preferencias en núcleo. Las tareas pendientes conservan su autoridad original. Ver [decisiones de producto y propuestas técnicas](../2026-12-15-notificaciones.md#decisiones-y-alcance) para distinguir su estado.

## Fuera de esta etapa

Motores de reglas, entrega externa nueva e historia persistida de operadores.

## Cómo se cierra

Aprobar S-082 en otra copia, abrir el aviso 51, guardarlo y retirar el permiso. Probar rollback, lecturas simultáneas, ID de otra cuenta, fuente caída, reconexión SSE y reingreso con nueva membresía. Verificar que el cliente anterior no pierda avisos vivos.

Aplicar la [matriz de verificación](../2026-12-15-notificaciones-verificacion.md). Registrar por separado Código listo y Verificada.

## Requisitos previos

Validar los puntos del arranque en K0, el tablero de N1 con sus estados y el contrato de K1 antes de implementar en paralelo.

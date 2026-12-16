# N2 · Recordatorios y escalamientos (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n2-escalamientos.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

[Comunicaciones](../../features/notificaciones-comunicaciones.md), [orígenes](../../features/notificaciones-integracion.md), [entrega](../../features/notificaciones-entrega.md) y [contrato común](../2026-12-15-notificaciones-contratos.md). Contrastar con `Application/Modules/Forms/Services/FormApprovalService.cs` y `src/modules/forms/pages/FormRulesPage.tsx` del front.

## Qué se construye

Entregar recordatorios gratuitos y un primer escalamiento de aprobaciones por campana. Instalar y retirar la automatización sin afectar al núcleo.

## Pantallas

`NT-Recordatorios`, `NT-Recordatorio`, `NT-Reglas`, `NT-Regla`, `NT-Simulacion`, `NT-Agenda` y sus pares móviles. El [encargo de Diseño](../2026-12-15-notificaciones-diseno.md) define las escenas, las referencias existentes y los estados de error de N2. Los nombres están pendientes de aprobación.

## Contrato

- GET/POST U/reminders, PUT/DELETE U/reminders/{id} {origin?,localDate,time,zone,version?} → recordatorio o 204.
- CRUD R/rules {name,formId,delayMinutes,roleId,version?}. Alta y edición generan un borrador inactivo. No aceptar el estado como campo editable.
- POST R/rules/{id}/activate, /pause y /resume {revision,version}. Activar o reanudar requiere confirmación humana y una revisión válida.
- POST R/rules/preview {draft,sampleId?,atUtc} → {eligible,steps,reason}.
- GET R/schedule → agenda paginada. Leer con notifications.read y configurar con notifications.manage más política Forms.
- Notifications.Rule.InvalidOrigin (422), Notifications.Rule.Duplicate (409).

Aplicar los prefijos, tipos, permisos, restricciones de escritura y respuestas del contrato común. K1 publica una operación por verbo y recurso con ejemplos de éxito, denegación y conflicto.

## Datos

NotificationReminders con propietario, período, DueAtUtc, OccurrenceId y referencia opcional. NotificationRules y NotificationRuleRevisions por organización con número de revisión único. NotificationScheduledSteps por tarea, episodio, revisión y paso, Attempts y NextAttemptAtUtc. Reutilizar la reserva del mecanismo de turnos. Índice parcial de pendientes por próxima fecha y organización. Confirmar hecho y obligación inicial juntos. Incluir todos los ítems reintentables en ItemTypes.

El calendario descubre vencimientos por índice y destino autorizado con `IScheduledJob` y la frecuencia admitida en E10. Para Business usar `TenantJobRunner` sobre organizaciones descubiertas y `PerOrganizationTurn`. En Personal procesar por propietario en el destino central con exclusión compartida. El trabajo del reloj solo materializa vencimientos. La recuperación técnica sigue el transporte vigente de cada familia. No crear un temporizador por regla.

**Carga y aislamiento.** Separar turnos del núcleo y del módulo. Reclamar lotes por destino, guardar cursor de expansión y resolver roles por página. Sin recorrido ciego de organizaciones.

## Pasos

1. El recordatorio pertenece al propietario del acceso actual. Admite una fecha futura y un recurso que declare el origen. Personal puede crear uno sin recurso con asunto fijo «Revisar mis pendientes». En Organización se vincula también al período de membresía. Al vencer, producir una sola entrada o suprimir si ya no corresponde. Es independiente del módulo pago.

2. La organización elige formulario, espera y un rol de organización. El disparador es una tarea de aprobación efectivamente abierta desde la activación. La política del origen separa seguimiento y facultad de decidir. Si el rol queda vacío, mostrar «Sin destinatarios habilitados». No redirigir. Detectar duplicados exactos por formulario, rol, demora, propósito y canal.

3. La simulación valida el caso sin grabar, reservar envíos ni mostrar preferencias, cantidades privadas o miembros. En el vencimiento, serializar con Forms siguiendo su orden de locks. Corrección y anulación reemplazan o cancelan el episodio. La pausa cancela pendientes recuperables. La reanudación cubre hechos nuevos.

## Acciones del asistente

notificationreminders.create/edit/remove@1 para U/reminders en diálogo personal. notificationrules.create/edit/remove@1 para borradores R/rules en NT-Regla y listado. org_notification_rules@1, org_notification_schedule@1 y org_notification_simulate@1. Los writers solo gestionan borradores. La activación, la pausa y la reanudación requieren la pantalla humana. Preview es lectura con excepción HTTP específica. Dataset de agenda por estado y tipo autorizado.

La [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp) define qué se puede guardar, listar e invocar. Los identificadores son de diseño hasta contrastar el catálogo en K1.

## Qué verificar al arrancar

N1 verificada en el contrato. Confirmar el turno vigente, la exclusión de autor y la disponibilidad del catálogo comercial.

## Decisiones tomadas

Recordatorios propios gratuitos por campana. Regla de seguimiento limitada a un rol de organización y una demora. Ver [decisiones de producto y propuestas técnicas](../2026-12-15-notificaciones.md#decisiones-y-alcance) para distinguir su estado.

## Fuera de esta etapa

Condiciones sobre respuestas, correo y programación por empresa.

## Cómo se cierra

Crear recordatorio A → B → A. Decidir antes, durante y después del plazo. Corregir el formulario, quitar el rol y retirar el módulo. Encolar 600 ítems frente a uno de otra organización con Redis caído. Confirmar que recordar sigue funcionando sin el módulo.

Aplicar la [matriz de verificación](../2026-12-15-notificaciones-verificacion.md). Registrar por separado Código listo y Verificada.

## Requisitos previos

Validar los puntos del arranque en K0, el tablero de N2 con sus estados y el contrato de K1 antes de implementar en paralelo.

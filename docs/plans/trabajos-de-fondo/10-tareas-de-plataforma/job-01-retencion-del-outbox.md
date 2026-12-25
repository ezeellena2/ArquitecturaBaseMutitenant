# E10 · Job 1 · Retención del Outbox

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decisión aprobada.** Plataforma configura de 7 a 90 días enteros, inicialmente 30. Mantener `messaging.outbox-retention` diario a las 03:30 UTC, sin pausa, desactivación, cambio de horario ni purga manual. Guardar nunca ejecuta la limpieza.

**JP2 y B13.** Guardar `outboxRetentionDays` en `platform.PlatformSettings`. En la próxima limpieza aplicar el plazo vigente a todos los envíos terminados, incluidos los existentes. Contar desde el cierre (`ClosedAtUtc`, [ADR 0062](../../../decisions/0062-retencion-de-los-datos-del-ingreso.md)). Reducir puede adelantar borrados y ampliar protege lo aún conservado, sin recuperar lo eliminado. Son independientes la vigencia de envío, la gracia de baja y el historial del transporte. En ese mismo cambio de contrato corregir la descripción de `invitationDelivery`: todavía dice que sin fila en la cola es `Sent`, y es `Uncertain`.

1. **Política.** Leer el plazo vigente en cada corrida, donde hoy está fijo en `OutboxRetentionPolicy`. Recalcular el corte si cambió la política antes del borrado. Ante una política insegura conservar la fila. Habilitar la edición cuando ambas versiones respeten la política.
2. **Simulación.** Usar la misma fecha y las mismas exclusiones que `OutboxRetentionRepository` y `platform.purge_outbox_messages`. Los envíos sin `ClosedAtUtc` se cuentan por su fecha prudente, sin presentarla como la real. Medir el conteo con volumen antes de habilitar plazos menores (la página de la purga ya se mide en `CleanupIndexPlanTests`).
3. **JP6 y B6.** En `PlatformSettingsTests`, `OutboxRetentionTests` y `WhatsAppOutboxRetentionTests` comparar simulación y función SQL con reloj controlado. Cubrir los límites del plazo, la ampliación concurrente y dos réplicas y versiones sin reenvíos.

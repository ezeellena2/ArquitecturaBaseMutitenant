# E10 · Job 3 · Retención de identidad

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

Mantener `identity.retention` diario y protegido. Corregir dos crecimientos sin cota (defectos actuales). `AccountDeletionCancelTickets` solo se borra al completar una baja: purgar en lotes los tickets vencidos de bajas canceladas. `OpenIddictPruner` borra cada tramo de un día con un único `DELETE` sin límite de filas: acotar cada lote y coordinar el plazo con KAN-841. Al anonimizar, limpiar `DeletionScheduledForUtc` o hacer parcial su índice. Prueba en `IdentityRetentionTests`: 10.000 tickets vencidos y un tramo grande de tokens se purgan en lotes sin tocar los vigentes.

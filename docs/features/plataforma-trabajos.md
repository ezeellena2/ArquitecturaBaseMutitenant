# Trabajos de Plataforma

**Revisado:** 2026-12-27

Un operador puede averiguar cuándo se ejecutó una limpieza y qué función tiene pedidos demorados. [Manual](../manual/plataforma/trabajos.mdx) · [Catálogo y alta de otra área](../plans/trabajos-de-fondo/10-tareas-de-plataforma/spec-parte-catalogo.md) · [Contrato y datos](../plans/trabajos-de-fondo/10-tareas-de-plataforma/spec-parte-contrato.md).

## Operaciones y canales

Las cinco consultas requieren `access=platform` y el permiso vigente `platform.jobs.read`. Se autorizan en cada pedido, incluso al pasar de la lista a una ficha. El permiso se entregó por única vez a quienes leían Auditoría o administraban operadores. Una revocación posterior se respeta aunque se reaplique la migración.

| Consulta en la web | Ruta GET bajo `/api/platform/` | Qué se ve |
|---|---|---|
| Horarios | `scheduled-jobs` | Trabajos instalados, última ejecución, próximo turno y estado |
| Ficha | `scheduled-jobs/{id}` | Qué hace, a qué función pertenece y qué revisar |
| Historial | `scheduled-jobs/runs` | Diez corridas por página, por trabajo, número o atención |
| Qué está trabado | `stuck-work` | Totales y antigüedad por función, incluidos los pendientes que se detectan fuera de la cola |
| Detalle técnico | `stuck-work/technical` | Contratos, colas y escuchas de la copia consultada |

Son consultas sin confirmación. Inicio muestra el pendiente prioritario en **Para resolver**. No se pueden ejecutar, detener ni reprogramar trabajos desde el panel. Una función ausente de esta versión puede aportar mensajes a **Otros**. Nunca se entregan nombres de organizaciones, destinatarios ni cuerpos de mensajes.

La consulta contextual con el Asistente y la ayuda quedan en B7, cuando esté disponible el ícono. WhatsApp no admite el acceso de operador. Los reportes y MCP se revisan en B11. [Matriz de canales](../plans/trabajos-de-fondo/10-tareas-de-plataforma/spec-parte-canales.md).

## Carpetas

- `Api/Controllers/Platform/` y `Application/Services/Platform/` alojan las rutas y la política común de estado, orden y atención.
- `Infrastructure/Scheduling/` registra las corridas. `Infrastructure/Persistence/Readers/` y los lectores de cada módulo aportan las mediciones. Si una fuente falla, la consulta falla para evitar que parezca que está todo al día.
- En el front, `src/areas/platform/jobs/` muestra las dos vistas. Los grupos de Inicio se calculan por separado. El horario usa la zona de la cuenta.

## Lo verifica

`ScheduledJobRunTests`, `ScheduledJobClusterTests` y `PlatformOperatorJobsUpgradeTests` cubren la ejecución, las superposiciones y el reparto. `WorkFunctionCatalogTests`, `PlatformScheduledJobTests`, `StuckWorkFunctionTests`, `PlatformStuckWorkTests` y `RouteIsolationMatrixTests` comprueban catálogo, lecturas y permisos. En el front, `JobsPage.test.tsx` y `StuckWorkPage.test.tsx` ejercitan los recorridos.

---
title: "Trabajos de Plataforma"
sidebarTitle: "Trabajos"
icon: "calendar-clock"
description: "Cuándo corrió cada tarea y qué pedidos siguen trabados."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/plataforma/trabajos) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Un operador puede averiguar cuándo se ejecutó una limpieza y qué función tiene pedidos demorados. [Manual](/manual/plataforma/trabajos) · [Catálogo y alta de otra área](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/trabajos-de-fondo/10-tareas-de-plataforma/spec-parte-catalogo.md) · [Contrato y datos](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/trabajos-de-fondo/10-tareas-de-plataforma/spec-parte-contrato.md).

## Operaciones y canales

Las cinco consultas requieren `access=platform` y el permiso vigente `platform.jobs.read`. Se autorizan en cada pedido, incluso al pasar de la lista a una ficha. El permiso se entregó por única vez a quienes leían Auditoría o administraban operadores. Una revocación posterior se respeta aunque se reaplique la migración.

| Consulta en la web | Ruta GET bajo `/api/platform/` | Qué se ve |
|---|---|---|
| Horarios | `scheduled-jobs` | Trabajos instalados, última ejecución, próximo turno y estado |
| Ficha | `scheduled-jobs/{id}` | Qué hace, a qué función pertenece y qué revisar |
| Historial | `scheduled-jobs/runs` | Diez ejecuciones por página, por trabajo, número o atención |
| Qué está trabado | `stuck-work` | Totales y antigüedad por función, incluidos los pendientes que se detectan fuera de la cola |
| Detalle técnico | `stuck-work/technical` | Contratos, colas y escuchas de la copia consultada |

Son consultas sin confirmación. Inicio muestra el pendiente prioritario en **Para resolver**. No se pueden ejecutar, detener ni reprogramar trabajos desde el panel. Una función ausente de esta versión puede aportar mensajes a **Otros**. Nunca se entregan nombres de organizaciones, destinatarios ni cuerpos de mensajes.

El Asistente de Plataforma consulta los mismos servicios desde Inicio o el ícono. Usa `platform_jobs` para los horarios, `platform_job` para la ficha y sus diez ejecuciones más recientes, `platform_stuck_work` para las funciones y `platform_queues` para las colas. La ayuda `platform.jobs` y cada pantalla exigen el mismo permiso. Con la ficha abierta vuelve a leer el trabajo elegido por su identificador. La revocación impide consultar y entregar. WhatsApp y MCP todavía no admiten operadores. El reporte de ejecuciones queda en B11. [Matriz de canales](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/trabajos-de-fondo/10-tareas-de-plataforma/spec-parte-canales.md).

## Alcance de los resultados

- La ficha distingue las fallas de las ejecuciones parciales de los últimos 30 días. El motivo de la demora corresponde al turno actual, aunque la ejecución anterior haya terminado bien.
- En **Qué está trabado**, los pedidos que llevan más de 30 días trabados se cuentan al pie. No se suman a las filas actuales.
- **Correos y mensajes** cuenta también los envíos cerrados por una falla del servicio en las últimas 24 horas. Quedan afuera los rechazos por el destinatario y los correos que no se sabe si llegaron.
- Las preguntas en Plataforma se hacen por escrito. Las preguntas por voz quedan para la Base de IA.

## Carpetas

- `Api/Controllers/Platform/` y `Application/Services/Platform/` alojan las rutas y la política común de estado, orden y atención.
- `Infrastructure/Scheduling/` registra las ejecuciones. `Infrastructure/Persistence/Readers/` y los lectores de cada módulo aportan las mediciones. Si una fuente falla, la consulta falla para evitar que parezca que está todo al día.
- En el front, `src/areas/platform/jobs/` muestra las dos vistas. Los grupos de Inicio se calculan por separado. El horario usa la zona de la cuenta.

## Lo verifica

`ScheduledJobRunTests`, `ScheduledJobClusterTests` y `PlatformOperatorJobsUpgradeTests` cubren la ejecución, las superposiciones y el reparto. `WorkFunctionCatalogTests`, `PlatformScheduledJobTests`, `WorkSummaryBuilderTests`, `StuckWorkFunctionTests`, `PlatformStuckWorkTests` y `RouteIsolationMatrixTests` comprueban catálogo, lecturas y permisos. `CapabilityDeclarationTests` valida pantallas, rutas y canales. La batería de `TestFeatures/ChannelQuestions/jobs/` comprueba las preguntas de consulta, el contexto y la pérdida del permiso entre lectura y respuesta. `McpHelpTests` controla que una credencial de organización no vea la ayuda ni las consultas de Plataforma. En el front, `JobsPage.test.tsx` y `StuckWorkPage.test.tsx` ejercitan los recorridos.

---

*Revisado el 28/12/2026.*

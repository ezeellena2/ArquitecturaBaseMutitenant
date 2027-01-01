---
name: arquitectura-ia
description: Audita en modo solo lectura qué áreas y etapas cumplen la arquitectura integral de IA, reportes semánticos y servidor MCP (ADR 0068 y ADR 0074), qué ABMs, datasets, capacidades MCP o documentos faltan y qué recordar antes de planificar o cerrar una etapa. Usala cuando pidan revisar la cobertura de IA/MCP, antes de planificar o cerrar una etapa, o para recordar pendientes de arquitectura de IA.
---

# /arquitectura-ia [etapa o área opcional]

Guardián de **solo lectura** (no modifica archivos ni corre procesos pesados) para que ninguna etapa ni área se olvide de implementar ni documentar los tres pilares de [`ADR 0074`](../../../docs/decisions/0074-ia-integral-reportes-y-mcp.md) y [`ADR 0068`](../../../docs/decisions/0068-acciones-del-asistente.md).

**[Ciclo de vida](../../../docs/rules/ciclo-de-vida.md).** Revisá también fuentes indirectas. Acotá rango, costo y filas por organización y empresa en cada canal. Verificá frescura, revocación y límites idénticos en consultas actuales, históricas y agregados.

## Cuándo usarla

- Al arrancar `/plan-etapa` de cualquier etapa desde la `E14` en adelante.
- Antes de dar por listo el alcance de una etapa nueva o de un área nueva (`docs/guides/agregar-un-area.md`).
- Cuando el usuario pregunte qué falta del Asistente, de los reportes a pedido o de los conectores MCP, o pida controlar que las decisiones y ADRs no hayan quedado colgadas sin implementar ni documentar.

## Qué revisar (paso a paso, solo leyendo el código real y los docs)

**Control de extensibilidad por cambio.** Aplicá la [regla de la matriz](../../../docs/guides/nuevo-desarrollo.md#matriz-por-operación) a cada operación de negocio agregada o modificada. Seguí la API hasta su servicio, el registro versionado en el catálogo, la oferta en Inicio y WhatsApp y el listado y la ejecución MCP. Para cada exclusión pedí motivo y prueba negativa. Marcá como brecha una rama, prompt o despachador especial en el motor por cliente, herramienta o servidor compatible. Distinguí un adaptador nuevo por protocolo de una condición de negocio en el Asistente. Revisá evidencia de una capacidad de prueba con nombre y esquema distintos, permisos vigentes y revocados y motor intacto. Si solo hay plan, asentá el caso de aceptación pendiente. Los tests de declaraciones e inventario por sí solos no acreditan este comportamiento.

1. **Leer el marco vigente:**
   - [`docs/decisions/0068-acciones-del-asistente.md`](../../../docs/decisions/0068-acciones-del-asistente.md) y [`docs/decisions/0074-ia-integral-reportes-y-mcp.md`](../../../docs/decisions/0074-ia-integral-reportes-y-mcp.md);
   - [`docs/plans/plan-de-desarrollo.md`](../../../docs/plans/plan-de-desarrollo.md) (estado real de las etapas y filas de IA/reportes/MCP).

2. **Cruzar la [matriz por operación](../../../docs/guides/nuevo-desarrollo.md#matriz-por-operación) de cada módulo con el código real.** Al planificar, señalá las filas sin tarea, prueba o exclusión fundada. Al cerrar, compará en ambos sentidos rutas, pantallas, acciones, lecturas, datasets y herramientas publicadas con la ficha funcional. Incluí descubrimiento y ejecución tras revocar permisos o apagar el módulo. Un «terminado» se comprueba contra el código.
   - **Pilar 1 · ABMs en el Asistente (`IAssistantActionSource`):**
     - Listar todos los controllers de `src/ArquitecturaBaseMultitenant.Api/Controllers/` y `src/ArquitecturaBaseMultitenant.Api/Modules/*/Controllers/` que tienen operaciones `POST`, `PUT`, `PATCH` o `DELETE` de negocio (excluyendo auth/webhooks/técnicos).
     - Cruzarlos contra todas las implementaciones de `IAssistantActionSource` en `src/` y sus adaptadores en el front (`../ArquitecturaBaseMutitenantFront/src/`).
     - Marcar qué altas, ediciones, bajas («Dar de baja» / «Reactivar») o eliminaciones todavía no tienen acción declarada.
   - **Pilar 2 · Consultas de negocio y reportes a pedido (`IAssistantTool` + `IReportDatasetSource`):**
     - Listar las capacidades de lectura de `IReadCapabilitySource`, las herramientas de `Modules/Assistant/` y las fuentes `IReportDatasetSource` registradas. Verificar cuáles descubre `McpCapabilityCatalog` con credenciales distintas. Una lectura interna no implica autorización externa.
     - Verificar que toda entidad operativa consultable por la organización tenga lectura puntual y, cuando corresponda a listados/métricas cruzables, su dataset semántico con dimensiones/métricas cerradas, `FORCE RLS`, permiso vivo y moneda explícita en `Money`.
   - **Pilar 3 · Servidor MCP e Integraciones externas (catálogo neutral y credenciales por organización):**
     - Verificar `Api/Modules/Integrations/Mcp/`, las credenciales `ITenantOwned` con ADR 0061, la cuota `integrationCall`, la idempotencia y la auditoría por credencial. Usar `CapabilityCoverageTests` para cruzar las escrituras Business con los `IMcpActionWriter` y su lista cerrada de pendientes. Usar `McpDocumentationTests` para cruzar la ficha `docs/features/mcp.md` con las lecturas, reportes, acciones y feedback del catálogo.

3. **Cruzar documentación viva y trazabilidad (anti-olvido):**
   - Cada área tocada debe tener actualizada su ficha en `docs/features/<área>.md` (secciones `Carpetas` y `Lo verifica`), sin enlaces rotos ni documentos huérfanos.
   - Toda ADR nueva en `docs/decisions/` debe tener su fila en `docs/decisions/README.md`, su referencia en la hoja de ruta (`docs/plans/plan-de-desarrollo.md`) si deja trabajo por hacer, y su ticket en Jira (`KAN-4` o `KAN-7`, respetando `.agents/skills/ticket/estandar.md`). Los tickets troncales vigentes de la `ADR 0074` son `KAN-334` (ABMs E5–E13), `KAN-335` (motor de reportes semánticos) y `KAN-341` (servidor MCP, credenciales por organización y `CapabilityCoverageTests`).

4. **Devolver una tabla corta y accionable en español llano:**
   - **Cubierto hoy en código** (con archivo real comprobado).
   - **Falta en la etapa/área consultada** (separando Pilar 1 ABMs, Pilar 2 Reportes, Pilar 3 MCP y Documentación).
   - **Tickets/etapas dueños de lo pendiente** para que nada quede suelto.

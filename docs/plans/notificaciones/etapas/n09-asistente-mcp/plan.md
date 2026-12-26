# N9 · Asistente y servidor MCP

**Estado:** pendiente · escrito el 16/12/2026. Se rehace contra el código cuando le toque · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [N9 · Asistente y servidor MCP](spec.md)

**Resultado exigido.** Lectura, propuesta y ejecución autorizada por credencial con mandato vigente, mismo efecto aunque cambie la clave externa.

## Contrato

### K0 · Lo que dejaron las etapas anteriores

Contrastar la spec con `main` y con lo que espera de verdad. Lo que cambió va a «Cambios al contrato».

N8 y KAN-341.

### K1 · Espera K0

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessAutomationAccessController.cs` | 7 · `automations.read`, `automations.approve`, `automations.execute` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Modules/Integrations/Mcp/` | 1 · `integrationCall` | Mantener el borde MCP actual sin ruta paralela. |

Formar `AutomationAccessContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. **Lista actualizada y llamada directa denegada.**

#### Contrato y casos dirigidos

B1 y B2 fijan el conjunto cerrado de operaciones, el detalle del mandato y su revocación. B3–B6 verifican el actor y la reserva al entrar, reintentar y consultar. F2 presenta los dos modos de la 46 y F3 no acepta destinatarios en el pedido de ejecución.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-09A · Operaciones delegadas](spec.md#aceptación-de-contrato) | B1–B6, B8, F1–F3 |
| [AV-09B · Recurso creado y lectura segura](spec.md#aceptación-de-contrato) | B2, B7–B9, F2 |
| [AV-09C · Creación real en cada canal](spec.md#aceptación-de-contrato) | B4–B5, B8–B10, F1–F3 |

### Límites físicos de esta entrega

El catálogo de Integraciones permanece neutral. El módulo dueño aporta la acción y el writer. La tarjeta del chat pertenece al Asistente y el editor se resuelve por registro, nunca por importación directa entre módulos.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| B1 | K1 | `Domain/Automations/ExecutionMandate.cs` · Fijar identidad, alcance, vigencia, revisión, máximo y revocación. Separar solicitud y efecto causal | `Domain/Authorization/Role.cs` · `AutomationAccessExecutionMandateTests.cs` → Permiso superior de la credencial nunca amplía el mandato |
| B2 | B1 | `Application/Modules/Automations/Services/ExecutionMandateService.cs` · Emitir desde autorización humana sellada, revalidar al revocar y registrar motivo | `Application/Services/Capabilities/CapabilityInvoker.cs` · `AutomationAccessExecutionMandateServiceTests.cs` → Credencial vencida antes de emisión deja rechazo sin información privada |
| B3 | B2 | `Application/Modules/Automations/Services/AutomationExecutionService.cs` · Resolver hecho en origen, autorización, cuota, unicidad y efecto. Sin cuerpo ni destinatarios del modelo | `Application/Services/Capabilities/CapabilityInvoker.cs` · `AutomationAccessAutomationExecutionServiceTests.cs` → Replay con otra clave produce el mismo recibo autorizado |
| B4 | B3 | `Application/Services/Capabilities/CapabilityInvoker.cs` · Verificar separación de lectura y guardado sin introducir dependencias a módulos. Registrar invocación y tiempo con metadatos mínimos | `Application/Services/Capabilities/CapabilityInvoker.cs` · `AutomationAccessCapabilityInvokerTests.cs` → La lectura no escribe aunque la herramienta reciba parámetros inesperados |
| B5 | B4 | `Api/Modules/Automations/AutomationExecutionMcpWriter.cs` · Enlazar operación con binding de Integraciones por puerto permitido y validación contra catálogo. Evitar referencias entre módulos | `Application/Services/Capabilities/CapabilityInvoker.cs` · `AutomationAccessAutomationExecutionMcpWriterTests.cs` → Reanudar consulta tras revocación deniega el resultado antes de devolver replay |
| B6 | B5 | `Application/Modules/Automations/Services/AutomationExecutionReadSource.cs` · Declarar respuesta operativa y reporte agregado. Actualizar inventario MCP y casos de documentación en la etapa | `Application/Services/Capabilities/CapabilityInvoker.cs` · `AutomationAccessAutomationExecutionReadSourceTests.cs` → Reporte omitiendo empresa mantiene el universo permitido |
| B7 | B6 | `Infrastructure/Modules/Automations/Persistence/Configurations/AutomationAccessConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `AutomationAccessMigrationTests.cs` → Lista actualizada y llamada directa denegada |
| B8 | B7 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/AutomationAccessIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `AutomationAccessIsolationTests.cs` → Solo una reserva y la otra queda limitada |
| B9 | B8 | `Application/Modules/Automations/Services/AutomationAccessReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `AutomationAccessCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |
| B10 | B9 | `Application/Modules/Automations/Services/NoticeDraftActionSource.cs` · Resolver propuestas tipadas por canal en el servicio ordinario. Incluir confirmación, relectura y prueba de cobertura de alta en Asistente, WhatsApp y MCP personal | `RoleActionSource.cs` · `AssistedNoticeDraftTests.cs` → Confirmación repetida, referencia sustituida, permiso revocado y portal sin certificación directa |

## Front

Referencia real para estructura y estados en `src/shared/assistant-actions/AssistantProposalDialog.tsx`.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| F1 | K1 | `NT-Asistente` · `V3D-Asistente` → `src/modules/assistant/components/AutomationProposal.tsx` | `AutomationProposal.test.tsx` · Reutilizar AssistantActionCard. Resolver ambigüedad, confirmar el alta y releer el borrador inactivo. En móvil volver al chat al cancelar. Distinguir alta directa en WhatsApp de prueba reforzada. Una identidad vencida bloquea el guardado. |
| F2 | F1 | `NT-Integraciones` · `V3D-Mandato` → `src/modules/automations/pages/ExecutionMandatesPage.tsx` | `ExecutionMandatesPage.test.tsx` · En móvil mostrar límites antes de confirmar. Una credencial revocada aparece inactiva. No mostrar claves ni permitir que una integración apruebe su mandato. |
| F3 | F2 | `NT-Ejecucion` · `V3D-Ejecucion` → `src/modules/automations/pages/ExecutionRequestsPage.tsx` | `ExecutionRequestsPage.test.tsx` · En teléfono repetir una solicitud perdida devuelve el mismo recibo. Sin mandato o revisión válida no se ofrecen destinatarios alternativos. |

## IA, reportes y MCP de la etapa

- `executions.create@1` → `POST /api/organization/automations/executions`

Usar `Application/Modules/Automations/Services/AutomationAccessActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`.

## Verificación de la etapa n9-asistente-mcp

Inspeccionar web, WhatsApp del Asistente y MCP propio. Ejecutar con mandato acotado, intentar un destinatario extra, revocar la credencial durante replay y verificar que el historial no entregue datos ajenos.

`scripts/galeria-etapa-n9.mjs` contrasta `NT-Asistente`, `NT-Integraciones`, `NT-Ejecucion` y variantes móviles como antecedentes. La referencia visual definitiva es `V3D-Asistente`, `V3D-Mandato`, `V3D-Ejecucion` con sus pares `M-` en las cuatro marcas.

## Relación con otras etapas

- **Espera de verdad:** [N4](../n04-politicas/plan.md), por la regla aprobada. **Queda en dejar que un sistema externo dispare una regla:** sus lecturas, borradores y ayuda salen con cada etapa ([canales](../../spec-parte-canales.md)).
- **Deja:** Lectura, propuesta y ejecución autorizada por credencial con mandato vigente, mismo efecto aunque cambie la clave externa.

## Cambios al contrato

Vacía.

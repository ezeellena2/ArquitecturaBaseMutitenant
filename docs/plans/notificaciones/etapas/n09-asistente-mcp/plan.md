# N9 · Asistente y servidor MCP

_Fecha de origen · 2026-12-15_

**Estado:** pendiente · [V3D aprobada · 45–47](../../diseno/n7-n9.md) · [Programa](../../plan-maestro.md) · [Criterios de corrección](../../trazabilidad.md)

**Spec:** [Spec de n9 asistente mcp](spec.md)

**Resultado exigido.** Lectura, propuesta y ejecución autorizada por credencial con mandato vigente, mismo efecto aunque cambie la clave externa.

**Escenario de entrega.** La misma ejecución puede consultarse en la app y solicitarse desde un sistema externo con la autoridad correspondiente. Lista actualizada y llamada directa denegada.

## Forma de trabajo

[Conductor](../../../../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `Application/Services/Capabilities/CapabilityInvoker.cs`
- `Api/Modules/Integrations/Mcp/Writers/RoleMcpWriter.cs`
- `tests/ArquitecturaBaseMultitenant.ArchitectureTests/AssistantActionDeclarationTests.cs`
- `tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverageTests.cs`
- `tests/ArquitecturaBaseMultitenant.ArchitectureTests/McpDocumentationTests.cs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

N8 y KAN-341. Inventariar por etapa las capacidades, acciones, reports, excepciones humanas y contratos vigentes. Confirmar el actor de integración y las restricciones de ADR 0064, 0068 y 0074.

- Contrastar el caso «La misma ejecución puede consultarse en la app y solicitarse desde un sistema externo con la autoridad correspondiente.» con las fuentes, los [datos y la conducta](spec.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Cotejar con el [pedido de Diseño](../../diseno/general.md) los 3 elementos de esta tanda y sus pares en teléfono. Comprobar el tablero aprobado, estado alternativo y regreso desde cada enlace. Solo se programa la pantalla aprobada.
- **Riesgo a resolver.** La IA nunca guarda desde CapabilityReadOnlyScope. En app se revisa en el formulario ordinario. Una automatización autónoma se ejecuta en servicio de aplicación fuera de la lectura con el mandato previo. La clave de credencial no suplanta una identidad humana.

### K1 · Espera K0 (R) · pendiente

Publicar las **8 operaciones** del [contrato de la spec](spec.md#contrato). La [base común](../../contratos.md) fija tipos, cuotas, privacidad, headers y errores. La siguiente tabla separa las familias de controllers. Dividir cada familia por recurso cuando cambie el permiso o la capacidad.

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessAutomationAccessController.cs` | 7 · `automations.read`, `automations.approve`, `automations.execute` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Modules/Integrations/Mcp/` | 1 · `integrationCall` | Mantener el borde MCP actual sin ruta paralela. |

Los contratos van en la carpeta hermana `Contracts` del dueño, por recurso y verbo. Formar `AutomationAccessContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. Comparar con `Api/Controllers/Account/NotificationsController.cs` y `Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs`. Generar OpenAPI y ejecutar `npm run contracts` en el front. La primera prueba de aceptación debe distinguir este resultado concreto. **Lista actualizada y llamada directa denegada.**

#### Contrato y casos dirigidos

B1 y B2 fijan el conjunto cerrado de operaciones, el detalle del mandato y su revocación. B3–B6 verifican el actor y la reserva al entrar, reintentar y consultar. F2 presenta los dos modos de la 46 y F3 no acepta destinatarios en el pedido de ejecución.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-09A · Operaciones delegadas](spec.md#aceptación-de-contrato) | B1–B6, B8, F1–F3 |
| [AV-09B · Recurso creado y lectura segura](spec.md#aceptación-de-contrato) | B2, B7–B9, F2 |
| [AV-09C · Creación real en cada canal](spec.md#aceptación-de-contrato) | B4–B5, B8–B10, F1–F3 |

> Contrato N9. Incluí AV-09A, AV-09B, AV-09C en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/notificaciones/etapas/n09-asistente-mcp/plan.md. Completá K0 y K1. Comprobá en particular «Credencial de Delta ve una herramienta». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

### Límites físicos de esta entrega

El catálogo de Integraciones permanece neutral. El módulo dueño aporta la acción y el writer. La tarjeta del chat pertenece al Asistente y el editor se resuelve por registro, nunca por importación directa entre módulos.

**Alcance del 20/12 · AV-09C.** B4–B5, B8–B10, F1–F3 cubren el caso de la spec en contrato, implementación y prueba dirigida. Completar en cada entrada habilitada el recorrido de ayuda, sugerencia, ajuste, confirmación explícita, alta y relectura. Separar creación de borrador, aprobación y ejecución. La evidencia pertenece a la cuenta, acceso, canal, versión y propuesta de uso único. Aplicar la [matriz por canal](../../creacion-asistida.md#matriz-de-operación-y-canal) y verificar el [transporte](../../entrega-programada.md) con el productor de esta fase.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `Domain/Automations/ExecutionMandate.cs` · Fijar identidad, alcance, vigencia, revisión, máximo y revocación. Separar solicitud y efecto causal | `Domain/Authorization/Role.cs` · `AutomationAccessExecutionMandateTests.cs` → Permiso superior de la credencial nunca amplía el mandato |
| Pendiente · B2 (R) | B1 | `Application/Modules/Automations/Services/ExecutionMandateService.cs` · Emitir desde autorización humana sellada, revalidar al revocar y registrar motivo | `Application/Services/Capabilities/CapabilityInvoker.cs` · `AutomationAccessExecutionMandateServiceTests.cs` → Credencial vencida antes de emisión deja rechazo sin información privada |
| Pendiente · B3 (R) | B2 | `Application/Modules/Automations/Services/AutomationExecutionService.cs` · Resolver hecho en origen, autorización, cuota, unicidad y efecto. Sin cuerpo ni destinatarios del modelo | `Application/Services/Capabilities/CapabilityInvoker.cs` · `AutomationAccessAutomationExecutionServiceTests.cs` → Replay con otra clave produce el mismo recibo autorizado |
| Pendiente · B4 (R) | B3 | `Application/Services/Capabilities/CapabilityInvoker.cs` · Verificar separación de lectura y guardado sin introducir dependencias a módulos. Registrar invocación y tiempo con metadatos mínimos | `Application/Services/Capabilities/CapabilityInvoker.cs` · `AutomationAccessCapabilityInvokerTests.cs` → La lectura no escribe aunque la herramienta reciba parámetros inesperados |
| Pendiente · B5 (R) | B4 | `Api/Modules/Automations/AutomationExecutionMcpWriter.cs` · Enlazar operación con binding de Integraciones por puerto permitido y validación contra catálogo. Evitar referencias entre módulos | `Application/Services/Capabilities/CapabilityInvoker.cs` · `AutomationAccessAutomationExecutionMcpWriterTests.cs` → Reanudar consulta tras revocación deniega el resultado antes de devolver replay |
| Pendiente · B6 (R) | B5 | `Application/Modules/Automations/Services/AutomationExecutionReadSource.cs` · Declarar respuesta operativa y reporte agregado. Actualizar inventario MCP y casos de documentación en la etapa | `Application/Services/Capabilities/CapabilityInvoker.cs` · `AutomationAccessAutomationExecutionReadSourceTests.cs` → Reporte omitiendo empresa mantiene el universo permitido |
| Pendiente · B7 (R) | B6 | `Infrastructure/Modules/Automations/Persistence/Configurations/AutomationAccessConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `AutomationAccessMigrationTests.cs` → Lista actualizada y llamada directa denegada |
| Pendiente · B8 (R) | B7 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/AutomationAccessIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `AutomationAccessIsolationTests.cs` → Solo una reserva y la otra queda limitada |
| Pendiente · B9 (R) | B8 | `Application/Modules/Automations/Services/AutomationAccessReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `AutomationAccessCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |
| Pendiente · B10 (R) | B9 | `Application/Modules/Automations/Services/NoticeDraftActionSource.cs` · Resolver propuestas tipadas por canal en el servicio ordinario. Incluir confirmación, relectura y prueba de cobertura de alta en Asistente, WhatsApp y MCP personal | `RoleActionSource.cs` · `AssistedNoticeDraftTests.cs` → Confirmación repetida, referencia sustituida, permiso revocado y portal sin certificación directa |

**Datos bajo control de la migración.** `AutomationExecutionMandates`, `AutomationExecutionRequests`, `AutomationMandateUsage`. La primera tarea que use una tabla introduce su mapeo y lector mínimo en la misma unidad compilable. La tarea de persistencia integra las configuraciones, revisa el inventario de tablas, ejecuta la migración y compara el snapshot. Registrar sujetos en la exportación y el cierre y comprobar la purga también en organizaciones suspendidas.

**Trabajo con carga.** Descubrimiento por catálogo y permisos agrupados, filtros y límites del servidor, cuota integrationCall y sin esperar proveedores dentro del scope de lectura.

**Paso entre versiones.** Publicar primero lectura, después guardado de borradores y por último ejecución por mandato. Inicializar sin mandatos. Retirar descubrimiento y bloquear invocación directa al revocar, sin eliminar evidencia durable ni fingir el resultado del proveedor.

> Back N9. Seguí docs/plans/notificaciones/etapas/n09-asistente-mcp/plan.md con el contrato cerrado. Ejecutá B1 a B10 en orden. Hacé fallar el caso «Repetir con otra clave y luego alterar el cuerpo», implementá y comprobá «Un efecto y rechazo del intento de cambio». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

**AV-09C · F1–F3.** Aplicar los [cambios de Diseño](../../diseno/general.md#creación-asistida) y la [prueba de la spec](spec.md#aceptación-de-contrato) en las tareas indicadas. Aplicar [NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) en los pares indicados en [Pantallas](spec.md#pantallas) y conservar la base en lo demás.

Referencia real para estructura y estados en `src/shared/assistant-actions/AssistantProposalDialog.tsx`. El detalle funcional de cada fila está en [Pantallas](spec.md#pantallas). Usar la estructura del propietario, clientes en `api/`, códigos en `errors.ts`, textos es/en y carga diferida de páginas. Compartir en `shared/` únicamente presentación y contratos neutrales.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| Pendiente · F1 (R) | K1 | `NT-Asistente` · `V3D-Asistente` → `src/modules/assistant/components/AutomationProposal.tsx` | `AutomationProposal.test.tsx` · Reutilizar AssistantActionCard. Resolver ambigüedad, confirmar el alta y releer el borrador inactivo. En móvil volver al chat al cancelar. Distinguir alta directa en WhatsApp de prueba reforzada. Una identidad vencida bloquea el guardado. |
| Pendiente · F2 (R) | F1 | `NT-Integraciones` · `V3D-Mandato` → `src/modules/automations/pages/ExecutionMandatesPage.tsx` | `ExecutionMandatesPage.test.tsx` · En móvil mostrar límites antes de confirmar. Una credencial revocada aparece inactiva. No mostrar claves ni permitir que una integración apruebe su mandato. |
| Pendiente · F3 (R) | F2 | `NT-Ejecucion` · `V3D-Ejecucion` → `src/modules/automations/pages/ExecutionRequestsPage.tsx` | `ExecutionRequestsPage.test.tsx` · En teléfono repetir una solicitud perdida devuelve el mismo recibo. Sin mandato o revisión válida no se ofrecen destinatarios alternativos. |

Al completar el primer componente de cada acceso, enlazar la ruta del dueño, consulta, permisos, retorno y caché. Las escenas compartidas se montan en los contenedores de `src/areas/personal/notifications/pages/` y `src/areas/business/notifications/pages/` según su acceso, con pruebas por separado. No cargar páginas de módulos desde layouts. El adaptador de acción se incorpora con su formulario, siguiendo `src/areas/business/roles/assistantActions.ts`.

> Front N9. Tomá docs/plans/notificaciones/etapas/n09-asistente-mcp/plan.md. Con K1 cerrado, resolvé F1 a F3 con los estados descritos en la spec. Mostrá cómo se verifica «Inspeccionar web, WhatsApp del Asistente y MCP propio. Ejecutar con mandato acotado, intentar un destinatario extra, revocar la credencial durante replay y verificar que el historial no entregue datos ajenos.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

NT-Ejecucion declara executions.create por la ruta ordinaria y binding durable. org_automation_execution y dataset automation_execution_totals por origen, estado y período. El servidor separa tools/list, descubrimiento y tools/call. Ejemplos en la ficha de MCP sin exponer credenciales. Revocar, aprobar y ampliar mandato son exclusivamente humanos.

Guardados que se prueban con una propuesta tipada por acceso y recurso, cada uno con su versión separada.

- `executions.create@1` → `POST /api/organization/automations/executions`

Usar `Application/Modules/Automations/Services/AutomationAccessActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`. Implementar los writers dentro de `Api/Modules/Automations/` por recurso, con `Api/Modules/Forms/FormCatalogMcpWriter.cs` de referencia. Comparar el digest del pedido y reautorizar al reanudar.

Comparar lecturas con `RoleReadSource.cs` y datasets con `FormCatalogDatasetSource.cs`. Declarar filtros en la consulta base, dimensiones y medidas tipadas. Revisar `McpDocumentationTests`, `AssistantActionDeclarationTests` y `CapabilityCoverageTests`. Las rutas H de la spec llevan razón humana y exclusión comprobada sin elevar el máximo histórico.

## Revisión y cierre

**Matriz de delegación.** La IA nunca guarda desde CapabilityReadOnlyScope. En app se revisa en el formulario ordinario. Una automatización autónoma se ejecuta en servicio de aplicación fuera de la lectura con el mandato previo. La clave de credencial no suplanta una identidad humana. Cruzar con el [backlog](../../../../backlog.md) y las [reglas de verificación](../../verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, integraciones, Asistente y MCP, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n9-asistente-mcp

Cruzar AV-09A, AV-09B, AV-09C con los resultados de los dos carriles y el [criterio común de aceptación](../../verificacion.md#aceptación-por-etapa). En la copia del corte, reproducir el recorrido de usuario y la pérdida de autoridad o el fallo indicado en la spec. Verificar efectos persistidos y efectos ausentes.

Inspeccionar web, WhatsApp del Asistente y MCP propio. Ejecutar con mandato acotado, intentar un destinatario extra, revocar la credencial durante replay y verificar que el historial no entregue datos ajenos.

Consultar con credencial de Delta y revocarla entre listado y llamada. Repetir solicitud tras perder respuesta. Cambiar el público por argumento extra y rechazar. Validar el reporte sin dimensión empresarial explícita y AV-09C por canal habilitado. En K0 comprobar P1/P4/P5 y la enmienda de ADR 0068 antes del alta directa en WhatsApp interno. Probar borrador inactivo único tras confirmación, rechazo ante ambigüedad o reenvío y relectura desde Asistente, WhatsApp y MCP personal autorizado. Conservar el enlace al portal mientras falte habilitación y dejar el canal pendiente, sin acreditar acceso directo ni suplirlo con credenciales técnicas.

En el front, `scripts/test-e2e-real-n9.mjs` recorre los casos de [Cómo se cierra](spec.md#cómo-se-cierra). `scripts/recorrido-usuario-n9.mjs` y `docs/design/recorridos/n9-asistente-mcp.json` conservan identidad inicial, regreso y resultado. `scripts/galeria-etapa-n9.mjs` contrasta `NT-Asistente`, `NT-Integraciones`, `NT-Ejecucion` y variantes móviles como antecedentes. La referencia visual definitiva es `V3D-Asistente`, `V3D-Mandato`, `V3D-Ejecucion` con sus pares `M-` en las cuatro marcas. Cubrir 1440, 390 y 320, con control del quiebre a 768. Verificar contrato y E2E una vez en la copia del corte. Proveedores reales solo con autorización explícita.

## Relación con otras etapas

- **Usa de las anteriores.** [N8](../n08-secuencias/plan.md) · Orígenes registrados, calendario, secuencia finita, seguimiento por objeto y variante de empresa con autoridad declarada.
- **Deja para las siguientes.** Lectura, propuesta y ejecución autorizada por credencial con mandato vigente, mismo efecto aunque cambie la clave externa. Consumidores directos [N10](../n10-fuentes-externas/plan.md), [N12](../n12-operacion/plan.md).

## Cambios al contrato

## Para decidir

Producto cerrado según [NOT-048–054 y D1–D7](../../plan-maestro.md#decisiones-y-alcance). Las [ampliaciones visuales](../../diseno/general.md#ampliaciones-del-20-de-diciembre) conservan su propia validación. La validación visual pertenece al lienzo de esta tanda.

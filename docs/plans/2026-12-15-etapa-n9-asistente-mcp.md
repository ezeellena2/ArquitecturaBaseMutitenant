# N9 · Asistente y servidor MCP

**Estado:** pendiente · [Spec](formularios/n9-asistente-mcp.md) · [Orden de desarrollo](2026-12-15-notificaciones.md)

## Forma de trabajo

[Modo rápido](../guides/conducir-una-etapa.md). Programar contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos dirigidos, última revisión y cierre dejan **Código listo**. Luego `verificar-etapa.js` sobre el corte mientras se desarrolla la siguiente. Sin puerta adicional. Cada fila sigue la [matriz de pruebas](2026-12-15-notificaciones-verificacion.md). (R) señala revisión adversarial.

## Contrato

- [ ] **K0 · Lo que dejó la etapa anterior.** N8 y KAN-341. Inventariar por etapa las capacidades, acciones, reports, excepciones humanas y contratos vigentes. Confirmar el actor de integración y las restricciones de ADR 0064, 0068 y 0074. Confrontar `Application/Services/Capabilities/CapabilityInvoker.cs` y `src/shared/assistant-actions/AssistantProposalDialog.tsx` con los [tableros solicitados](2026-12-15-notificaciones-diseno.md). Confirmar la aprobación de NT-Asistente, NT-Integraciones, NT-Ejecucion y sus variantes antes de programar.
- [ ] **K1 (R).** Publicar los [verbos, cuerpos, errores y permisos](formularios/n9-asistente-mcp.md#contrato) según [contrato común](2026-12-15-notificaciones-contratos.md) en `Api/Modules/Notifications/Contracts/NotificationExecutionContracts.cs` y `Api/Modules/Notifications/Controllers/NotificationExecutionController.cs`. Separar controllers por acceso y capacidad. Modelo de borde en `Api/Controllers/Account/NotificationsController.cs`. Probar `NotificationExecutionContractTests.cs`, OpenAPI y `npm run contracts` en el front. Ejemplos de éxito y error disponibles para ambos carriles.

> Contrato N9. Leé docs/plans/2026-12-15-etapa-n9-asistente-mcp.md, la spec y las fichas. Comprobá K0 y anotá las diferencias. Cerrá K1 con ejemplos y contratos generados. Avisá qué operaciones y tipos pueden consumir ambos carriles.

## Back

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| B1 (R) | `Application/Modules/Notifications/Services/NotificationExecutionService.cs` y su interfaz. Modelo real en `Application/Services/Capabilities/CapabilityInvoker.cs`. Validar mandatos y referencias de hecho en el servicio ordinario. Resolver descubrimiento, invocación y repetición con credencial revocada. | `NotificationExecutionServiceTests.cs`. Probar la transición permitida, la denegada y la repetida. |
| B2 (R) | `Infrastructure/Modules/Notifications/Persistence/` y configuraciones de los [datos](formularios/n9-asistente-mcp.md#datos) por destino. Agregar migración, RLS, vigencia y cierre. Tomar `NotificationReadsMigrationTests.cs` y `LiveNoticesMultiCopyTests.cs` como referencias de integración. | `NotificationExecutionIsolationTests.cs` y `NotificationExecutionConcurrencyTests.cs` con dos copias y versiones. |
| B3 (R) | `Application/Resources/` y catálogo de permisos por acceso. Integrar acciones, lectores y cobertura de la sección IA. | `NotificationExecutionCapabilityTests.cs`. Revocar acceso entre descubrimiento y ejecución. |

**Carga en B1 y B2.** Descubrimiento por catálogo y permisos agrupados, filtros y límites del servidor, cuota integrationCall y sin esperar proveedores dentro del scope de lectura.

> Back N9. Usá docs/plans/2026-12-15-etapa-n9-asistente-mcp.md y el contrato cerrado. Completá B1–B3 por caso de uso, con los límites de la spec. Hacé primero el test que falla, el cambio mínimo, el test dirigido y el build. Actualizá las fichas afectadas.

## Front

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| F1 (R) | `src/modules/notifications/pages/NotificationExecutionPage.tsx` y páginas hermanas por tablero. Patrón actual en `src/shared/assistant-actions/AssistantProposalDialog.tsx`. Tarjeta de propuesta, explicación del alcance, vínculo de WhatsApp y consulta de ejecución en Integraciones. | `NotificationExecutionPage.test.tsx` con datos del recorrido, permisos y foco. |
| F2 (R) | Consultas tipadas, menú, acciones y traducciones del área. Integrar accesos existentes que llegan a esta pantalla. Usar `src/layouts/notifications/NotificationsPage.tsx` y `src/shared/api/liveNotices.test.ts` para cambios de contexto. | `NotificationExecutionAccess.test.tsx` con cambio de acceso, respuesta tardía, recurso perdido y versión anterior. |
| F3 | Preparar scripts y JSON de verificación al implementar las escenas. | Validar datos ficticios, estados y navegación sin ejecutar la pasada entera. |

> Front N9. Seguí docs/plans/2026-12-15-etapa-n9-asistente-mcp.md y el lienzo aprobado. Cerrá F1–F3 con el cliente generado, casos de error y recorrido. Corré test dirigido, tsc -b y lint de lo tocado. No habilites funciones de otra etapa.

## IA, reportes y MCP de la etapa

notificationexecutions.create@1 → POST R/executions en NT-Ejecucion con efecto declarado. org_notification_execution@1 y notification_execution_totals@1. Registrar fuente de guardado, writer, binding durable, docs y ejemplos. Las herramientas propias requieren exclusión de lectura humana tanto en descubrimiento como ejecución.

B3 y F2 contrastan con `/arquitectura-ia`, la [receta de acciones](../guides/agregar-una-accion-al-asistente.md) y la matriz común. Verificar lectura en `READ ONLY`, inventario de escrituras y denegación por permiso perdido.

## Revisión y cierre

Asistente e integraciones preparan propuestas y disparan reglas aprobadas dentro de su autorización. Revisar el escenario de carga y los riesgos de aislamiento y efectos con [backlog](../backlog.md). Actualizar `docs/features/notificaciones.md`, las fichas de origen y los `AGENTS.md` afectados. Pasar la verificación al backlog al retirar este plan. E10 tiene que haber resuelto los requisitos de almacenamiento y transporte antes del uso productivo.

## Verificación de la etapa N9

Consultar con credencial de Delta y revocarla entre listado y llamada. Repetir solicitud tras perder respuesta. Cambiar el público por argumento extra y rechazar. Validar propuesta en chat web, enlace de WhatsApp y reporte sin dimensión empresarial explícita.

En el front preparar `scripts/test-e2e-real-n9.mjs`, `scripts/recorrido-usuario-n9.mjs`, `docs/design/recorridos/n9-asistente-mcp.json` y `scripts/galeria-etapa-n9.mjs`. Cubrir NT-Asistente, NT-Integraciones, NT-Ejecucion, pares móviles, 1440, 390 y 320, con quiebre a 768. Aplicar [controles comunes](2026-12-15-notificaciones-verificacion.md), incluidos los permisos para proveedores reales.

## Relación con otras etapas

- **Usa de las anteriores.** [N8 · Catálogo de eventos, empresas y secuencias](2026-12-15-etapa-n8-secuencias.md) y los requisitos de K0.
- **Deja para las siguientes.** Asistente y servidor MCP como base para [N10 · MCP saliente y bases externas](2026-12-15-etapa-n10-fuentes-externas.md).

## Cambios al contrato

## Para decidir

La aprobación visual queda en Diseño. Ver [alcance de producto y decisiones](2026-12-15-notificaciones.md#decisiones-y-alcance).

# N4 · Políticas, plantillas y aprobaciones

**Estado:** pendiente · [Spec](formularios/n4-politicas.md) · [Orden de desarrollo](2026-12-15-notificaciones.md)

## Forma de trabajo

[Modo rápido](../guides/conducir-una-etapa.md). Programar contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos dirigidos, última revisión y cierre dejan **Código listo**. Luego `verificar-etapa.js` sobre el corte mientras se desarrolla la siguiente. Sin puerta adicional. Cada fila sigue la [matriz de pruebas](2026-12-15-notificaciones-verificacion.md). (R) señala revisión adversarial.

## Contrato

- [ ] **K0 · Lo que dejó la etapa anterior.** N3 y máximos de módulos activos. Confirmar prueba reciente de segundo factor en cada acceso y reglas comerciales de suspensión. Crear el flujo reforzado para Business cuando falte, antes de permitir activaciones. Confrontar `Application/Services/Platform/PlatformSettingsService.cs` y `src/areas/platform/settings/pages/PlatformSettingsPage.tsx` con los [tableros solicitados](2026-12-15-notificaciones-diseno.md). Confirmar la aprobación de Plat-NT-Politicas, NT-Politicas, NT-Plantillas, NT-Plantilla, NT-Aprobaciones y sus variantes antes de programar.
- [ ] **K1 (R).** Publicar los [verbos, cuerpos, errores y permisos](formularios/n4-politicas.md#contrato) según [contrato común](2026-12-15-notificaciones-contratos.md) en `Api/Modules/Notifications/Contracts/NotificationPolicyContracts.cs` y `Api/Modules/Notifications/Controllers/NotificationPolicyController.cs`. Separar controllers por acceso y capacidad. Modelo de borde en `Api/Controllers/Account/NotificationsController.cs`. Probar `NotificationPolicyContractTests.cs`, OpenAPI y `npm run contracts` en el front. Ejemplos de éxito y error disponibles para ambos carriles.

> Contrato N4. Leé docs/plans/2026-12-15-etapa-n4-politicas.md, la spec y las fichas. Comprobá K0 y anotá las diferencias. Cerrá K1 con ejemplos y contratos generados. Avisá qué operaciones y tipos pueden consumir ambos carriles.

## Back

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| B1 (R) | `Application/Modules/Notifications/Services/NotificationPolicyService.cs` y su interfaz. Modelo real en `Application/Services/Platform/PlatformSettingsService.cs`. Separar mínimos centrales, política local, revisión de plantilla y aprobación. Enlazar al mecanismo de prueba reciente de cada acceso. | `NotificationPolicyServiceTests.cs`. Probar la transición permitida, la denegada y la repetida. |
| B2 (R) | `Infrastructure/Modules/Notifications/Persistence/` y configuraciones de los [datos](formularios/n4-politicas.md#datos) por destino. Agregar migración, RLS, vigencia y cierre. Tomar `NotificationReadsMigrationTests.cs` y `LiveNoticesMultiCopyTests.cs` como referencias de integración. | `NotificationPolicyIsolationTests.cs` y `NotificationPolicyConcurrencyTests.cs` con dos copias y versiones. |
| B3 (R) | `Application/Resources/` y catálogo de permisos por acceso. Integrar acciones, lectores y cobertura de la sección IA. | `NotificationPolicyCapabilityTests.cs`. Revocar acceso entre descubrimiento y ejecución. |

**Carga en B1 y B2.** Resolver política efectiva por lote y generación. Indexar revisiones activas y no recalcular todas las organizaciones al editar un máximo.

> Back N4. Usá docs/plans/2026-12-15-etapa-n4-politicas.md y el contrato cerrado. Completá B1–B3 por caso de uso, con los límites de la spec. Hacé primero el test que falla, el cambio mínimo, el test dirigido y el build. Actualizá las fichas afectadas.

## Front

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| F1 (R) | `src/modules/notifications/pages/NotificationPoliciesPage.tsx` y páginas hermanas por tablero. Patrón actual en `src/areas/platform/settings/pages/PlatformSettingsPage.tsx`. Tabla de herencia, comparación de versiones, formulario bilingüe y bandeja de revisión con control de identidad. | `NotificationPoliciesPage.test.tsx` con datos del recorrido, permisos y foco. |
| F2 (R) | Consultas tipadas, menú, acciones y traducciones del área. Integrar accesos existentes que llegan a esta pantalla. Usar `src/layouts/notifications/NotificationsPage.tsx` y `src/shared/api/liveNotices.test.ts` para cambios de contexto. | `NotificationPolicyAccess.test.tsx` con cambio de acceso, respuesta tardía, recurso perdido y versión anterior. |
| F3 | Preparar scripts y JSON de verificación al implementar las escenas. | Validar datos ficticios, estados y navegación sin ejecutar la pasada entera. |

> Front N4. Seguí docs/plans/2026-12-15-etapa-n4-politicas.md y el lienzo aprobado. Cerrá F1–F3 con el cliente generado, casos de error y recorrido. Corré test dirigido, tsc -b y lint de lo tocado. No habilites funciones de otra etapa.

## IA, reportes y MCP de la etapa

notificationtemplates.create/edit/remove@1 y notificationpolicies.edit@1 en NT-Plantilla y NT-Politicas → rutas R. Lecturas org_notification_templates@1 y org_notification_policy@1. Reporte de revisiones por estado. Escritores solo de borrador. Cambiar mínimo, confirmar, devolver y aprobar son operaciones humanas. Plataforma permanece fuera del MCP Business.

B3 y F2 contrastan con `/arquitectura-ia`, la [receta de acciones](../guides/agregar-una-accion-al-asistente.md) y la matriz común. Verificar lectura en `READ ONLY`, inventario de escrituras y denegación por permiso perdido.

## Revisión y cierre

Dos modos elegibles dentro de mínimos de Plataforma. El cambio de alcance requiere una nueva decisión humana. Revisar el escenario de carga y los riesgos de aislamiento y efectos con [backlog](../backlog.md). Actualizar `docs/features/notificaciones.md`, las fichas de origen y los `AGENTS.md` afectados. Pasar la verificación al backlog al retirar este plan. E10 tiene que haber resuelto los requisitos de almacenamiento y transporte antes del uso productivo.

## Verificación de la etapa N4

Intentar bajar el mínimo heredado. Aprobar desde otro rol de la misma identidad. Dos revisores compiten. Cambiar público tras aprobar. Quitar el permiso del revisor. Probar la versión anterior de una plantilla y desactivar un proveedor.

En el front preparar `scripts/test-e2e-real-n4.mjs`, `scripts/recorrido-usuario-n4.mjs`, `docs/design/recorridos/n4-politicas.json` y `scripts/galeria-etapa-n4.mjs`. Cubrir Plat-NT-Politicas, NT-Politicas, NT-Plantillas, NT-Plantilla, NT-Aprobaciones, pares móviles, 1440, 390 y 320, con quiebre a 768. Aplicar [controles comunes](2026-12-15-notificaciones-verificacion.md), incluidos los permisos para proveedores reales.

## Relación con otras etapas

- **Usa de las anteriores.** [N3 · Correo, resúmenes y diagnóstico](2026-12-15-etapa-n3-correo.md) y los requisitos de K0.
- **Deja para las siguientes.** Políticas, plantillas y aprobaciones como base para [N5 · Plataforma comunica a organizaciones](2026-12-15-etapa-n5-plataforma.md).

## Cambios al contrato

## Para decidir

La aprobación visual queda en Diseño. Ver [alcance de producto y decisiones](2026-12-15-notificaciones.md#decisiones-y-alcance).

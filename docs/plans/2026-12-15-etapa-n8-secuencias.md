# N8 · Catálogo de eventos, empresas y secuencias

**Estado:** pendiente · [Spec](formularios/n8-secuencias.md) · [Orden de desarrollo](2026-12-15-notificaciones.md)

## Forma de trabajo

[Modo rápido](../guides/conducir-una-etapa.md). Programar contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos dirigidos, última revisión y cierre dejan **Código listo**. Luego `verificar-etapa.js` sobre el corte mientras se desarrolla la siguiente. Sin puerta adicional. Cada fila sigue la [matriz de pruebas](2026-12-15-notificaciones-verificacion.md). (R) señala revisión adversarial.

## Contrato

- [ ] **K0 · Lo que dejó la etapa anterior.** N7 y módulos de Forms, catálogos y atención. Verificar permisos efectivos y la semántica empresarial real de cada origen. Definir calendario de negocio con datos de referencia. Confrontar `Application/Modules/Forms/Services/FormCatalogService.cs` y `src/modules/forms/pages/CatalogsPage.tsx` con los [tableros solicitados](2026-12-15-notificaciones-diseno.md). Confirmar la aprobación de NT-Origenes, NT-Secuencia, NT-Calendario, NT-Simulacion-Temporal y sus variantes antes de programar.
- [ ] **K1 (R).** Publicar los [verbos, cuerpos, errores y permisos](formularios/n8-secuencias.md#contrato) según [contrato común](2026-12-15-notificaciones-contratos.md) en `Api/Modules/Notifications/Contracts/NotificationSequenceContracts.cs` y `Api/Modules/Notifications/Controllers/NotificationSequenceController.cs`. Separar controllers por acceso y capacidad. Modelo de borde en `Api/Controllers/Account/NotificationsController.cs`. Probar `NotificationSequenceContractTests.cs`, OpenAPI y `npm run contracts` en el front. Ejemplos de éxito y error disponibles para ambos carriles.

> Contrato N8. Leé docs/plans/2026-12-15-etapa-n8-secuencias.md, la spec y las fichas. Comprobá K0 y anotá las diferencias. Cerrá K1 con ejemplos y contratos generados. Avisá qué operaciones y tipos pueden consumir ambos carriles.

## Back

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| B1 (R) | `Application/Modules/Notifications/Services/NotificationSequenceService.cs` y su interfaz. Modelo real en `Application/Modules/Forms/Services/FormCatalogService.cs`. Registrar hechos de cada origen, política de empresa, calendario y evaluador de pasos finitos con salida por resolución. | `NotificationSequenceServiceTests.cs`. Probar la transición permitida, la denegada y la repetida. |
| B2 (R) | `Infrastructure/Modules/Notifications/Persistence/` y configuraciones de los [datos](formularios/n8-secuencias.md#datos) por destino. Agregar migración, RLS, vigencia y cierre. Tomar `NotificationReadsMigrationTests.cs` y `LiveNoticesMultiCopyTests.cs` como referencias de integración. | `NotificationSequenceIsolationTests.cs` y `NotificationSequenceConcurrencyTests.cs` con dos copias y versiones. |
| B3 (R) | `Application/Resources/` y catálogo de permisos por acceso. Integrar acciones, lectores y cobertura de la sección IA. | `NotificationSequenceCapabilityTests.cs`. Revocar acceso entre descubrimiento y ejecución. |

**Carga en B1 y B2.** Limitar nodos, expansión, horizonte, repeticiones y coincidencias en pantalla. Persistir la próxima ocurrencia y resolver por rango, sin materializar años de agenda.

> Back N8. Usá docs/plans/2026-12-15-etapa-n8-secuencias.md y el contrato cerrado. Completá B1–B3 por caso de uso, con los límites de la spec. Hacé primero el test que falla, el cambio mínimo, el test dirigido y el build. Actualizá las fichas afectadas.

## Front

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| F1 (R) | `src/modules/notifications/pages/NotificationSequencePage.tsx` y páginas hermanas por tablero. Patrón actual en `src/modules/forms/pages/CatalogsPage.tsx`. Selector de alcance, editor de pasos, manejo de calendario, simulación temporal y vínculos en áreas de origen. | `NotificationSequencePage.test.tsx` con datos del recorrido, permisos y foco. |
| F2 (R) | Consultas tipadas, menú, acciones y traducciones del área. Integrar accesos existentes que llegan a esta pantalla. Usar `src/layouts/notifications/NotificationsPage.tsx` y `src/shared/api/liveNotices.test.ts` para cambios de contexto. | `NotificationSequenceAccess.test.tsx` con cambio de acceso, respuesta tardía, recurso perdido y versión anterior. |
| F3 | Preparar scripts y JSON de verificación al implementar las escenas. | Validar datos ficticios, estados y navegación sin ejecutar la pasada entera. |

> Front N8. Seguí docs/plans/2026-12-15-etapa-n8-secuencias.md y el lienzo aprobado. Cerrá F1–F3 con el cliente generado, casos de error y recorrido. Corré test dirigido, tsc -b y lint de lo tocado. No habilites funciones de otra etapa.

## IA, reportes y MCP de la etapa

notificationcalendars.create/edit/remove@1 y notificationsequences.edit@1. Acciones diferenciadas por empresa con requisito Company. org_notification_origins@1 y org_notification_timeline@1. Dataset por empresa solo tras filtro base. MCP consulta y guarda borradores dentro del alcance. No entregar el grafo al modelo como código.

B3 y F2 contrastan con `/arquitectura-ia`, la [receta de acciones](../guides/agregar-una-accion-al-asistente.md) y la matriz común. Verificar lectura en `READ ONLY`, inventario de escrituras y denegación por permiso perdido.

## Revisión y cierre

Catálogo cerrado de tipos registrados y combinaciones configurables. La delegación por empresa se propone para orígenes con autoridad explícita. Revisar el escenario de carga y los riesgos de aislamiento y efectos con [backlog](../backlog.md). Actualizar `docs/features/notificaciones.md`, las fichas de origen y los `AGENTS.md` afectados. Pasar la verificación al backlog al retirar este plan. E10 tiene que haber resuelto los requisitos de almacenamiento y transporte antes del uso productivo.

## Verificación de la etapa N8

Publicar y renombrar una opción sin duplicar. Probar Norte y Sur con una membresía revocada, filtro omitido y recurso transversal. Simular fin de mes, feriado, hora repetida, acuse tardío y un ciclo. Cancelar una secuencia tras corregir el caso.

En el front preparar `scripts/test-e2e-real-n8.mjs`, `scripts/recorrido-usuario-n8.mjs`, `docs/design/recorridos/n8-secuencias.json` y `scripts/galeria-etapa-n8.mjs`. Cubrir NT-Origenes, NT-Secuencia, NT-Calendario, NT-Simulacion-Temporal, pares móviles, 1440, 390 y 320, con quiebre a 768. Aplicar [controles comunes](2026-12-15-notificaciones-verificacion.md), incluidos los permisos para proveedores reales.

## Relación con otras etapas

- **Usa de las anteriores.** [N7 · WhatsApp y conversaciones](2026-12-15-etapa-n7-whatsapp.md) y los requisitos de K0.
- **Deja para las siguientes.** Catálogo de eventos, empresas y secuencias como base para [N9 · Asistente y servidor MCP](2026-12-15-etapa-n9-asistente-mcp.md).

## Cambios al contrato

## Para decidir

La aprobación visual queda en Diseño. Ver [alcance de producto y decisiones](2026-12-15-notificaciones.md#decisiones-y-alcance).

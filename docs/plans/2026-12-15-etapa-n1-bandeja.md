# N1 · Bandeja e historial del núcleo

**Estado:** pendiente · [Spec](formularios/n1-bandeja.md) · [Orden de desarrollo](2026-12-15-notificaciones.md)

## Forma de trabajo

[Modo rápido](../guides/conducir-una-etapa.md). Programar contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos dirigidos, última revisión y cierre dejan **Código listo**. Luego `verificar-etapa.js` sobre el corte mientras se desarrolla la siguiente. Sin puerta adicional. Cada fila sigue la [matriz de pruebas](2026-12-15-notificaciones-verificacion.md). (R) señala revisión adversarial.

## Contrato

- [ ] **K0 · Lo que dejó la etapa anterior.** E10-H con destino personal, operativo, bajas y RLS resueltos. Confirmar contrato de campana, límite 50 y eventos de decisión de Forms. Confrontar `Application/Services/Notifications/NotificationService.cs` y `src/layouts/notifications/NotificationsPage.tsx` con los [tableros solicitados](2026-12-15-notificaciones-diseno.md). Confirmar la aprobación de NT-Bandeja, NT-Preferencias y sus variantes antes de programar.
- [ ] **K1 (R).** Publicar los [verbos, cuerpos, errores y permisos](formularios/n1-bandeja.md#contrato) según [contrato común](2026-12-15-notificaciones-contratos.md) en `Api/Contracts/Notifications/NotificationEntryContracts.cs` y `Api/Controllers/Notifications/NotificationEntryController.cs`. Separar controllers por acceso y capacidad. Modelo de borde en `Api/Controllers/Account/NotificationsController.cs`. Probar `NotificationEntryContractTests.cs`, OpenAPI y `npm run contracts` en el front. Ejemplos de éxito y error disponibles para ambos carriles.

> Contrato N1. Leé docs/plans/2026-12-15-etapa-n1-bandeja.md, la spec y las fichas. Comprobá K0 y anotá las diferencias. Cerrá K1 con ejemplos y contratos generados. Avisá qué operaciones y tipos pueden consumir ambos carriles.

## Back

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| B1 (R) | `Application/Services/Notifications/NotificationEntryService.cs` y su interfaz. Modelo real en `Application/Services/Notifications/NotificationService.cs`. Hacer la transición en Forms y resolver en lote la visibilidad actual. Implementar resumen, historial, preferencias y marcas con compatibilidad del lector anterior. | `NotificationEntryServiceTests.cs`. Probar la transición permitida, la denegada y la repetida. |
| B2 (R) | `Infrastructure/Persistence/` y configuraciones de los [datos](formularios/n1-bandeja.md#datos) por destino. Agregar migración, RLS, vigencia y cierre. Tomar `NotificationReadsMigrationTests.cs` y `LiveNoticesMultiCopyTests.cs` como referencias de integración. | `NotificationEntryIsolationTests.cs` y `NotificationEntryConcurrencyTests.cs` con dos copias y versiones. |
| B3 (R) | `Application/Resources/` y catálogo de permisos por acceso. Integrar acciones, lectores y cobertura de la sección IA. | `NotificationEntryCapabilityTests.cs`. Revocar acceso entre descubrimiento y ejecución. |

**Carga en B1 y B2.** Filtrar por propietario antes del cursor y reautorizar por lotes. Acotar el trabajo aunque haya páginas enteras invisibles y devolver continuación sin revelar cuántas se descartaron.

> Back N1. Usá docs/plans/2026-12-15-etapa-n1-bandeja.md y el contrato cerrado. Completá B1–B3 por caso de uso, con los límites de la spec. Hacé primero el test que falla, el cambio mínimo, el test dirigido y el build. Actualizá las fichas afectadas.

## Front

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| F1 (R) | `src/layouts/notifications/NotificationHistoryPage.tsx` y páginas hermanas por tablero. Patrón actual en `src/layouts/notifications/NotificationsPage.tsx`. Separar atención y novedades. Mantener el foco al guardar, recargar desde SSE y vaciar datos al cambiar de acceso. | `NotificationHistoryPage.test.tsx` con datos del recorrido, permisos y foco. |
| F2 (R) | Consultas tipadas, menú, acciones y traducciones del área. Integrar accesos existentes que llegan a esta pantalla. Usar `src/layouts/notifications/NotificationsPage.tsx` y `src/shared/api/liveNotices.test.ts` para cambios de contexto. | `NotificationEntryAccess.test.tsx` con cambio de acceso, respuesta tardía, recurso perdido y versión anterior. |
| F3 | Preparar scripts y JSON de verificación al implementar las escenas. | Validar datos ficticios, estados y navegación sin ejecutar la pasada entera. |

> Front N1. Seguí docs/plans/2026-12-15-etapa-n1-bandeja.md y el lienzo aprobado. Cerrá F1–F3 con el cliente generado, casos de error y recorrido. Corré test dirigido, tsc -b y lint de lo tocado. No habilites funciones de otra etapa.

## IA, reportes y MCP de la etapa

notificationpreferences.edit@1 en NT-Preferencias → PUT U/preferences con requisito del acceso, acción independiente por acceso. Lectura propia exclusivamente humana. Ningún dataset nominal ni herramienta MCP personal. Marcar leído y guardar son estado de sesión.

B3 y F2 contrastan con `/arquitectura-ia`, la [receta de acciones](../guides/agregar-una-accion-al-asistente.md) y la matriz común. Verificar lectura en `READ ONLY`, inventario de escrituras y denegación por permiso perdido.

## Revisión y cierre

Bandeja, historial y preferencias en núcleo. Las tareas pendientes conservan su autoridad original. Revisar el escenario de carga y los riesgos de aislamiento y efectos con [backlog](../backlog.md). Actualizar `docs/features/notificaciones.md`, las fichas de origen y los `AGENTS.md` afectados. Pasar la verificación al backlog al retirar este plan. E10 tiene que haber resuelto los requisitos de almacenamiento y transporte antes del uso productivo.

## Verificación de la etapa N1

Aprobar S-082 en otra copia, abrir el aviso 51, guardarlo y retirar el permiso. Probar rollback, lecturas simultáneas, ID de otra cuenta, fuente caída, reconexión SSE y reingreso con nueva membresía. Verificar que el cliente anterior no pierda avisos vivos.

En el front preparar `scripts/test-e2e-real-n1.mjs`, `scripts/recorrido-usuario-n1.mjs`, `docs/design/recorridos/n1-bandeja.json` y `scripts/galeria-etapa-n1.mjs`. Cubrir NT-Bandeja, NT-Preferencias, pares móviles, 1440, 390 y 320, con quiebre a 768. Aplicar [controles comunes](2026-12-15-notificaciones-verificacion.md), incluidos los permisos para proveedores reales.

## Relación con otras etapas

- **Usa de las anteriores.** E10, almacenamiento híbrido, catálogo comercial y fuentes de la campana de E21.
- **Deja para las siguientes.** Bandeja e historial del núcleo como base para [N2 · Recordatorios y escalamientos](2026-12-15-etapa-n2-escalamientos.md).

## Cambios al contrato

## Para decidir

La aprobación visual queda en Diseño. Ver [alcance de producto y decisiones](2026-12-15-notificaciones.md#decisiones-y-alcance).

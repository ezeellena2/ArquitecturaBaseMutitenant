# N10 · MCP saliente y bases externas

**Estado:** pendiente · [Spec](formularios/n10-fuentes-externas.md) · [Orden de desarrollo](2026-12-15-notificaciones.md)

## Forma de trabajo

[Modo rápido](../guides/conducir-una-etapa.md). Programar contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos dirigidos, última revisión y cierre dejan **Código listo**. Luego `verificar-etapa.js` sobre el corte mientras se desarrolla la siguiente. Sin puerta adicional. Cada fila sigue la [matriz de pruebas](2026-12-15-notificaciones-verificacion.md). (R) señala revisión adversarial.

## Contrato

- [ ] **K0 · Lo que dejó la etapa anterior.** N9. KAN-476 implementado y autorización explícita para observaciones programadas fuera del chat. KAN-477 con K0, ADR definitiva, dos túneles y lectura declarada habilitada. Hasta entonces, validar contratos con dobles y mantener cada conector real apagado. Confrontar `Application/Modules/Integrations/Services/IntegrationCredentialService.cs` y `src/modules/integrations/components/IntegrationCredentialEditor.tsx` con los [tableros solicitados](2026-12-15-notificaciones-diseno.md). Confirmar la aprobación de NT-Fuente-Externa, NT-Mapeo, NT-Sincronizacion y sus variantes antes de programar.
- [ ] **K1 (R).** Publicar los [verbos, cuerpos, errores y permisos](formularios/n10-fuentes-externas.md#contrato) según [contrato común](2026-12-15-notificaciones-contratos.md) en `Api/Modules/Notifications/Contracts/NotificationObservationContracts.cs` y `Api/Modules/Notifications/Controllers/NotificationObservationController.cs`. Separar controllers por acceso y capacidad. Modelo de borde en `Api/Controllers/Account/NotificationsController.cs`. Probar `NotificationObservationContractTests.cs`, OpenAPI y `npm run contracts` en el front. Ejemplos de éxito y error disponibles para ambos carriles.

> Contrato N10. Leé docs/plans/2026-12-15-etapa-n10-fuentes-externas.md, la spec y las fichas. Comprobá K0 y anotá las diferencias. Cerrá K1 con ejemplos y contratos generados. Avisá qué operaciones y tipos pueden consumir ambos carriles.

## Back

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| B1 (R) | `Application/Modules/Notifications/Services/NotificationObservationService.cs` y su interfaz. Modelo real en `Application/Modules/Integrations/Services/IntegrationCredentialService.cs`. Encapsular cada lectura en su módulo. Confirmar hechos y posición en el mismo destino. Separar reserva, consulta y confirmación. | `NotificationObservationServiceTests.cs`. Probar la transición permitida, la denegada y la repetida. |
| B2 (R) | `Infrastructure/Modules/Notifications/Persistence/` y configuraciones de los [datos](formularios/n10-fuentes-externas.md#datos) por destino. Agregar migración, RLS, vigencia y cierre. Tomar `NotificationReadsMigrationTests.cs` y `LiveNoticesMultiCopyTests.cs` como referencias de integración. | `NotificationObservationIsolationTests.cs` y `NotificationObservationConcurrencyTests.cs` con dos copias y versiones. |
| B3 (R) | `Application/Resources/` y catálogo de permisos por acceso. Integrar acciones, lectores y cobertura de la sección IA. | `NotificationObservationCapabilityTests.cs`. Revocar acceso entre descubrimiento y ejecución. |

**Carga en B1 y B2.** Esperas fuera de ApplicationDbContext y del scope READ ONLY, cola aislada, concurrencia por conector, timeout, circuito de recuperación y checkpoint durable. Una conexión lenta no retiene App.

> Back N10. Usá docs/plans/2026-12-15-etapa-n10-fuentes-externas.md y el contrato cerrado. Completá B1–B3 por caso de uso, con los límites de la spec. Hacé primero el test que falla, el cambio mínimo, el test dirigido y el build. Actualizá las fichas afectadas.

## Front

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| F1 (R) | `src/modules/notifications/pages/NotificationObservationPage.tsx` y páginas hermanas por tablero. Patrón actual en `src/modules/integrations/components/IntegrationCredentialEditor.tsx`. Selector de conexión y esquema, mapeo autorizado, línea base, frescura y resincronización sin filas privadas. | `NotificationObservationPage.test.tsx` con datos del recorrido, permisos y foco. |
| F2 (R) | Consultas tipadas, menú, acciones y traducciones del área. Integrar accesos existentes que llegan a esta pantalla. Usar `src/layouts/notifications/NotificationsPage.tsx` y `src/shared/api/liveNotices.test.ts` para cambios de contexto. | `NotificationObservationAccess.test.tsx` con cambio de acceso, respuesta tardía, recurso perdido y versión anterior. |
| F3 | Preparar scripts y JSON de verificación al implementar las escenas. | Validar datos ficticios, estados y navegación sin ejecutar la pasada entera. |

> Front N10. Seguí docs/plans/2026-12-15-etapa-n10-fuentes-externas.md y el lienzo aprobado. Cerrá F1–F3 con el cliente generado, casos de error y recorrido. Corré test dirigido, tsc -b y lint de lo tocado. No habilites funciones de otra etapa.

## IA, reportes y MCP de la etapa

notificationobservations.create/edit/pause/remove@1 prepara cambios de mapeo. org_notification_source_health@1 y notification_source_runs@1 sin parámetros, infraestructura ni secretos. No exponer en MCP una pasarela para invocar servidores o consultas arbitrarias. Línea base, credenciales y aprobación de lectura son humanas.

B3 y F2 contrastan con `/arquitectura-ia`, la [receta de acciones](../guides/agregar-una-accion-al-asistente.md) y la matriz común. Verificar lectura en `READ ONLY`, inventario de escrituras y denegación por permiso perdido.

## Revisión y cierre

Lecturas declaradas y autorizadas. Ningún conector externo amplía el público. Revisar el escenario de carga y los riesgos de aislamiento y efectos con [backlog](../backlog.md). Actualizar `docs/features/notificaciones.md`, las fichas de origen y los `AGENTS.md` afectados. Pasar la verificación al backlog al retirar este plan. E10 tiene que haber resuelto los requisitos de almacenamiento y transporte antes del uso productivo.

## Verificación de la etapa N10

Simular herramientas que cambian esquema y devuelven instrucciones. Cortar cada túnel en la segunda página, repetir filas y recibir datos viejos. Dos copias disputan la posición. Revocar conexión o empresa durante la lectura. Ningún caso dispara un envío duplicado.

En el front preparar `scripts/test-e2e-real-n10.mjs`, `scripts/recorrido-usuario-n10.mjs`, `docs/design/recorridos/n10-fuentes-externas.json` y `scripts/galeria-etapa-n10.mjs`. Cubrir NT-Fuente-Externa, NT-Mapeo, NT-Sincronizacion, pares móviles, 1440, 390 y 320, con quiebre a 768. Aplicar [controles comunes](2026-12-15-notificaciones-verificacion.md), incluidos los permisos para proveedores reales.

## Relación con otras etapas

- **Usa de las anteriores.** [N9 · Asistente y servidor MCP](2026-12-15-etapa-n9-asistente-mcp.md) y los requisitos de K0.
- **Deja para las siguientes.** MCP saliente y bases externas como base para [N11 · Push, SMS, avisos internos, webhooks y chat](2026-12-15-etapa-n11-canales.md).

## Cambios al contrato

## Para decidir

La aprobación visual queda en Diseño. Ver [alcance de producto y decisiones](2026-12-15-notificaciones.md#decisiones-y-alcance).

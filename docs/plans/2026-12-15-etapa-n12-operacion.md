# N12 · Resultados, operación y cierre integral

**Estado:** pendiente · [Spec](formularios/n12-operacion.md) · [Orden de desarrollo](2026-12-15-notificaciones.md)

## Forma de trabajo

[Modo rápido](../guides/conducir-una-etapa.md). Programar contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos dirigidos, última revisión y cierre dejan **Código listo**. Luego `verificar-etapa.js` sobre el corte mientras se desarrolla la siguiente. Sin puerta adicional. Cada fila sigue la [matriz de pruebas](2026-12-15-notificaciones-verificacion.md). (R) señala revisión adversarial.

## Contrato

- [ ] **K0 · Lo que dejó la etapa anterior.** N11 y matriz de certificación de canales. Reunir versiones habilitadas, cuotas, dependencias reales, telemetría y condiciones de recuperación de cada entrega. Confrontar `Application/Services/Messaging/MessageQuotaGuard.cs` y `src/modules/assistant/components/AssistantReportCard.tsx` con los [tableros solicitados](2026-12-15-notificaciones-diseno.md). Confirmar la aprobación de NT-Resultados, Plat-NT-Operacion, NT-Detalle-Ejecucion y sus variantes antes de programar.
- [ ] **K1 (R).** Publicar los [verbos, cuerpos, errores y permisos](formularios/n12-operacion.md#contrato) según [contrato común](2026-12-15-notificaciones-contratos.md) en `Api/Contracts/Notifications/NotificationOperationContracts.cs` y `Api/Controllers/Notifications/NotificationOperationController.cs`. Separar controllers por acceso y capacidad. Modelo de borde en `Api/Controllers/Account/NotificationsController.cs`. Probar `NotificationOperationContractTests.cs`, OpenAPI y `npm run contracts` en el front. Ejemplos de éxito y error disponibles para ambos carriles.

> Contrato N12. Leé docs/plans/2026-12-15-etapa-n12-operacion.md, la spec y las fichas. Comprobá K0 y anotá las diferencias. Cerrá K1 con ejemplos y contratos generados. Avisá qué operaciones y tipos pueden consumir ambos carriles.

## Back

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| B1 (R) | `Application/Services/Notifications/NotificationOperationService.cs` y su interfaz. Modelo real en `Application/Services/Messaging/MessageQuotaGuard.cs`. Crear proyecciones, exportación autorizada y órdenes auditadas de freno, conciliación y reanudación. Reconciliar totales con hechos únicos. | `NotificationOperationServiceTests.cs`. Probar la transición permitida, la denegada y la repetida. |
| B2 (R) | `Infrastructure/Persistence/` y configuraciones de los [datos](formularios/n12-operacion.md#datos) por destino. Agregar migración, RLS, vigencia y cierre. Tomar `NotificationReadsMigrationTests.cs` y `LiveNoticesMultiCopyTests.cs` como referencias de integración. | `NotificationOperationIsolationTests.cs` y `NotificationOperationConcurrencyTests.cs` con dos copias y versiones. |
| B3 (R) | `Application/Resources/` y catálogo de permisos por acceso. Integrar acciones, lectores y cobertura de la sección IA. | `NotificationOperationCapabilityTests.cs`. Revocar acceso entre descubrimiento y ejecución. |

**Carga en B1 y B2.** Agregados incrementales, consultas acotadas y exportación por lotes. Medir con tráfico mixto, pool reducido y convivencia de versiones. Diferenciar espera de cola, base y proveedor.

> Back N12. Usá docs/plans/2026-12-15-etapa-n12-operacion.md y el contrato cerrado. Completá B1–B3 por caso de uso, con los límites de la spec. Hacé primero el test que falla, el cambio mínimo, el test dirigido y el build. Actualizá las fichas afectadas.

## Front

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| F1 (R) | `src/areas/platform/notifications/pages/NotificationOperationsPage.tsx` y páginas hermanas por tablero. Patrón actual en `src/modules/assistant/components/AssistantReportCard.tsx`. Separar métricas de organización y salud de Plataforma. Mostrar cobertura parcial, trazabilidad, costo y bloqueo operativo. | `NotificationOperationsPage.test.tsx` con datos del recorrido, permisos y foco. |
| F2 (R) | Consultas tipadas, menú, acciones y traducciones del área. Integrar accesos existentes que llegan a esta pantalla. Usar `src/layouts/notifications/NotificationsPage.tsx` y `src/shared/api/liveNotices.test.ts` para cambios de contexto. | `NotificationOperationAccess.test.tsx` con cambio de acceso, respuesta tardía, recurso perdido y versión anterior. |
| F3 | Preparar scripts y JSON de verificación al implementar las escenas. | Validar datos ficticios, estados y navegación sin ejecutar la pasada entera. |

> Front N12. Seguí docs/plans/2026-12-15-etapa-n12-operacion.md y el lienzo aprobado. Cerrá F1–F3 con el cliente generado, casos de error y recorrido. Corré test dirigido, tsc -b y lint de lo tocado. No habilites funciones de otra etapa.

## IA, reportes y MCP de la etapa

org_notification_results@1, notification_channel_performance@1 y notification_costs@1 por moneda. Consulta MCP agregada autorizada. No hay ABM de negocio nuevo. Operaciones críticas quedan fuera del Asistente y MCP por requerir prueba reciente y actor de Plataforma.

B3 y F2 contrastan con `/arquitectura-ia`, la [receta de acciones](../guides/agregar-una-accion-al-asistente.md) y la matriz común. Verificar lectura en `READ ONLY`, inventario de escrituras y denegación por permiso perdido.

## Revisión y cierre

Cobertura medible por canal y recuperación sin repetir efectos. Revisar el escenario de carga y los riesgos de aislamiento y efectos con [backlog](../backlog.md). Actualizar `docs/features/notificaciones.md`, las fichas de origen y los `AGENTS.md` afectados. Pasar la verificación al backlog al retirar este plan. E10 tiene que haber resuelto los requisitos de almacenamiento y transporte antes del uso productivo.

## Verificación de la etapa N12

Comparar totales con efectos únicos y recibos tardíos. Consultar cohortes pequeñas y descargas después de revocación. Trasladar con dos copias y estados inciertos. Aislar una caída externa. Verificar los recorridos completos de las tres audiencias y la incorporación de un origen ficticio sin modificar el evaluador.

En el front preparar `scripts/test-e2e-real-n12.mjs`, `scripts/recorrido-usuario-n12.mjs`, `docs/design/recorridos/n12-operacion.json` y `scripts/galeria-etapa-n12.mjs`. Cubrir NT-Resultados, Plat-NT-Operacion, NT-Detalle-Ejecucion, pares móviles, 1440, 390 y 320, con quiebre a 768. Aplicar [controles comunes](2026-12-15-notificaciones-verificacion.md), incluidos los permisos para proveedores reales. Sumar revisión de arquitectura y pasada integral del bloque con el usuario.

## Relación con otras etapas

- **Usa de las anteriores.** [N11 · Push, SMS, avisos internos, webhooks y chat](2026-12-15-etapa-n11-canales.md) y los requisitos de K0.
- **Deja para las siguientes.** Matriz de certificación, manual de operación y contrato reutilizable para Soporte y ARCA.

## Cambios al contrato

## Para decidir

La aprobación visual queda en Diseño. Ver [alcance de producto y decisiones](2026-12-15-notificaciones.md#decisiones-y-alcance).

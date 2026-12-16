# N3 · Correo, resúmenes y diagnóstico

**Estado:** pendiente · [Spec](formularios/n3-correo.md) · [Orden de desarrollo](2026-12-15-notificaciones.md)

## Forma de trabajo

[Modo rápido](../guides/conducir-una-etapa.md). Programar contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos dirigidos, última revisión y cierre dejan **Código listo**. Luego `verificar-etapa.js` sobre el corte mientras se desarrolla la siguiente. Sin puerta adicional. Cada fila sigue la [matriz de pruebas](2026-12-15-notificaciones-verificacion.md). (R) señala revisión adversarial.

## Contrato

- [ ] **K0 · Lo que dejó la etapa anterior.** N2 y aceptación idempotente del despacho aprobada en H07. Comprobar presupuesto SMTP, contratos de vigencia y observadores de salida. Confrontar `Application/Services/Messaging/OutboxDispatchService.cs` y `src/modules/assistant/components/AssistantReportCard.tsx` con los [tableros solicitados](2026-12-15-notificaciones-diseno.md). Confirmar la aprobación de NT-Resumen, NT-Entregas, NT-Diagnostico, NT-Revision y sus variantes antes de programar.
- [ ] **K1 (R).** Publicar los [verbos, cuerpos, errores y permisos](formularios/n3-correo.md#contrato) según [contrato común](2026-12-15-notificaciones-contratos.md) en `Api/Modules/Notifications/Contracts/NotificationDeliveryContracts.cs` y `Api/Modules/Notifications/Controllers/NotificationDeliveryController.cs`. Separar controllers por acceso y capacidad. Modelo de borde en `Api/Controllers/Account/NotificationsController.cs`. Probar `NotificationDeliveryContractTests.cs`, OpenAPI y `npm run contracts` en el front. Ejemplos de éxito y error disponibles para ambos carriles.

> Contrato N3. Leé docs/plans/2026-12-15-etapa-n3-correo.md, la spec y las fichas. Comprobá K0 y anotá las diferencias. Cerrá K1 con ejemplos y contratos generados. Avisá qué operaciones y tipos pueden consumir ambos carriles.

## Back

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| B1 (R) | `Application/Modules/Notifications/Services/NotificationDeliveryService.cs` y su interfaz. Modelo real en `Application/Services/Messaging/OutboxDispatchService.cs`. Implementar suscripción, agrupación diaria, aceptación idempotente en Mensajería y conciliación de resultados. Proteger reservas y vigencia. | `NotificationDeliveryServiceTests.cs`. Probar la transición permitida, la denegada y la repetida. |
| B2 (R) | `Infrastructure/Modules/Notifications/Persistence/` y configuraciones de los [datos](formularios/n3-correo.md#datos) por destino. Agregar migración, RLS, vigencia y cierre. Tomar `NotificationReadsMigrationTests.cs` y `LiveNoticesMultiCopyTests.cs` como referencias de integración. | `NotificationDeliveryIsolationTests.cs` y `NotificationDeliveryConcurrencyTests.cs` con dos copias y versiones. |
| B3 (R) | `Application/Resources/` y catálogo de permisos por acceso. Integrar acciones, lectores y cobertura de la sección IA. | `NotificationDeliveryCapabilityTests.cs`. Revocar acceso entre descubrimiento y ejecución. |

**Carga en B1 y B2.** Una página de referencias por resumen, sin cargar toda la historia. Devolver conexiones locales antes de esperar al proveedor. Rotar organizaciones y preservar orden por destino.

> Back N3. Usá docs/plans/2026-12-15-etapa-n3-correo.md y el contrato cerrado. Completá B1–B3 por caso de uso, con los límites de la spec. Hacé primero el test que falla, el cambio mínimo, el test dirigido y el build. Actualizá las fichas afectadas.

## Front

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| F1 (R) | `src/modules/notifications/pages/NotificationDeliveriesPage.tsx` y páginas hermanas por tablero. Patrón actual en `src/modules/assistant/components/AssistantReportCard.tsx`. Separar estado propio y resultados del equipo. Ocultar reintento en incertidumbre. Mostrar próximo horario y motivo de supresión. | `NotificationDeliveriesPage.test.tsx` con datos del recorrido, permisos y foco. |
| F2 (R) | Consultas tipadas, menú, acciones y traducciones del área. Integrar accesos existentes que llegan a esta pantalla. Usar `src/layouts/notifications/NotificationsPage.tsx` y `src/shared/api/liveNotices.test.ts` para cambios de contexto. | `NotificationDeliveryAccess.test.tsx` con cambio de acceso, respuesta tardía, recurso perdido y versión anterior. |
| F3 | Preparar scripts y JSON de verificación al implementar las escenas. | Validar datos ficticios, estados y navegación sin ejecutar la pasada entera. |

> Front N3. Seguí docs/plans/2026-12-15-etapa-n3-correo.md y el lienzo aprobado. Cerrá F1–F3 con el cliente generado, casos de error y recorrido. Corré test dirigido, tsc -b y lint de lo tocado. No habilites funciones de otra etapa.

## IA, reportes y MCP de la etapa

notificationdigest.edit@1 en NT-Resumen → PUT U/digest. Lecturas privadas excluidas de MCP. org_notification_delivery_status@1 y notification_deliveries@1 agregados por finalidad, canal y estado con notifications.read. Exportar exige notifications.export y autorización del origen. Revisión y reintento son humanos.

B3 y F2 contrastan con `/arquitectura-ia`, la [receta de acciones](../guides/agregar-una-accion-al-asistente.md) y la matriz común. Verificar lectura en `READ ONLY`, inventario de escrituras y denegación por permiso perdido.

## Revisión y cierre

Primer canal externo por correo a miembro. WhatsApp tiene entrega propia en N7. Revisar el escenario de carga y los riesgos de aislamiento y efectos con [backlog](../backlog.md). Actualizar `docs/features/notificaciones.md`, las fichas de origen y los `AGENTS.md` afectados. Pasar la verificación al backlog al retirar este plan. E10 tiene que haber resuelto los requisitos de almacenamiento y transporte antes del uso productivo.

## Verificación de la etapa N3

Cortar tras commit receptor, repetir recepción y verificar una obligación. Revocar correo, rol y módulo antes del despacho. Probar zona que repite hora, resumen vacío, suspensión, cuota agotada y entrega incierta sin fallback ni reintento MCP.

En el front preparar `scripts/test-e2e-real-n3.mjs`, `scripts/recorrido-usuario-n3.mjs`, `docs/design/recorridos/n3-correo.json` y `scripts/galeria-etapa-n3.mjs`. Cubrir NT-Resumen, NT-Entregas, NT-Diagnostico, NT-Revision, pares móviles, 1440, 390 y 320, con quiebre a 768. Aplicar [controles comunes](2026-12-15-notificaciones-verificacion.md), incluidos los permisos para proveedores reales.

## Relación con otras etapas

- **Usa de las anteriores.** [N2 · Recordatorios y escalamientos](2026-12-15-etapa-n2-escalamientos.md) y los requisitos de K0.
- **Deja para las siguientes.** Correo, resúmenes y diagnóstico como base para [N4 · Políticas, plantillas y aprobaciones](2026-12-15-etapa-n4-politicas.md).

## Cambios al contrato

## Para decidir

La aprobación visual queda en Diseño. Ver [alcance de producto y decisiones](2026-12-15-notificaciones.md#decisiones-y-alcance).

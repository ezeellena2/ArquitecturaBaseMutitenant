# N7 · WhatsApp y conversaciones

**Estado:** pendiente · [Spec](formularios/n7-whatsapp.md) · [Orden de desarrollo](2026-12-15-notificaciones.md)

## Forma de trabajo

[Modo rápido](../guides/conducir-una-etapa.md). Programar contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos dirigidos, última revisión y cierre dejan **Código listo**. Luego `verificar-etapa.js` sobre el corte mientras se desarrolla la siguiente. Sin puerta adicional. Cada fila sigue la [matriz de pruebas](2026-12-15-notificaciones-verificacion.md). (R) señala revisión adversarial.

## Contrato

- [ ] **K0 · Lo que dejó la etapa anterior.** N6, módulo WhatsApp activo y configuración propia válida. Identificar todos los envíos existentes de E21, difusiones y espera por equipo antes de habilitar. Confrontar `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs` y `src/modules/whatsapp/templates/pages/TemplatesPage.tsx` con los [tableros solicitados](2026-12-15-notificaciones-diseno.md). Confirmar la aprobación de NT-WhatsApp, NT-Canal-Estado, NT-Conversacion y sus variantes antes de programar.
- [ ] **K1 (R).** Publicar los [verbos, cuerpos, errores y permisos](formularios/n7-whatsapp.md#contrato) según [contrato común](2026-12-15-notificaciones-contratos.md) en `Api/Modules/Notifications/Contracts/NotificationWhatsAppContracts.cs` y `Api/Modules/Notifications/Controllers/NotificationWhatsAppController.cs`. Separar controllers por acceso y capacidad. Modelo de borde en `Api/Controllers/Account/NotificationsController.cs`. Probar `NotificationWhatsAppContractTests.cs`, OpenAPI y `npm run contracts` en el front. Ejemplos de éxito y error disponibles para ambos carriles.

> Contrato N7. Leé docs/plans/2026-12-15-etapa-n7-whatsapp.md, la spec y las fichas. Comprobá K0 y anotá las diferencias. Cerrá K1 con ejemplos y contratos generados. Avisá qué operaciones y tipos pueden consumir ambos carriles.

## Back

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| B1 (R) | `Application/Modules/Notifications/Services/NotificationWhatsAppService.cs` y su interfaz. Modelo real en `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs`. Implementar puerto de canal, adaptador en WhatsApp, selección de plantilla, vinculación y correlación de recibos. Reutilizar difusión y espera. | `NotificationWhatsAppServiceTests.cs`. Probar la transición permitida, la denegada y la repetida. |
| B2 (R) | `Infrastructure/Modules/Notifications/Persistence/` y configuraciones de los [datos](formularios/n7-whatsapp.md#datos) por destino. Agregar migración, RLS, vigencia y cierre. Tomar `NotificationReadsMigrationTests.cs` y `LiveNoticesMultiCopyTests.cs` como referencias de integración. | `NotificationWhatsAppIsolationTests.cs` y `NotificationWhatsAppConcurrencyTests.cs` con dos copias y versiones. |
| B3 (R) | `Application/Resources/` y catálogo de permisos por acceso. Integrar acciones, lectores y cobertura de la sección IA. | `NotificationWhatsAppCapabilityTests.cs`. Revocar acceso entre descubrimiento y ejecución. |

**Carga en B1 y B2.** Delegar la espera de Meta al ejecutor existente, limitar por número y organización, paginar opciones y correlacionar recibos sin buscar por teléfono en todas las cuentas.

> Back N7. Usá docs/plans/2026-12-15-etapa-n7-whatsapp.md y el contrato cerrado. Completá B1–B3 por caso de uso, con los límites de la spec. Hacé primero el test que falla, el cambio mínimo, el test dirigido y el build. Actualizá las fichas afectadas.

## Front

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| F1 (R) | `src/modules/notifications/pages/NotificationWhatsAppPage.tsx` y páginas hermanas por tablero. Patrón actual en `src/modules/whatsapp/templates/pages/TemplatesPage.tsx`. En el editor filtrar número e idioma, marcar incompatibilidades y abrir solo conversaciones autorizadas. | `NotificationWhatsAppPage.test.tsx` con datos del recorrido, permisos y foco. |
| F2 (R) | Consultas tipadas, menú, acciones y traducciones del área. Integrar accesos existentes que llegan a esta pantalla. Usar `src/layouts/notifications/NotificationsPage.tsx` y `src/shared/api/liveNotices.test.ts` para cambios de contexto. | `NotificationWhatsAppAccess.test.tsx` con cambio de acceso, respuesta tardía, recurso perdido y versión anterior. |
| F3 | Preparar scripts y JSON de verificación al implementar las escenas. | Validar datos ficticios, estados y navegación sin ejecutar la pasada entera. |

> Front N7. Seguí docs/plans/2026-12-15-etapa-n7-whatsapp.md y el lienzo aprobado. Cerrá F1–F3 con el cliente generado, casos de error y recorrido. Corré test dirigido, tsc -b y lint de lo tocado. No habilites funciones de otra etapa.

## IA, reportes y MCP de la etapa

notificationwhatsapp.edit@1 abre NT-WhatsApp y guarda la selección en la ruta del tipo de borrador. org_notification_whatsapp_availability@1 y dimensión WhatsApp en notification_deliveries@1. Exponer a MCP solo opciones autorizadas y guardado de borrador. La conversación requiere su propia autorización.

B3 y F2 contrastan con `/arquitectura-ia`, la [receta de acciones](../guides/agregar-una-accion-al-asistente.md) y la matriz común. Verificar lectura en `READ ONLY`, inventario de escrituras y denegación por permiso perdido.

## Revisión y cierre

Número propio de la organización. WhatsApp mantiene su circuito de entrega. Revisar el escenario de carga y los riesgos de aislamiento y efectos con [backlog](../backlog.md). Actualizar `docs/features/notificaciones.md`, las fichas de origen y los `AGENTS.md` afectados. Pasar la verificación al backlog al retirar este plan. E10 tiene que haber resuelto los requisitos de almacenamiento y transporte antes del uso productivo.

## Verificación de la etapa N7

Cerrar la ventana después de programar. Revocar plantilla en una WABA, quitar el número y cambiar el contacto vinculado. Repetir webhook, recibir baja y demorar recibo de aceptación. Probar E21 y aviso por equipo simultáneos sin duplicación. Retirar WhatsApp y conservar correo.

En el front preparar `scripts/test-e2e-real-n7.mjs`, `scripts/recorrido-usuario-n7.mjs`, `docs/design/recorridos/n7-whatsapp.json` y `scripts/galeria-etapa-n7.mjs`. Cubrir NT-WhatsApp, NT-Canal-Estado, NT-Conversacion, pares móviles, 1440, 390 y 320, con quiebre a 768. Aplicar [controles comunes](2026-12-15-notificaciones-verificacion.md), incluidos los permisos para proveedores reales.

## Relación con otras etapas

- **Usa de las anteriores.** [N6 · Clientes, consentimientos y campañas](2026-12-15-etapa-n6-clientes.md) y los requisitos de K0.
- **Deja para las siguientes.** WhatsApp y conversaciones como base para [N8 · Catálogo de eventos, empresas y secuencias](2026-12-15-etapa-n8-secuencias.md).

## Cambios al contrato

## Para decidir

La aprobación visual queda en Diseño. Ver [alcance de producto y decisiones](2026-12-15-notificaciones.md#decisiones-y-alcance).

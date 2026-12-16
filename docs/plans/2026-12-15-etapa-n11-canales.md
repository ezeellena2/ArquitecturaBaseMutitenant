# N11 · Push, SMS, avisos internos, webhooks y chat

**Estado:** pendiente · [Spec](formularios/n11-canales.md) · [Orden de desarrollo](2026-12-15-notificaciones.md)

## Forma de trabajo

[Modo rápido](../guides/conducir-una-etapa.md). Programar contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos dirigidos, última revisión y cierre dejan **Código listo**. Luego `verificar-etapa.js` sobre el corte mientras se desarrolla la siguiente. Sin puerta adicional. Cada fila sigue la [matriz de pruebas](2026-12-15-notificaciones-verificacion.md). (R) señala revisión adversarial.

## Contrato

- [ ] **K0 · Lo que dejó la etapa anterior.** N10 como orden de entrega. Reutilizar N4, N6 y el contrato de adaptadores. Verificar credenciales, consentimiento, costo, entorno de prueba y capacidades de cada proveedor. Confirmar la existencia de una app receptora para publicación móvil nativa. Confrontar `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs` y `src/modules/whatsapp/templates/pages/TemplatesPage.tsx` con los [tableros solicitados](2026-12-15-notificaciones-diseno.md). Confirmar la aprobación de NT-Canales, NT-Canal, NT-Dispositivos, NT-Preferencia-Canal y sus variantes antes de programar.
- [ ] **K1 (R).** Publicar los [verbos, cuerpos, errores y permisos](formularios/n11-canales.md#contrato) según [contrato común](2026-12-15-notificaciones-contratos.md) en `Api/Modules/Notifications/Contracts/NotificationChannelContracts.cs` y `Api/Modules/Notifications/Controllers/NotificationChannelController.cs`. Separar controllers por acceso y capacidad. Modelo de borde en `Api/Controllers/Account/NotificationsController.cs`. Probar `NotificationChannelContractTests.cs`, OpenAPI y `npm run contracts` en el front. Ejemplos de éxito y error disponibles para ambos carriles.

> Contrato N11. Leé docs/plans/2026-12-15-etapa-n11-canales.md, la spec y las fichas. Comprobá K0 y anotá las diferencias. Cerrá K1 con ejemplos y contratos generados. Avisá qué operaciones y tipos pueden consumir ambos carriles.

## Back

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| B1 (R) | `Application/Modules/Notifications/Services/NotificationChannelService.cs` y su interfaz. Modelo real en `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs`. Implementar catálogo y verificación. Dividir por adaptador interno, web, móvil, SMS, webhook y chat con una prueba contractual por cada uno. | `NotificationChannelServiceTests.cs`. Probar la transición permitida, la denegada y la repetida. |
| B2 (R) | `Infrastructure/Modules/Notifications/Persistence/` y configuraciones de los [datos](formularios/n11-canales.md#datos) por destino. Agregar migración, RLS, vigencia y cierre. Tomar `NotificationReadsMigrationTests.cs` y `LiveNoticesMultiCopyTests.cs` como referencias de integración. | `NotificationChannelIsolationTests.cs` y `NotificationChannelConcurrencyTests.cs` con dos copias y versiones. |
| B3 (R) | `Application/Resources/` y catálogo de permisos por acceso. Integrar acciones, lectores y cobertura de la sección IA. | `NotificationChannelCapabilityTests.cs`. Revocar acceso entre descubrimiento y ejecución. |

**Carga en B1 y B2.** Separar consumidores por perfil de espera y duración, cuotas por proveedor y organización. Reservar costo por efecto, sin pools propios por canal ni envíos en peticiones de UI.

> Back N11. Usá docs/plans/2026-12-15-etapa-n11-canales.md y el contrato cerrado. Completá B1–B3 por caso de uso, con los límites de la spec. Hacé primero el test que falla, el cambio mínimo, el test dirigido y el build. Actualizá las fichas afectadas.

## Front

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| F1 (R) | `src/modules/notifications/pages/NotificationChannelPage.tsx` y páginas hermanas por tablero. Patrón actual en `src/modules/whatsapp/templates/pages/TemplatesPage.tsx`. Panel global, configuración del remitente, prueba por adaptador, vinculación de dispositivo y orden de alternativas. | `NotificationChannelPage.test.tsx` con datos del recorrido, permisos y foco. |
| F2 (R) | Consultas tipadas, menú, acciones y traducciones del área. Integrar accesos existentes que llegan a esta pantalla. Usar `src/layouts/notifications/NotificationsPage.tsx` y `src/shared/api/liveNotices.test.ts` para cambios de contexto. | `NotificationChannelAccess.test.tsx` con cambio de acceso, respuesta tardía, recurso perdido y versión anterior. |
| F3 | Preparar scripts y JSON de verificación al implementar las escenas. | Validar datos ficticios, estados y navegación sin ejecutar la pasada entera. |

> Front N11. Seguí docs/plans/2026-12-15-etapa-n11-canales.md y el lienzo aprobado. Cerrá F1–F3 con el cliente generado, casos de error y recorrido. Corré test dirigido, tsc -b y lint de lo tocado. No habilites funciones de otra etapa.

## IA, reportes y MCP de la etapa

notificationchannels.edit@1 y notificationchannelpreferences.edit@1 preparan opciones sin credenciales ni direcciones. org_notification_channel_health@1 y dimensión adaptador en resultados. Exclusión humana de dispositivos y verificación. No exponer una acción de HTTP libre ni un destino arbitrario.

B3 y F2 contrastan con `/arquitectura-ia`, la [receta de acciones](../guides/agregar-una-accion-al-asistente.md) y la matriz común. Verificar lectura en `READ ONLY`, inventario de escrituras y denegación por permiso perdido.

## Revisión y cierre

Plataforma habilita cada familia y la organización configura sus canales. Revisar el escenario de carga y los riesgos de aislamiento y efectos con [backlog](../backlog.md). Actualizar `docs/features/notificaciones.md`, las fichas de origen y los `AGENTS.md` afectados. Pasar la verificación al backlog al retirar este plan. E10 tiene que haber resuelto los requisitos de almacenamiento y transporte antes del uso productivo.

## Verificación de la etapa N11

Probar seis adaptadores con dobles y su contrato de rechazo, duplicado, demora, aceptación e incertidumbre. Cambiar usuario del navegador, revocar dispositivo y retirar chat. Probar costo de SMS, webhook repetido, acuse en otra copia y alternativa excluida por consentimiento.

En el front preparar `scripts/test-e2e-real-n11.mjs`, `scripts/recorrido-usuario-n11.mjs`, `docs/design/recorridos/n11-canales.json` y `scripts/galeria-etapa-n11.mjs`. Cubrir NT-Canales, NT-Canal, NT-Dispositivos, NT-Preferencia-Canal, pares móviles, 1440, 390 y 320, con quiebre a 768. Aplicar [controles comunes](2026-12-15-notificaciones-verificacion.md), incluidos los permisos para proveedores reales.

## Relación con otras etapas

- **Usa de las anteriores.** Políticas N4, consentimiento N6 y secuencias N8. [N10](2026-12-15-etapa-n10-fuentes-externas.md) solo aporta hechos externos cuando su conector está certificado.
- **Deja para las siguientes.** Push, SMS, avisos internos, webhooks y chat como base para [N12 · Resultados, operación y cierre integral](2026-12-15-etapa-n12-operacion.md).

## Cambios al contrato

## Para decidir

La aprobación visual queda en Diseño. Ver [alcance de producto y decisiones](2026-12-15-notificaciones.md#decisiones-y-alcance).

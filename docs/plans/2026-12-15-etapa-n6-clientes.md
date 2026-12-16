# N6 · Clientes, consentimientos y campañas

**Estado:** pendiente · [Spec](formularios/n6-clientes.md) · [Orden de desarrollo](2026-12-15-notificaciones.md)

## Forma de trabajo

[Modo rápido](../guides/conducir-una-etapa.md). Programar contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos dirigidos, última revisión y cierre dejan **Código listo**. Luego `verificar-etapa.js` sobre el corte mientras se desarrolla la siguiente. Sin puerta adicional. Cada fila sigue la [matriz de pruebas](2026-12-15-notificaciones-verificacion.md). (R) señala revisión adversarial.

## Contrato

- [ ] **K0 · Lo que dejó la etapa anterior.** N5, autoridad de la interacción compartida resuelta en H09 y políticas comerciales de N4. Confirmar el flujo de baja y las proyecciones de cada lado. Confrontar `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` y `src/modules/whatsapp/broadcasts/pages/NewBroadcastPage.tsx` con los [tableros solicitados](2026-12-15-notificaciones-diseno.md). Confirmar la aprobación de NT-Publicos, NT-Campana, NT-Campana-Revision, NT-Consentimientos, NT-Baja y sus variantes antes de programar.
- [ ] **K1 (R).** Publicar los [verbos, cuerpos, errores y permisos](formularios/n6-clientes.md#contrato) según [contrato común](2026-12-15-notificaciones-contratos.md) en `Api/Modules/Notifications/Contracts/NotificationCampaignContracts.cs` y `Api/Modules/Notifications/Controllers/NotificationCampaignController.cs`. Separar controllers por acceso y capacidad. Modelo de borde en `Api/Controllers/Account/NotificationsController.cs`. Probar `NotificationCampaignContractTests.cs`, OpenAPI y `npm run contracts` en el front. Ejemplos de éxito y error disponibles para ambos carriles.

> Contrato N6. Leé docs/plans/2026-12-15-etapa-n6-clientes.md, la spec y las fichas. Comprobá K0 y anotá las diferencias. Cerrá K1 con ejemplos y contratos generados. Avisá qué operaciones y tipos pueden consumir ambos carriles.

## Back

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| B1 (R) | `Application/Modules/Notifications/Services/NotificationCampaignService.cs` y su interfaz. Modelo real en `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs`. Implementar evidencia, retiros, proyección por lado y selección congelada. Resolver por lotes, probar y enviar con control de presupuesto. | `NotificationCampaignServiceTests.cs`. Probar la transición permitida, la denegada y la repetida. |
| B2 (R) | `Infrastructure/Modules/Notifications/Persistence/` y configuraciones de los [datos](formularios/n6-clientes.md#datos) por destino. Agregar migración, RLS, vigencia y cierre. Tomar `NotificationReadsMigrationTests.cs` y `LiveNoticesMultiCopyTests.cs` como referencias de integración. | `NotificationCampaignIsolationTests.cs` y `NotificationCampaignConcurrencyTests.cs` con dos copias y versiones. |
| B3 (R) | `Application/Resources/` y catálogo de permisos por acceso. Integrar acciones, lectores y cobertura de la sección IA. | `NotificationCampaignCapabilityTests.cs`. Revocar acceso entre descubrimiento y ejecución. |

**Carga en B1 y B2.** Selección por páginas con corte estable, deduplicación por identidad autorizada y cuota por lote. Revalidar supresiones sin descargar la lista al navegador.

> Back N6. Usá docs/plans/2026-12-15-etapa-n6-clientes.md y el contrato cerrado. Completá B1–B3 por caso de uso, con los límites de la spec. Hacé primero el test que falla, el cambio mínimo, el test dirigido y el build. Actualizá las fichas afectadas.

## Front

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| F1 (R) | `src/modules/notifications/pages/NotificationCampaignPage.tsx` y páginas hermanas por tablero. Patrón actual en `src/modules/whatsapp/broadcasts/pages/NewBroadcastPage.tsx`. Públicos, revisión y campaña en Organización. Preferencias personales y confirmación neutra en el dominio principal. | `NotificationCampaignPage.test.tsx` con datos del recorrido, permisos y foco. |
| F2 (R) | Consultas tipadas, menú, acciones y traducciones del área. Integrar accesos existentes que llegan a esta pantalla. Usar `src/layouts/notifications/NotificationsPage.tsx` y `src/shared/api/liveNotices.test.ts` para cambios de contexto. | `NotificationCampaignAccess.test.tsx` con cambio de acceso, respuesta tardía, recurso perdido y versión anterior. |
| F3 | Preparar scripts y JSON de verificación al implementar las escenas. | Validar datos ficticios, estados y navegación sin ejecutar la pasada entera. |

> Front N6. Seguí docs/plans/2026-12-15-etapa-n6-clientes.md y el lienzo aprobado. Cerrá F1–F3 con el cliente generado, casos de error y recorrido. Corré test dirigido, tsc -b y lint de lo tocado. No habilites funciones de otra etapa.

## IA, reportes y MCP de la etapa

notificationaudiences y notificationcampaigns con create/edit/remove@1 en NT-Publicos y NT-Campana, solo borradores en MCP. notificationsubscriptions.edit@1 en Mi cuenta. org_campaign_status@1 y campaign_outcomes@1 con controles de cohortes. Autorización de contacto, baja y aprobación quedan fuera de MCP.

B3 y F2 contrastan con `/arquitectura-ia`, la [receta de acciones](../guides/agregar-una-accion-al-asistente.md) y la matriz común. Verificar lectura en `READ ONLY`, inventario de escrituras y denegación por permiso perdido.

## Revisión y cierre

Cuentas vinculadas y contactos externos autorizados. Aprobación humana para ampliar el público. Revisar el escenario de carga y los riesgos de aislamiento y efectos con [backlog](../backlog.md). Actualizar `docs/features/notificaciones.md`, las fichas de origen y los `AGENTS.md` afectados. Pasar la verificación al backlog al retirar este plan. E10 tiene que haber resuelto los requisitos de almacenamiento y transporte antes del uso productivo.

## Verificación de la etapa N6

Inés pertenece también a Delta. Verificar su lado Personal y un contacto externo sin cuenta. Importar sin consentimiento, retirar mientras el lote espera, repetir el enlace, cambiar de dirección y probar exclusiones de Bosque. Revisar que no haya crecimiento de la audiencia congelada.

En el front preparar `scripts/test-e2e-real-n6.mjs`, `scripts/recorrido-usuario-n6.mjs`, `docs/design/recorridos/n6-clientes.json` y `scripts/galeria-etapa-n6.mjs`. Cubrir NT-Publicos, NT-Campana, NT-Campana-Revision, NT-Consentimientos, NT-Baja, pares móviles, 1440, 390 y 320, con quiebre a 768. Aplicar [controles comunes](2026-12-15-notificaciones-verificacion.md), incluidos los permisos para proveedores reales.

## Relación con otras etapas

- **Usa de las anteriores.** [N5 · Plataforma comunica a organizaciones](2026-12-15-etapa-n5-plataforma.md) y los requisitos de K0.
- **Deja para las siguientes.** Clientes, consentimientos y campañas como base para [N7 · WhatsApp y conversaciones](2026-12-15-etapa-n7-whatsapp.md).

## Cambios al contrato

## Para decidir

La aprobación visual queda en Diseño. Ver [alcance de producto y decisiones](2026-12-15-notificaciones.md#decisiones-y-alcance).

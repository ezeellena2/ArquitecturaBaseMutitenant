# N2 · Recordatorios y escalamientos

**Estado:** pendiente · [Spec](formularios/n2-escalamientos.md) · [Orden de desarrollo](2026-12-15-notificaciones.md)

## Forma de trabajo

[Modo rápido](../guides/conducir-una-etapa.md). Programar contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos dirigidos, última revisión y cierre dejan **Código listo**. Luego `verificar-etapa.js` sobre el corte mientras se desarrolla la siguiente. Sin puerta adicional. Cada fila sigue la [matriz de pruebas](2026-12-15-notificaciones-verificacion.md). (R) señala revisión adversarial.

## Contrato

- [ ] **K0 · Lo que dejó la etapa anterior.** N1 verificada en el contrato. Confirmar el turno vigente, la exclusión de autor y la disponibilidad del catálogo comercial. Confrontar `Application/Modules/Forms/Services/FormApprovalService.cs` y `src/modules/forms/pages/FormRulesPage.tsx` con los [tableros solicitados](2026-12-15-notificaciones-diseno.md). Confirmar la aprobación de NT-Recordatorios, NT-Recordatorio, NT-Reglas, NT-Regla, NT-Simulacion, NT-Agenda y sus variantes antes de programar.
- [ ] **K1 (R).** Publicar los [verbos, cuerpos, errores y permisos](formularios/n2-escalamientos.md#contrato) según [contrato común](2026-12-15-notificaciones-contratos.md) en `Api/Modules/Notifications/Contracts/NotificationRuleContracts.cs` y `Api/Modules/Notifications/Controllers/NotificationRuleController.cs`. Separar controllers por acceso y capacidad. Modelo de borde en `Api/Controllers/Account/NotificationsController.cs`. Probar `NotificationRuleContractTests.cs`, OpenAPI y `npm run contracts` en el front. Ejemplos de éxito y error disponibles para ambos carriles.

> Contrato N2. Leé docs/plans/2026-12-15-etapa-n2-escalamientos.md, la spec y las fichas. Comprobá K0 y anotá las diferencias. Cerrá K1 con ejemplos y contratos generados. Avisá qué operaciones y tipos pueden consumir ambos carriles.

## Back

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| B1 (R) | `Application/Modules/Notifications/Services/NotificationRuleService.cs` y su interfaz. Modelo real en `Application/Modules/Forms/Services/FormApprovalService.cs`. Separar ReminderService del núcleo y la regla opcional. Registrar el plazo y la cancelación en Forms mediante puerto, simular y resolver el turno diferido. | `NotificationRuleServiceTests.cs`. Probar la transición permitida, la denegada y la repetida. |
| B2 (R) | `Infrastructure/Modules/Notifications/Persistence/` y configuraciones de los [datos](formularios/n2-escalamientos.md#datos) por destino. Agregar migración, RLS, vigencia y cierre. Tomar `NotificationReadsMigrationTests.cs` y `LiveNoticesMultiCopyTests.cs` como referencias de integración. | `NotificationRuleIsolationTests.cs` y `NotificationRuleConcurrencyTests.cs` con dos copias y versiones. |
| B3 (R) | `Application/Resources/` y catálogo de permisos por acceso. Integrar acciones, lectores y cobertura de la sección IA. | `NotificationRuleCapabilityTests.cs`. Revocar acceso entre descubrimiento y ejecución. |

**Carga en B1 y B2.** Separar turnos del núcleo y del módulo. Reclamar lotes por destino, guardar cursor de expansión y resolver roles por página. Sin recorrido ciego de organizaciones.

> Back N2. Usá docs/plans/2026-12-15-etapa-n2-escalamientos.md y el contrato cerrado. Completá B1–B3 por caso de uso, con los límites de la spec. Hacé primero el test que falla, el cambio mínimo, el test dirigido y el build. Actualizá las fichas afectadas.

## Front

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| F1 (R) | `src/modules/notifications/pages/NotificationRulesPage.tsx` y páginas hermanas por tablero. Patrón actual en `src/modules/forms/pages/FormRulesPage.tsx`. Editor guiado con selector de caso permitido, simulación y agenda. Agregar recordatorio y cancelación fuera del módulo. | `NotificationRulesPage.test.tsx` con datos del recorrido, permisos y foco. |
| F2 (R) | Consultas tipadas, menú, acciones y traducciones del área. Integrar accesos existentes que llegan a esta pantalla. Usar `src/layouts/notifications/NotificationsPage.tsx` y `src/shared/api/liveNotices.test.ts` para cambios de contexto. | `NotificationRuleAccess.test.tsx` con cambio de acceso, respuesta tardía, recurso perdido y versión anterior. |
| F3 | Preparar scripts y JSON de verificación al implementar las escenas. | Validar datos ficticios, estados y navegación sin ejecutar la pasada entera. |

> Front N2. Seguí docs/plans/2026-12-15-etapa-n2-escalamientos.md y el lienzo aprobado. Cerrá F1–F3 con el cliente generado, casos de error y recorrido. Corré test dirigido, tsc -b y lint de lo tocado. No habilites funciones de otra etapa.

## IA, reportes y MCP de la etapa

notificationreminders.create/edit/remove@1 para U/reminders en diálogo personal. notificationrules.create/edit/pause/resume/remove@1 para R/rules en NT-Regla y listado. org_notification_rules@1, org_notification_schedule@1 y org_notification_simulate@1. Writers de reglas internas permitidas. Preview es lectura con excepción HTTP específica. Dataset de agenda por estado y tipo autorizado.

B3 y F2 contrastan con `/arquitectura-ia`, la [receta de acciones](../guides/agregar-una-accion-al-asistente.md) y la matriz común. Verificar lectura en `READ ONLY`, inventario de escrituras y denegación por permiso perdido.

## Revisión y cierre

Recordatorios propios gratuitos por campana. Regla de seguimiento limitada a un rol de organización y una demora. Revisar el escenario de carga y los riesgos de aislamiento y efectos con [backlog](../backlog.md). Actualizar `docs/features/notificaciones.md`, las fichas de origen y los `AGENTS.md` afectados. Pasar la verificación al backlog al retirar este plan. E10 tiene que haber resuelto los requisitos de almacenamiento y transporte antes del uso productivo.

## Verificación de la etapa N2

Crear recordatorio A → B → A. Decidir antes, durante y después del plazo. Corregir el formulario, quitar el rol y retirar el módulo. Encolar 600 ítems frente a uno de otra organización con Redis caído. Confirmar que recordar sigue funcionando sin el módulo.

En el front preparar `scripts/test-e2e-real-n2.mjs`, `scripts/recorrido-usuario-n2.mjs`, `docs/design/recorridos/n2-escalamientos.json` y `scripts/galeria-etapa-n2.mjs`. Cubrir NT-Recordatorios, NT-Recordatorio, NT-Reglas, NT-Regla, NT-Simulacion, NT-Agenda, pares móviles, 1440, 390 y 320, con quiebre a 768. Aplicar [controles comunes](2026-12-15-notificaciones-verificacion.md), incluidos los permisos para proveedores reales. Comprobar retiro de Notifications con base vacía, ingreso y recordatorios propios.

## Relación con otras etapas

- **Usa de las anteriores.** [N1 · Bandeja e historial del núcleo](2026-12-15-etapa-n1-bandeja.md) y los requisitos de K0.
- **Deja para las siguientes.** Recordatorios y escalamientos como base para [N3 · Correo, resúmenes y diagnóstico](2026-12-15-etapa-n3-correo.md).

## Cambios al contrato

## Para decidir

La aprobación visual queda en Diseño. Ver [alcance de producto y decisiones](2026-12-15-notificaciones.md#decisiones-y-alcance).

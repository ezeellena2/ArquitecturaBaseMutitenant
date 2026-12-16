# N5 · Plataforma comunica a organizaciones

**Estado:** pendiente · [Spec](formularios/n5-plataforma.md) · [Orden de desarrollo](2026-12-15-notificaciones.md)

## Forma de trabajo

[Modo rápido](../guides/conducir-una-etapa.md). Programar contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos dirigidos, última revisión y cierre dejan **Código listo**. Luego `verificar-etapa.js` sobre el corte mientras se desarrolla la siguiente. Sin puerta adicional. Cada fila sigue la [matriz de pruebas](2026-12-15-notificaciones-verificacion.md). (R) señala revisión adversarial.

## Contrato

- [ ] **K0 · Lo que dejó la etapa anterior.** N4, canal institucional verificable, contactos temáticos y reglas de mantenimiento de E10. Separar la capacidad de recibir avisos de servicio del módulo pago. Confrontar `Application/Services/Platform/PlatformActionGuard.cs` y `src/areas/business/settings/pages/SettingsPage.tsx` con los [tableros solicitados](2026-12-15-notificaciones-diseno.md). Confirmar la aprobación de Plat-NT-Comunicados, Plat-NT-Editor, Plat-NT-Resultado, NT-Responsables y sus variantes antes de programar.
- [ ] **K1 (R).** Publicar los [verbos, cuerpos, errores y permisos](formularios/n5-plataforma.md#contrato) según [contrato común](2026-12-15-notificaciones-contratos.md) en `Api/Contracts/Notifications/PlatformBulletinContracts.cs` y `Api/Controllers/Notifications/PlatformBulletinController.cs`. Separar controllers por acceso y capacidad. Modelo de borde en `Api/Controllers/Account/NotificationsController.cs`. Probar `PlatformBulletinContractTests.cs`, OpenAPI y `npm run contracts` en el front. Ejemplos de éxito y error disponibles para ambos carriles.

> Contrato N5. Leé docs/plans/2026-12-15-etapa-n5-plataforma.md, la spec y las fichas. Comprobá K0 y anotá las diferencias. Cerrá K1 con ejemplos y contratos generados. Avisá qué operaciones y tipos pueden consumir ambos carriles.

## Back

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| B1 (R) | `Application/Services/Notifications/PlatformBulletinService.cs` y su interfaz. Modelo real en `Application/Services/Platform/PlatformActionGuard.cs`. Congelar destinos centrales, resolver responsables en la organización, verificar canal y confirmar acuse único. Mantener la recepción esencial en núcleo. | `PlatformBulletinServiceTests.cs`. Probar la transición permitida, la denegada y la repetida. |
| B2 (R) | `Infrastructure/Persistence/` y configuraciones de los [datos](formularios/n5-plataforma.md#datos) por destino. Agregar migración, RLS, vigencia y cierre. Tomar `NotificationReadsMigrationTests.cs` y `LiveNoticesMultiCopyTests.cs` como referencias de integración. | `PlatformBulletinIsolationTests.cs` y `PlatformBulletinConcurrencyTests.cs` con dos copias y versiones. |
| B3 (R) | `Application/Resources/` y catálogo de permisos por acceso. Integrar acciones, lectores y cobertura de la sección IA. | `PlatformBulletinCapabilityTests.cs`. Revocar acceso entre descubrimiento y ejecución. |

**Carga en B1 y B2.** Paginar por organización y resolver destinatarios en su propio destino. Una dedicada caída no retiene las demás. Conciliar por objetivo sin transacción distribuida.

> Back N5. Usá docs/plans/2026-12-15-etapa-n5-plataforma.md y el contrato cerrado. Completá B1–B3 por caso de uso, con los límites de la spec. Hacé primero el test que falla, el cambio mínimo, el test dirigido y el build. Actualizá las fichas afectadas.

## Front

| Pendiente | Archivos previstos y trabajo | Prueba dirigida |
|---|---|---|
| F1 (R) | `src/areas/platform/notifications/pages/BulletinsPage.tsx` y páginas hermanas por tablero. Patrón actual en `src/areas/business/settings/pages/SettingsPage.tsx`. Editor y cobertura en Plataforma, verificación del canal y acuse en Organización. Mostrar organizaciones sin cobertura. | `BulletinsPage.test.tsx` con datos del recorrido, permisos y foco. |
| F2 (R) | Consultas tipadas, menú, acciones y traducciones del área. Integrar accesos existentes que llegan a esta pantalla. Usar `src/layouts/notifications/NotificationsPage.tsx` y `src/shared/api/liveNotices.test.ts` para cambios de contexto. | `PlatformBulletinAccess.test.tsx` con cambio de acceso, respuesta tardía, recurso perdido y versión anterior. |
| F3 | Preparar scripts y JSON de verificación al implementar las escenas. | Validar datos ficticios, estados y navegación sin ejecutar la pasada entera. |

> Front N5. Seguí docs/plans/2026-12-15-etapa-n5-plataforma.md y el lienzo aprobado. Cerrá F1–F3 con el cliente generado, casos de error y recorrido. Corré test dirigido, tsc -b y lint de lo tocado. No habilites funciones de otra etapa.

## IA, reportes y MCP de la etapa

notificationtopics.edit@1 → PUT B/topics/{key} en NT-Responsables prepara la selección. Confirmar destino y acusar recibo exigen persona. org_service_bulletins@1 y service_bulletin_coverage@1 solo para el ámbito autorizado de la organización. Sin herramientas MCP de operadores ni acceso a la lista global.

B3 y F2 contrastan con `/arquitectura-ia`, la [receta de acciones](../guides/agregar-una-accion-al-asistente.md) y la matriz común. Verificar lectura en `READ ONLY`, inventario de escrituras y denegación por permiso perdido.

## Revisión y cierre

Distribución temática por responsables y canal institucional verificado. Revisar el escenario de carga y los riesgos de aislamiento y efectos con [backlog](../backlog.md). Actualizar `docs/features/notificaciones.md`, las fichas de origen y los `AGENTS.md` afectados. Pasar la verificación al backlog al retirar este plan. E10 tiene que haber resuelto los requisitos de almacenamiento y transporte antes del uso productivo.

## Verificación de la etapa N5

Comunicar mantenimiento a Delta y Bosque. Probar Delta sin suscripción, Bosque sin responsable, alta tardía, destino institucional reemplazado y dos acuses simultáneos. Verificar que Alicia vea cobertura pero no miembros o contenido privado.

En el front preparar `scripts/test-e2e-real-n5.mjs`, `scripts/recorrido-usuario-n5.mjs`, `docs/design/recorridos/n5-plataforma.json` y `scripts/galeria-etapa-n5.mjs`. Cubrir Plat-NT-Comunicados, Plat-NT-Editor, Plat-NT-Resultado, NT-Responsables, pares móviles, 1440, 390 y 320, con quiebre a 768. Aplicar [controles comunes](2026-12-15-notificaciones-verificacion.md), incluidos los permisos para proveedores reales.

## Relación con otras etapas

- **Usa de las anteriores.** [N4 · Políticas, plantillas y aprobaciones](2026-12-15-etapa-n4-politicas.md) y los requisitos de K0.
- **Deja para las siguientes.** Plataforma comunica a organizaciones como base para [N6 · Clientes, consentimientos y campañas](2026-12-15-etapa-n6-clientes.md).

## Cambios al contrato

## Para decidir

La aprobación visual queda en Diseño. Ver [alcance de producto y decisiones](2026-12-15-notificaciones.md#decisiones-y-alcance).

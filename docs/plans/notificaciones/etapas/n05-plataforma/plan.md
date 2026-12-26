# N5 · Plataforma comunica a organizaciones

**Estado:** pendiente · escrito el 16/12/2026. Se rehace contra el código cuando le toque · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [N5 · Plataforma comunica a organizaciones](spec.md)

**Resultado exigido.** Comunicación institucional, acuse por organización y control de cobertura independientes de la compra del módulo.

## Antes de programarla

Comprobado contra esta spec el 26/12/2026, y sin resolver. Cada punto se cierra en K0.

- **Detener un comunicado pide otra aprobación.** Con un solo operador, uno equivocado sigue saliendo.
- **El contrato no guarda todo lo que muestra el editor.** Faltan los canales y el plazo para acusar. Al editar tampoco se puede cambiar el tema ni la severidad.
- **Ninguna tarea manda el correo.** N3 guarda las entregas en Automatizaciones, que se puede quitar, y un comunicado tiene que salir igual sin ese módulo.
- **No dice dónde se guarda el correo institucional.** La tabla tiene una referencia y nada más. Falta dónde vive, cifrado, cuánto dura y cuándo se borra. Es la misma pieza que necesita [N6](../n06-clientes/plan.md#antes-de-programarla).

## Contrato

### K0 · Lo que dejaron las etapas anteriores

Contrastar la spec con `main` y con lo que espera de verdad. Lo que cambió va a «Cambios al contrato».

### K1 · Espera K0

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Controllers/Platform/PlatformBulletinController.cs` | 12 · `platform.notifications.read`, `platform.notifications.manage` | Operador individual, evidencia y motivo donde corresponda. Sin entrar a una organización desde la transacción. |
| `Api/Controllers/Organization/OrganizationBulletinController.cs` | 10 · `notifications.responsibles.manage`, `notifications.receive`, `notifications.ack` | Disponible sin compra. Probar exmiembro y miembro sin permiso. |

Formar `BulletinContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. **No aumenta el corte y se distinguen omisiones sin personas.**

#### Contrato y casos dirigidos

B4 vincula desafío, candidato y vencimiento y da la consulta de estado. B7 conserva la revisión del primer acuse y B8 la proyecta a cobertura. F3 y F5 distinguen la revisión reconocida del contenido posterior.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-05A · Primer acuse institucional](spec.md#aceptación-de-contrato) | B1–B3, B6–B9, F3, F5 |
| [AV-05B · Destinatario y verificación](spec.md#aceptación-de-contrato) | B2–B6, F1–F4 |
| [AV-05C · Comunicación institucional separada](spec.md#aceptación-de-contrato) | B2–B7, F1–F5 |

### Límites físicos de esta entrega

Plataforma gestiona publicación y proyección de cobertura. La recepción de servicio se mantiene en el núcleo de Organización. Los operadores no abren una sesión de cliente ni leen su lista de miembros. Los perfiles de envío son los operativos de N3.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| B1 | K1 | `Domain/Notifications/PlatformBulletin.cs` · Modelar incidente, actualización, cierre, vigencia y corte. Separar propósito institucional de comercial | `Domain/Authorization/Role.cs` · `BulletinPlatformBulletinTests.cs` → Resolver impide nuevas actualizaciones ordinarias y no cambia el corte aprobado |
| B2 | B1 | `Application/Services/Platform/BulletinService.cs` · Registrar en catálogo, recursos es/en y seed de los roles de sistema aplicables `notifications.receive`, `notifications.ack` y `notifications.responsibles.manage`. Verificar denegación con cada permiso ausente. Autorizar operador, segmentar por plan, módulo y estado, validar revisión y registrar motivo | `Application/Services/Platform/PlatformActionGuard.cs` · `BulletinServiceTests.cs` → Alta posterior excluida, ausencia de permiso no revela organizaciones |
| B3 | B2 | `Application/Services/Platform/BulletinCoverageService.cs` · Paginar y agregar por objetivo ocultando miembros y direcciones. Exponer pendiente y omisión además de éxito | `Application/Services/Platform/PlatformActionGuard.cs` · `BulletinCoverageServiceTests.cs` → Una dedicada fuera de servicio disminuye cobertura sin bloquear otras |
| B4 | B3 | `Application/Services/Notifications/InstitutionalEndpointService.cs` · Verificar control de canal, caducidad y cuota, reemplazar identidad y revocar el desafío previo | `Application/Services/Platform/PlatformActionGuard.cs` · `BulletinInstitutionalEndpointServiceTests.cs` → Desafío repetido no valida la dirección reemplazante |
| B5 | B4 | `Application/Services/Notifications/TopicResponsibilityService.cs` · Administrar roles y responsables por tema. Revalidar membresía y resolver suspensión por política central | `Application/Services/Platform/PlatformActionGuard.cs` · `BulletinTopicResponsibilityServiceTests.cs` → No se usa lista de dueños como alternativa implícita |
| B6 | B5 | `Application/Services/Notifications/BulletinReceptionService.cs` · Recibir objetivo en el ámbito propio sin suscripción y proyectar contenido mínimo. Usar canal institucional central autorizado cuando la suspensión impide entrar | `Application/Services/Platform/PlatformActionGuard.cs` · `BulletinReceptionServiceTests.cs` → Retiro de Automations preserva avisos de servicio |
| B7 | B6 | `Application/Services/Notifications/BulletinReceiptService.cs` · Registrar primer acuse del incidente y su confirmación recuperable al agregado | `Application/Services/Platform/PlatformActionGuard.cs` · `BulletinReceiptServiceTests.cs` → Corte posterior al commit local no produce otro acuse |
| B8 | B7 | `Infrastructure/Notifications/BulletinTargetReader.cs` · Descubrir por lotes los objetivos vencidos sin iterar todos los espacios ni usar acceso de operador en segundo plano | `Application/Services/Notifications/OrganizationPendingNotificationSource.cs` · `BulletinTargetReaderTests.cs` → Presión de 5.000 objetivos con progreso entre destinos |
| B9 | B8 | `Infrastructure/Persistence/Configurations/BulletinConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `BulletinMigrationTests.cs` → No aumenta el corte y se distinguen omisiones sin personas |
| B10 | B9 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/BulletinIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `BulletinIsolationTests.cs` → Los mensajes siguientes se suprimen y la historia sigue vinculada |
| B11 | B10 | `Application/Services/Notifications/BulletinReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `BulletinCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

## Front

Referencia real para estructura y estados en `src/areas/business/settings/pages/SettingsPage.tsx`.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| F1 | K1 | `Plat-NT-Comunicados` · `V3C-Comunicados` → `src/areas/platform/notifications/pages/BulletinsPage.tsx` | `BulletinsPage.test.tsx` · En móvil mostrar estado y cobertura. Señalar destinatarios todavía en preparación. Un operador de lectura no recibe acciones de cambio. |
| F2 | F1 | `Plat-NT-Editor` · `V3C-Editor` → `src/areas/platform/notifications/pages/BulletinEditorPage.tsx` | `BulletinEditorPage.test.tsx` · En teléfono dividir selección y revisión. Un cambio de corte, contenido o severidad invalida confirmación. Sin destino válido ofrecer corregir y nunca elegir otros miembros. |
| F3 | F2 | `Plat-NT-Resultado` · `V3C-Cobertura` → `src/areas/platform/notifications/pages/BulletinCoveragePage.tsx` | `BulletinCoveragePage.test.tsx` · En teléfono ofrecer detalle de organización sin personas, contenido privado ni direcciones. Mostrar cobertura parcial mientras haya bases en mantenimiento. |
| F4 | F3 | `NT-Responsables` · `V3C-Responsables` → `src/areas/business/communications/pages/BulletinTopicsPage.tsx` | `BulletinTopicsPage.test.tsx` · En teléfono desafío en pantalla propia con reenvío limitado. Cambiar dirección invalida la anterior. Sin suscripción comercial se mantiene la gestión. |
| F5 | F4 | `NT-Comunicado-Lectura` · `V3C-Acuse` → `src/areas/business/communications/pages/BulletinReceiptPage.tsx` | `BulletinReceiptPage.test.tsx` · En móvil ver la última actualización primero. Distinguir lectura personal de acuse institucional. Un segundo responsable ve el acuse ya registrado y la hora. |

## IA, reportes y MCP de la etapa

No se agrega un guardado conversacional en esta etapa. Las operaciones humanas con efectos quedan en su trámite autorizado.

## Verificación de la etapa n5-plataforma

Segmentar activas, suspendidas y cerradas. Publicar un mantenimiento con actualización, resolverlo, simular correos aceptados sin lectura y comprobar que solo el acuse institucional cuenta. Probar sin suscripción.

`scripts/galeria-etapa-n5.mjs` contrasta `Plat-NT-Comunicados`, `Plat-NT-Editor`, `Plat-NT-Resultado`, `NT-Responsables`, `NT-Comunicado-Lectura` y variantes móviles como antecedentes. La referencia visual definitiva es `V3C-Comunicados`, `V3C-Editor`, `V3C-Cobertura`, `V3C-Responsables`, `V3C-Acuse` con sus pares `M-` en las cuatro marcas.

## Relación con otras etapas

- **Espera de verdad:** [N4](../n04-politicas/plan.md), por sus plantillas y su aprobación, y [N3](../n03-correo/plan.md), para el correo. No espera el despliegue: un comunicado lo escribe una persona.
- **Deja:** Comunicación institucional, acuse por organización y control de cobertura independientes de la compra del módulo.

## Cambios al contrato

Vacía.

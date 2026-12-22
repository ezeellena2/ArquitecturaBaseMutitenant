# N5 · Plataforma comunica a organizaciones

_Fecha de origen · 2026-12-15_

**Estado:** pendiente · [V3C aprobada · 23–27](../../diseno/n4-n6.md) · [Programa](../../plan-maestro.md) · [Criterios de corrección](../../trazabilidad.md)

**Spec:** [Spec de n5 plataforma](spec.md)

**Resultado exigido.** Comunicación institucional, acuse por organización y control de cobertura independientes de la compra del módulo.

**Escenario de entrega.** Un incidente institucional mantiene su identidad al cambiar el texto y se resuelve una sola vez. No aumenta el corte y se distinguen omisiones sin personas.

## Forma de trabajo

[Conductor](../../../../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `Application/Services/Platform/PlatformActionGuard.cs`
- `Application/Services/Notifications/OrganizationPendingNotificationSource.cs`
- `Api/Notifications/LiveNoticeStreamAuthorizer.cs`
- `Api/Controllers/Account/NotificationsController.cs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

N4, canal institucional verificable, contactos temáticos y reglas de mantenimiento de E10. Separar la capacidad de recibir avisos de servicio del módulo pago.

- Contrastar el caso «Un incidente institucional mantiene su identidad al cambiar el texto y se resuelve una sola vez.» con las fuentes, los [datos y la conducta](spec.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Cotejar con el [pedido de Diseño](../../diseno/general.md) los 5 elementos de esta tanda y sus pares en teléfono. Comprobar el tablero aprobado, estado alternativo y regreso desde cada enlace. Solo se programa la pantalla aprobada.
- **Riesgo a resolver.** Durante suspensión admitir únicamente seguridad de cuenta, privacidad, avisos legales o facturación esenciales según política. Resolver solo responsables autorizados o canal institucional verificado. Un operador no puede imponer otro destino. Cierre definitivo excluye. Aceptar acuse solo dentro de un acceso permitido.

### K1 · Espera K0 (R) · pendiente

Publicar las **22 operaciones** del [contrato de la spec](spec.md#contrato). La [base común](../../contratos.md) fija tipos, cuotas, privacidad, headers y errores. La siguiente tabla separa las familias de controllers. Dividir cada familia por recurso cuando cambie el permiso o la capacidad.

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Controllers/Platform/PlatformBulletinController.cs` | 12 · `platform.notifications.read`, `platform.notifications.manage` | Operador individual, evidencia y motivo donde corresponda. Sin entrar a una organización desde la transacción. |
| `Api/Controllers/Organization/OrganizationBulletinController.cs` | 10 · `notifications.responsibles.manage`, `notifications.receive`, `notifications.ack` | Disponible sin compra. Probar exmiembro y miembro sin permiso. |

Los contratos van en la carpeta hermana `Contracts` del dueño, por recurso y verbo. Formar `BulletinContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. Comparar con `Api/Controllers/Account/NotificationsController.cs` y `Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs`. Generar OpenAPI y ejecutar `npm run contracts` en el front. La primera prueba de aceptación debe distinguir este resultado concreto. **No aumenta el corte y se distinguen omisiones sin personas.**

#### Contrato y casos dirigidos

B4 vincula desafío, candidato y vencimiento y da la consulta de estado. B7 conserva la revisión del primer acuse y B8 la proyecta a cobertura. F3 y F5 distinguen la revisión reconocida del contenido posterior.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-05A · Primer acuse institucional](spec.md#aceptación-de-contrato) | B1–B3, B6–B9, F3, F5 |
| [AV-05B · Destinatario y verificación](spec.md#aceptación-de-contrato) | B2–B6, F1–F4 |
| [AV-05C · Comunicación institucional separada](spec.md#aceptación-de-contrato) | B2–B7, F1–F5 |

> Contrato N5. Incluí AV-05A, AV-05B, AV-05C en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/notificaciones/etapas/n05-plataforma/plan.md. Completá K0 y K1. Comprobá en particular «5.000 organizaciones con estados mixtos». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

### Límites físicos de esta entrega

Plataforma gestiona publicación y proyección de cobertura. La recepción de servicio se mantiene en el núcleo de Organización. Los operadores no abren una sesión de cliente ni leen su lista de miembros. Los perfiles de envío son los operativos de N3.

**Alcance del 20/12 · AV-05C.** B2–B7, F1–F5 cubren el caso de la spec en contrato, implementación y prueba dirigida. Toda comunicación de Plataforma a organizaciones usa el circuito de boletines. Mantener destinatarios institucionales y revisión N5 separados de avisos internos, diagnóstico de guardia y campañas. Aplicar la [matriz por canal](../../creacion-asistida.md#matriz-de-operación-y-canal) y verificar el [transporte](../../entrega-programada.md) con el productor de esta fase.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `Domain/Notifications/PlatformBulletin.cs` · Modelar incidente, actualización, cierre, vigencia y corte. Separar propósito institucional de comercial | `Domain/Authorization/Role.cs` · `BulletinPlatformBulletinTests.cs` → Resolver impide nuevas actualizaciones ordinarias y no cambia el corte aprobado |
| Pendiente · B2 (R) | B1 | `Application/Services/Platform/BulletinService.cs` · Registrar en catálogo, recursos es/en y seed de los roles de sistema aplicables `notifications.receive`, `notifications.ack` y `notifications.responsibles.manage`. Verificar denegación con cada permiso ausente. Autorizar operador, segmentar por plan, módulo y estado, validar revisión y registrar motivo | `Application/Services/Platform/PlatformActionGuard.cs` · `BulletinServiceTests.cs` → Alta posterior excluida, ausencia de permiso no revela organizaciones |
| Pendiente · B3 (R) | B2 | `Application/Services/Platform/BulletinCoverageService.cs` · Paginar y agregar por objetivo ocultando miembros y direcciones. Exponer pendiente y omisión además de éxito | `Application/Services/Platform/PlatformActionGuard.cs` · `BulletinCoverageServiceTests.cs` → Una dedicada fuera de servicio disminuye cobertura sin bloquear otras |
| Pendiente · B4 (R) | B3 | `Application/Services/Notifications/InstitutionalEndpointService.cs` · Verificar control de canal, caducidad y cuota, reemplazar identidad y revocar el desafío previo | `Application/Services/Platform/PlatformActionGuard.cs` · `BulletinInstitutionalEndpointServiceTests.cs` → Desafío repetido no valida la dirección reemplazante |
| Pendiente · B5 (R) | B4 | `Application/Services/Notifications/TopicResponsibilityService.cs` · Administrar roles y responsables por tema. Revalidar membresía y resolver suspensión por política central | `Application/Services/Platform/PlatformActionGuard.cs` · `BulletinTopicResponsibilityServiceTests.cs` → No se usa lista de dueños como alternativa implícita |
| Pendiente · B6 (R) | B5 | `Application/Services/Notifications/BulletinReceptionService.cs` · Recibir objetivo en el ámbito propio sin suscripción y proyectar contenido mínimo. Usar canal institucional central autorizado cuando la suspensión impide entrar | `Application/Services/Platform/PlatformActionGuard.cs` · `BulletinReceptionServiceTests.cs` → Retiro de Automations preserva avisos de servicio |
| Pendiente · B7 (R) | B6 | `Application/Services/Notifications/BulletinReceiptService.cs` · Registrar primer acuse del incidente y su confirmación recuperable al agregado | `Application/Services/Platform/PlatformActionGuard.cs` · `BulletinReceiptServiceTests.cs` → Corte posterior al commit local no produce otro acuse |
| Pendiente · B8 (R) | B7 | `Infrastructure/Notifications/BulletinTargetReader.cs` · Descubrir por lotes los objetivos vencidos sin iterar todos los espacios ni usar acceso de operador en segundo plano | `Application/Services/Notifications/OrganizationPendingNotificationSource.cs` · `BulletinTargetReaderTests.cs` → Presión de 5.000 objetivos con progreso entre destinos |
| Pendiente · B9 (R) | B8 | `Infrastructure/Persistence/Configurations/BulletinConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `BulletinMigrationTests.cs` → No aumenta el corte y se distinguen omisiones sin personas |
| Pendiente · B10 (R) | B9 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/BulletinIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `BulletinIsolationTests.cs` → Los mensajes siguientes se suprimen y la historia sigue vinculada |
| Pendiente · B11 (R) | B10 | `Application/Services/Notifications/BulletinReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `BulletinCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

**Datos bajo control de la migración.** `PlatformBulletins`, `PlatformBulletinTargets`, `OrganizationNoticeResponsibles`, `VerifiedInstitutionalEndpoints`, `BulletinReceipts`. La primera tarea que use una tabla introduce su mapeo y lector mínimo en la misma unidad compilable. La tarea de persistencia integra las configuraciones, revisa el inventario de tablas, ejecuta la migración y compara el snapshot. Registrar sujetos en la exportación y el cierre y comprobar la purga también en organizaciones suspendidas.

**Trabajo con carga.** Paginar por organización y resolver destinatarios en su propio destino. Una dedicada caída no retiene las demás. Conciliar por objetivo sin transacción distribuida.

**Paso entre versiones.** Dar de alta temas sin completar direcciones por inferencia. Comenzar por una organización de control y cobertura sin envío. Al volver, detener nuevas selecciones y mantener acuses y soluciones del incidente ya abiertos.

> Back N5. Seguí docs/plans/notificaciones/etapas/n05-plataforma/plan.md con el contrato cerrado. Ejecutá B1 a B11 en orden. Hacé fallar el caso «Probar novedad y aviso esencial al destino verificado», implementá y comprobá «Solo se admite el tema esencial sin habilitar sesión suspendida». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

**AV-05C · F1–F5.** Aplicar los [cambios de Diseño](../../diseno/general.md#reglas-de-guardia-de-plataforma) y la [prueba de la spec](spec.md#aceptación-de-contrato) en las tareas indicadas. Aplicar [NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) en los pares indicados en [Pantallas](spec.md#pantallas) y conservar la base en lo demás.

Referencia real para estructura y estados en `src/areas/business/settings/pages/SettingsPage.tsx`. El detalle funcional de cada fila está en [Pantallas](spec.md#pantallas). Usar la estructura del propietario, clientes en `api/`, códigos en `errors.ts`, textos es/en y carga diferida de páginas. Compartir en `shared/` únicamente presentación y contratos neutrales.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| Pendiente · F1 (R) | K1 | `Plat-NT-Comunicados` · `V3C-Comunicados` → `src/areas/platform/notifications/pages/BulletinsPage.tsx` | `BulletinsPage.test.tsx` · En móvil mostrar estado y cobertura. Señalar destinatarios todavía en preparación. Un operador de lectura no recibe acciones de cambio. |
| Pendiente · F2 (R) | F1 | `Plat-NT-Editor` · `V3C-Editor` → `src/areas/platform/notifications/pages/BulletinEditorPage.tsx` | `BulletinEditorPage.test.tsx` · En teléfono dividir selección y revisión. Un cambio de corte, contenido o severidad invalida confirmación. Sin destino válido ofrecer corregir y nunca elegir otros miembros. |
| Pendiente · F3 (R) | F2 | `Plat-NT-Resultado` · `V3C-Cobertura` → `src/areas/platform/notifications/pages/BulletinCoveragePage.tsx` | `BulletinCoveragePage.test.tsx` · En teléfono ofrecer detalle de organización sin personas, contenido privado ni direcciones. Mostrar cobertura parcial mientras haya bases en mantenimiento. |
| Pendiente · F4 (R) | F3 | `NT-Responsables` · `V3C-Responsables` → `src/areas/business/communications/pages/BulletinTopicsPage.tsx` | `BulletinTopicsPage.test.tsx` · En teléfono desafío en pantalla propia con reenvío limitado. Cambiar dirección invalida la anterior. Sin suscripción comercial se mantiene la gestión. |
| Pendiente · F5 (R) | F4 | `NT-Comunicado-Lectura` · `V3C-Acuse` → `src/areas/business/communications/pages/BulletinReceiptPage.tsx` | `BulletinReceiptPage.test.tsx` · En móvil ver la última actualización primero. Distinguir lectura personal de acuse institucional. Un segundo responsable ve el acuse ya registrado y la hora. |

Al completar el primer componente de cada acceso, enlazar la ruta del dueño, consulta, permisos, retorno y caché. Las escenas compartidas se montan en los contenedores de `src/areas/personal/notifications/pages/` y `src/areas/business/notifications/pages/` según su acceso, con pruebas por separado. No cargar páginas de módulos desde layouts. El adaptador de acción se incorpora con su formulario, siguiendo `src/areas/business/roles/assistantActions.ts`.

> Front N5. Tomá docs/plans/notificaciones/etapas/n05-plataforma/plan.md. Con K1 cerrado, resolvé F1 a F5 con los estados descritos en la spec. Mostrá cómo se verifica «Segmentar activas, suspendidas y cerradas. Publicar un mantenimiento con actualización, resolverlo, simular correos aceptados sin lectura y comprobar que solo el acuse institucional cuenta. Probar sin suscripción.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

org_service_bulletins y dataset service_bulletin_coverage limitados al tema propio con resultados por estado. Los cambios de responsables y de canal institucional afectan autorización, por eso se confirma en la pantalla humana. Sin writers sobre identidad, acuse ni Plataforma.

No se agrega un guardado conversacional en esta etapa. Las operaciones humanas con efectos quedan en su trámite autorizado.



Comparar lecturas con `RoleReadSource.cs` y datasets con `FormCatalogDatasetSource.cs`. Declarar filtros en la consulta base, dimensiones y medidas tipadas. Revisar `McpDocumentationTests`, `AssistantActionDeclarationTests` y `CapabilityCoverageTests`. Las rutas H de la spec llevan razón humana y exclusión comprobada sin elevar el máximo histórico.

## Revisión y cierre

**Cobertura B2B y acuse.** Durante suspensión admitir únicamente seguridad de cuenta, privacidad, avisos legales o facturación esenciales según política. Resolver solo responsables autorizados o canal institucional verificado. Un operador no puede imponer otro destino. Cierre definitivo excluye. Aceptar acuse solo dentro de un acceso permitido. Cruzar con el [backlog](../../../../backlog.md) y las [reglas de verificación](../../verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, comunicaciones, remitentes y permisos, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n5-plataforma

Cruzar AV-05A, AV-05B, AV-05C con los resultados de los dos carriles y el [criterio común de aceptación](../../verificacion.md#aceptación-por-etapa). En la copia del corte, reproducir el recorrido de usuario y la pérdida de autoridad o el fallo indicado en la spec. Verificar efectos persistidos y efectos ausentes.

Segmentar activas, suspendidas y cerradas. Publicar un mantenimiento con actualización, resolverlo, simular correos aceptados sin lectura y comprobar que solo el acuse institucional cuenta. Probar sin suscripción.

Comunicar mantenimiento a Delta y Bosque. Probar Delta sin suscripción, Bosque sin responsable, alta tardía, destino institucional reemplazado y dos acuses simultáneos. Verificar que Alicia vea cobertura pero no miembros o contenido privado.

En el front, `scripts/test-e2e-real-n5.mjs` recorre los casos de [Cómo se cierra](spec.md#cómo-se-cierra). `scripts/recorrido-usuario-n5.mjs` y `docs/design/recorridos/n5-plataforma.json` conservan identidad inicial, regreso y resultado. `scripts/galeria-etapa-n5.mjs` contrasta `Plat-NT-Comunicados`, `Plat-NT-Editor`, `Plat-NT-Resultado`, `NT-Responsables`, `NT-Comunicado-Lectura` y variantes móviles como antecedentes. La referencia visual definitiva es `V3C-Comunicados`, `V3C-Editor`, `V3C-Cobertura`, `V3C-Responsables`, `V3C-Acuse` con sus pares `M-` en las cuatro marcas. Cubrir 1440, 390 y 320, con control del quiebre a 768. Verificar contrato y E2E una vez en la copia del corte. Proveedores reales solo con autorización explícita.

## Relación con otras etapas

- **Usa de las anteriores.** [N4](../n04-politicas/plan.md) · Política efectiva, contenido revisado, doble control y simulación aislada utilizables por comunicados y campañas.
- **Deja para las siguientes.** Comunicación institucional, acuse por organización y control de cobertura independientes de la compra del módulo. Consumidores directos [N6](../n06-clientes/plan.md).

## Cambios al contrato

## Para decidir

Producto cerrado según [NOT-048–054 y D1–D7](../../plan-maestro.md#decisiones-y-alcance). Las [ampliaciones visuales](../../diseno/general.md#ampliaciones-del-20-de-diciembre) conservan su propia validación. La validación visual pertenece al lienzo de esta tanda.

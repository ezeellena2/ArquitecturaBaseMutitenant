# Retirar Soporte

Para apagar Soporte en una organización, usá la configuración de módulos. Para quitarlo de la instalación, ensayá el retiro en una copia descartable con una base de prueba. Seguí la [convivencia de versiones](migracion.md) y el [caso SP-11](../plans/soporte/spec-parte-casos.md#aceptación-de-contrato). No alteres bases ni credenciales compartidas.

## Antes del retiro

Apagá las altas y comprobá las entregas pendientes, incluidas las de resultado incierto. Si hay datos, conservá las tablas y coordiná su retención. Las migraciones y el historial de versiones quedan en el repositorio. Ningún código de una versión anterior debe intentar consumir un turno nuevo. La migración inversa rechaza el retiro con datos o turnos activos.

## Desconectar la entrada

1. Deshabilitá el módulo en la organización de prueba. Comprobá que la otra conserve sus permisos. La ausencia de configuración de Jira impide ofrecer el módulo en la instalación. El secreto de la señal se controla aparte.
2. Sacá de `Api/Program.cs` la composición de Soporte y del inventario `docs/despliegue/configuracion.json` sus claves. En `ResourceParityTests.cs` retirale solo el recurso de Soporte al inventario. Eliminá únicamente las carpetas `Modules/Helpdesk/` de Api, Application, Infrastructure y las pruebas de unidad de Application, integración y arquitectura, además de `Domain/Helpdesk/` y `Domain.UnitTests/Helpdesk/`. En las pruebas de integración quitá también `TestFeatures/ChannelQuestions/helpdesk/` y `TestFeatures/AssistantActions/HelpdeskActionScenarios.cs`. En `ReadCapabilityCatalogTests.cs` retirá la composición de Soporte y sus seis claves del catálogo esperado (cuatro de Organización y dos de Plataforma). Retirá los cuatro artículos de Soporte (`helpdesk.*`) de `Infrastructure/Modules/Assistant/Help/Articles/helpdesk/` si sigue instalado el Asistente y la herramienta `helpdesk_create_v1` en la ficha de MCP. Retirá los tres ejemplos de consultas en la ficha de Soporte, regenerá los contratos del Asistente y comprobá que no queden las lecturas ni el reporte. Revisá las referencias a recursos compilados de esos proyectos.
3. En `Domain/Authorization/Permissions.cs` quitá el grupo `Helpdesk` de `OrganizationScoped` y `GrantedByMembership`. En `Domain/Authorization/PlatformPermissions.cs` sacá el grupo `Helpdesk` de `All`. Retirá las claves de ambas áreas y permisos de `Permissions.resx` y `Permissions.en.resx`. Si no hay más permisos por membresía, conservá la colección vacía. Revisá la proyección de `PermissionService.cs` y `DelegationPermissionsResolver.cs` sin cambiar las asignaciones ni los permisos de las demás áreas.
4. Al retirar los roles de prueba de Soporte actualizá solo las expectativas del módulo en `PermissionInclusionsTests.cs`, `PermissionInclusionTests.cs`, `PermissionAuthorizationTests.cs`, `DelegatedAdministrationTests.cs`, `CompaniesTests.cs` y `AssistantAuthorizationTests.cs`. Conservá las pruebas generales de autorización.
5. En el front quitá la importación y la entrada de `helpdeskRegistration` en `src/app/moduleComposition.ts`, la carpeta `src/modules/helpdesk/` y su fila del árbol. En el back retirale la entrada a `LiveNoticeKind` y su caso a `LiveNoticeStreamResult`. Retirá el tema de avisos en vivo `helpdesk` y sus consultas en `src/shared/api/liveNotices.ts`. Conservá la extensión común del menú y del aviso de error. Sin el módulo no se ofrece reportar y sigue disponible «Copiar código».

## Controles que conocen las piezas opcionales

Retirá estas pruebas de consultas de Soporte que dependen del módulo. Conservá las pruebas de los demás canales instalados.

- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/AssistantToolsExecutionTests.HelpdeskParity.cs`

- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/AssistantToolsExecutionTests.Helpdesk.cs`
- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/AssistantToolsExecutionTests.HelpdeskCursor.cs`
- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/AssistantTurnRoomTests.Helpdesk.cs`
- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/HelpdeskChannelHelpTests.cs`
- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/HelpdeskMcpCursorTests.cs`
- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/HelpdeskMcpReadTests.cs`
- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/HelpdeskReportRevocationTests.cs`

- En el front, sacá de `picker-usage.test.ts` el registro de las dos vistas de pedidos. En `AccountsPage.test.tsx`, `AccountPage.test.tsx`, `permissionCatalog.test.tsx` y `src/test/mocks/platformPermissions.ts`, quitá las referencias al permiso `platform.helpdesk.read`, al grupo Soporte y sus traducciones. Al regenerar `assistant-actions.json`, verificá también `assistant-capabilities.json` para que coincidan las acciones disponibles en cada canal.
- Conservá las llamadas parciales en `ExplicitRouteInventoryTests.cs`, `QueueTransportCutoverTests.cs`, `DispatchLocalCutoverTests.cs`, `BackgroundCatalogTests.cs`, `MessagingSchemaDriftTests.cs`, `MembershipPeriodContractTests.cs`, `TenantScopeUsageTests.cs`, `TransactionBoundaryTests.cs`, `AssistantActionContractTests.cs` y `RouteIsolationMatrixTests.cs`. Sus aportes se retiran con el módulo. Actualizá los inventarios de `AccountDeletionParticipantsTests.cs` y `CustomWorkTableTests.cs`.
- En `scripts/despliegue/recuperar-colas.sql` retirá la cola `helpdesk`, el contrato `helpdesk.sync-requests` y la condición que los asocia a una organización. Comprobá la lista con `QueuedMessageRegistrationTests.cs`.
- En `LocalQueueCutover.cs` la familia candidata solo se activa si está instalada. Conservá las migraciones anteriores y el tratamiento de los turnos históricos. Retirá la declaración de trabajos de Soporte del panel junto con el módulo. Conservá el acceso común de otras áreas a `useHelpdesk.ts`, que deja de ofrecer la acción al retirar el registro.

## Actualizar el modelo en la copia descartable

1. Después de quitar el registro y las entidades, compilá la solución. Generá una migración de retiro con los mismos proyectos de inicio y persistencia de la [guía de migraciones](migracion.md). El modelo y su snapshot deben quedar sincronizados.
2. En una base vacía que acaba de agregar `HelpdeskRequests`, verificá que el retiro solo incluya sus cinco tablas. Aplicá en el alta del retiro las operaciones de reversión de `HelpdeskRequests`, incluidas las guardas, las funciones y la ruta. Para la vuelta usá las operaciones originales de alta. Si hubo cambios posteriores en las funciones compartidas, conservá esas versiones y retirá únicamente la rama de Soporte.
3. Ejecutá `dotnet ef migrations has-pending-model-changes` con los mismos proyectos. Levantá una base vacía de prueba y recorré el historial completo. Si quedan pedidos, ajustes, turnos, eventos o una ruta activa, frená el retiro y conservá los datos.

## Verificar en la copia

- Retirá las dos políticas de descubrimiento de Soporte de `RlsPolicyInventoryTests.cs` cuando se retiren las tablas. Retirá las entradas específicas en `AccessDeclarationTests.cs`, `ModuleControllersTests.cs`, `CoreTextsNeutralTests.cs`, `ClosedStageNo501ContractTests.cs`, `CommonPieces.txt`, `CapabilityCoverage/helpdesk.tsv`, `ModuleRemovalGuideTests.cs` y `scripts/tocado/destinos.mjs` con su prueba. En `puertas.mjs` y su prueba eliminá solo la recepción técnica de Jira. Las declaraciones y llamadas parciales de `AddHelpdeskCases`, `AddHelpdeskSeed` e `InstallHelpdeskForAccessChecks` compilan sin la implementación del módulo. En la copia de retiro ajustá el inventario H01 y retirá de `StorageCrossings.txt` los cruces de Soporte y de `BackgroundAvailability.txt` la fila de `helpdesk.daily`. Quitá las cinco filas de Soporte de `TableRetention.txt` y solo la de `HelpdeskSyncRepository.cs` de `RowLockSingleRowList.txt`. La declaración de los dos bloqueos de la migración se conserva con ella. Conservá el resto del inventario. Ajustá [el árbol](../architecture/arbol.md) y [la regla de permisos](../rules/permisos.md).
- Compilá el back y regenerá el contrato del front. Desde el front, ejecutá `npx vitest run src/test/frontend-routes-contract.test.ts` con `UPDATE_FRONTEND_ROUTES=1` para actualizar `docs/contracts/frontend-routes.json` del back. Comprobá que solo salgan las tres rutas de Organización y las tres de Plataforma de Soporte. Repetí la prueba sin la variable y ejecutá las pruebas de aislamiento y del catálogo en la copia.
- Contrastá con el módulo instalado y apagado. En Claude y el Asistente intentá listar, invocar por nombre y terminar una consulta iniciada antes del apagado. La persona no debe recibir datos después de perder acceso. Repetí sin Soporte instalado en ambas organizaciones. El resto de los módulos debe seguir funcionando.

---
title: "Quitar Integraciones de una instalación"
sidebarTitle: "Integraciones"
icon: "plug"
description: "Sacarlas de una instalación y comprobar que lo demás anda."
---

Trabajá en copias descartables de los dos `HEAD` dentro de `.local/`, con una base PostgreSQL vacía y una conexión explícita. Para el retiro físico seguí los resguardos de [quitar WhatsApp](/guides/quitar-whatsapp) y la [guía de migración](/guides/migracion). La puerta funcional de KAN-341 recorre el módulo instalado.

## Composición y datos

1. Quitá de `Api/Program.cs` la composición `AddIntegrations().AddIntegrationsModule().AddIntegrationsApiModule()`, la rama `IntegrationCredentialMiddleware`, `MapIntegrationsMcp()` y los imports del módulo. Restituí `app.UseAuthentication()` en el mismo lugar, para que la autenticación del núcleo siga ejecutándose en todas sus rutas. Quitá las referencias de `ModelContextProtocol.AspNetCore` y `ModelContextProtocol.Extensions.Apps` de `Api/ArquitecturaBaseMultitenant.Api.csproj` y sus versiones centrales si ningún otro canal lo usa. Conservá el catálogo de capacidades, el adaptador neutral de escrituras y la autenticación del Asistente.
2. Quitá el contribuidor `IntegrationsModelContributor` del runtime y del descubrimiento de diseño. Antes de borrar las fuentes, obtené el ID completo de la última migración y generá `DropIntegrations` con EF siguiendo [migración](/guides/migracion). Revisá `Up`, `Down`, `Designer`, el snapshot y el SQL entre ese ID y el nuevo. Conservá intactas las migraciones históricas y sus `Designer`.
3. Soltá primero `FK_Invitations_IntegrationCredential` en `tenant."Invitations"`, creada por SQL en `InvitationIntegrationActor`. Conservá el identificador y el tipo de autor histórico de las invitaciones existentes junto con la compatibilidad con `InviterUserId` nulo. La vista previa de esas invitaciones sigue mostrando el nombre de la organización. Quitá `tenant.list_organizations_with_expired_integration_feedback(timestamp with time zone)`. Las tablas a retirar son `tenant."IntegrationFeedback"`, `tenant."IntegrationCredentialRoles"`, `identity."IntegrationCredentialSecrets"` y `tenant."IntegrationCredentials"`, en ese orden. El retiro elimina las credenciales, sus asignaciones y los comentarios. Coordiná el retiro de `IntegrationFeedbackRetentionDays` de `platform."PlatformSettings"` y de su contrato HTTP después de retirar su consumidor del front, con la secuencia de dos versiones de [migración](/guides/migracion).
4. Revisá que `Down` restituya la estructura y lo que EF no genera por sí solo. Reponé FORCE RLS en las tres tablas de `tenant`, los grants a `mt_app`, los índices GIN de nombre y descripción de `IntegrationCredentials`, los índices parciales de vencimiento de `IntegrationCredentialSecrets`, y la función de descubrimiento con su política, `REVOKE` y `GRANT`. Restituí el índice `IX_Invitations_IntegrationIssuer` y agregá `FK_Invitations_IntegrationCredential` como `NOT VALID` si conservaste invitaciones cuyo autor pertenecía al módulo retirado. Validala sólo si todas las invitaciones referencian una credencial presente. La reversión estructural no restaura las credenciales ni los comentarios eliminados.
5. Retirá `Domain/Integrations`, los árboles `Modules/Integrations` de `Application`, `Infrastructure`, `Api` y tests, y `Domain.UnitTests/Integrations`. Conservá `Application/Resources/Audit*.resx`, los valores persistidos de `AuditActorKind` y `SecurityEventType`, y la clasificación de auditoría de Plataforma para que se puedan consultar los eventos históricos. Retirá las referencias a piezas exclusivas en `docs/rules/modulos.md`, `docs/rules/trabajos-de-fondo.md`, `docs/rules/cuotas.md`, `docs/rules/idempotencia.md` y `docs/despliegue/`. En `docs/rules/modulos-habilitados.md` sacá de «Lo verifica» la línea de `IntegrationCredentialExpiryNoticeTests`. `WithModule` queda si lo usa otro descubrimiento.

## Permisos y referencias externas

En `Api.IntegrationTests/TestFeatures/ChannelQuestions/identity/AssistantDynamicAuthorizationTests.Personal.cs`
y `Api.IntegrationTests/TestFeatures/ChannelQuestions/users/AssistantDynamicAuthorizationTests.Organization.cs`,
retirá la emisión de credenciales y las comprobaciones de MCP. Conservá los casos del Asistente en la aplicación.

Al retirar las guías de Integraciones, quitá únicamente la prueba `Connecting_a_client_is_explained_only_to_the_person_managing_integrations` de `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Assistant/HelpArticleCatalogTests.cs`. Las demás pruebas siguen cubriendo la ayuda de los módulos instalados.

En `Domain/Authorization/Permissions.cs`, sacá `Integrations`, su entrada en `OrganizationScoped` y `IntegrationEffective`. En `Domain/Authorization/PlatformPermissions.cs`, sacá `Integrations`, sus entradas en `All`, `Includes` y `RequiringRecentProof`, y retirales las claves `Area.integrations`, `Area.platformIntegrations`, `Permission.*` y `PermissionDescription.*` a ambos `Permissions*.resx`. En `DropIntegrations` quitá el permiso `integrations.manage` de los roles bajo el alcance RLS de cada organización, preservando los demás códigos, las asignaciones y la generación `t:<organización>:roles`. Retirá de los operadores los códigos `platform.integrations.read` y `platform.integrations.manage`, incluyendo los otorgados por `PlatformOperatorIntegrationPermissions`, que conserva su auditoría histórica.

| Qué queda afuera | Qué hacés |
|---|---|
| `Api/Program.cs` | Aplicá el paso de composición. |
| `Application/Services/Roles/PermissionService.cs` y `Application/Services/Roles/DelegationPermissionsResolver.cs` | Retirá la proyección de permisos para credenciales de integración y sus llamadas a `Permissions.IntegrationEffective`. |
| `ArchitectureTests/ModuleControllersTests.cs`, `ArchitectureTests/TenantScopeUsageTests.cs` | Retirá el registro del módulo en los datos de prueba y las entradas de alcance específicas de `IntegrationCredentialMiddleware`, `IntegrationFeedbackRetentionJob` e `IntegrationCredentialExpirySafetyNetParticipant`. |
| `Application/Services/OrganizationSettings/OrganizationSettingsScreenSource.cs` | Volvé a declarar la pantalla con `Permissions = [Permissions.Settings.Read]`, sin `AnyOfPermissions`, y sacá `integrations.manage` de `AssistantSettingsScreenTests`. Retirá también `business.connections` de la pantalla y de `Help/Articles/business/index.json`, sus dos artículos y la carpeta `Help/Articles/integrations/` con los temas `integrations.*`. |
| `Application.UnitTests/Resources/ResourceParityTests.cs` | El inventario deja de esperar `IntegrationsTexts` al retirar `IntegrationsRegistration`. |
| `Api.IntegrationTests/Hosting/BackgroundCatalogTests.cs` | Retirá el import y las aserciones del job de Integraciones. |
| `Api.IntegrationTests/Tenancy/IntegrationCredentialIsolationTests.cs`, `Api.IntegrationTests/Organization/IntegrationCredentialManagementTests.cs`, `Api.IntegrationTests/Organization/IntegrationRolePermissionTests.cs` y `Api.IntegrationTests/Organization/IntegrationRolePermissionTests.CompanyMembers.cs` | Retirá los tests de gestión y aislamiento y ayudantes exclusivos del módulo. |
| `Api.IntegrationTests/Tenancy/InvitationsTests.cs` | Retirá los escenarios que crean una credencial o invitan por MCP y conservá los escenarios de invitación por una persona. |
| `Api.IntegrationTests/Modules/Forms/FormRecordsTests.Reports.cs` | Retirá `Submission_report_over_mcp_follows_live_record_permissions` y sus auxiliares `IsSubmissionTool` y `SubmissionTool`, que consultan el reporte con la credencial. Sacá también los `using` de `System.Net` y `System.Net.Http.Json` del archivo. |
| `Api.IntegrationTests/Modules/Forms/FormRecordsTests.McpOrigin.cs` y `Api.IntegrationTests/Modules/Forms/FormRecordsTests.McpSearch.cs` | Retirá las pruebas de lectura del origen y de búsqueda de respuestas mediante una credencial MCP. |
| `Api.IntegrationTests/Modules/Assistant/AssistantUsageFinanceTests.cs` | Retirá `A_credential_reads_the_usage_of_its_own_organization_with_its_permission_and_the_module_on`, que lee el uso con una credencial MCP, y los `using` de `Api.IntegrationTests.Modules.Integrations`, `Domain.Auditing` y `Domain.Features`. Conservá los demás casos del uso. |
| `ArchitectureTests/McpDocumentationTests.cs` | Se borra junto con la ficha `docs/features/mcp.md`, que es lo que comprueba. |
| `docs/rules/capas-y-flujo.md` | Al retirar los adaptadores MCP y sus pruebas, quitá las menciones de `McpActionWriterRegistrationTests` y `AssistantActionWriterTests` en «Lo verifica». Conservá el contrato `IAssistantActionWriter`, los escritores de Roles y Usuarios en `Api/AssistantActions` y la regla del servicio único para los canales restantes. Conservá también `ActionSaveInvoker`, `IAssistantActionSaveInvoker`, `AssistantActionsRegistration`, `BindReceipt`, `IntegrationWriteReceipts`, los identificadores históricos `mcp.*` y `ActionWriteReplayContributors.cs` del núcleo. Los demás canales siguen recuperando las confirmaciones de la persona autorizada. |
| `ArchitectureTests/MethodSizeBaseline.txt` | Después de borrar el módulo, borrás las líneas de sus métodos y actualizás las de los métodos compartidos que se achicaron; `MethodSizeTests` dice cuáles. |
| `ArchitectureTests/CommonPieces.txt` | Borrás las filas del módulo y las clases suyas que nombran otras áreas; `CommonPieceIntegrationTests` dice cuáles. En `docs/rules/integrarse-con-lo-comun.md`, cambiás los ejemplos que eran del módulo. |

En el front retirá también `src/mcp-views`, `vite.mcp-views.config.ts`, `scripts/mcp-views*`, el paso `build:views` y sus paquetes de desarrollo. Conservá `src/shared/action-view`, que usa el panel del Asistente, y en el back `HasView`, `AssistantActionReviewResolver` y `AssistantActionViewBuilder`, del núcleo. Borrá las claves `Integrations:Views:*` del inventario de configuración.

En el front retirá `src/modules/integrations` y `integrationsRegistration` de `src/app/moduleComposition.ts`, las referencias de configuración de Plataforma al plazo de comentarios, la presentación de avisos de vencimiento y las entradas exclusivas de la galería y los recorridos. Regenerá OpenAPI con el build y los tipos del front con `npm run contracts`. Aplicá toda la historia con `DropIntegrations` en la base vacía, verificá que el modelo coincida con el snapshot, que las rutas del módulo dejen de responder y que los builds, las suites del núcleo y el ingreso queden en verde.

## Cruce con Soporte

Retirá estas pruebas de consultas de Soporte que dependen del módulo. Conservá las pruebas de los demás canales instalados.

- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/AssistantToolsExecutionTests.HelpdeskParity.cs`
- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/HelpdeskReplyParityTests.cs`

- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/HelpdeskChannelHelpTests.cs`
- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/HelpdeskMcpCursorTests.cs`
- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/HelpdeskMcpReadTests.cs`
- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/HelpdeskReportRevocationTests.cs`

Si Soporte está instalado, retirá `Api.IntegrationTests/Modules/Helpdesk/HelpdeskMcpTests.cs` junto con los preparadores de credenciales técnicas de Integraciones. Conservá las pruebas de acceso de los miembros y de la bandeja de Plataforma.

# Quitar WhatsApp de una instalación

Ejecutá esta receta en una copia descartable de `HEAD` dentro de `.local/`, con una única base propia vacía. El retiro de este módulo se verifica una vez en su etapa: build, tests núcleo e ingreso.

Antes de retirarlo de una instalación con usuarios, cada cuenta cuyo único método disponible sea Phone necesita verificar un método alternativo ([ADR 0033](../decisions/0033-metodos-de-ingreso.md)). Phone, Email, Google y sus puertos pertenecen al núcleo. Apagar `PhoneNumberId` conserva el modelo instalado: no representa una retirada física.

## Preparar la copia y los modelos

Registrá los commits del back y del front. Copiá fuentes, proyectos, migraciones y archivos de referencia del Front que consumen las guardas cruzadas, en un directorio corto propio bajo TEMP. Usá `git archive <commit>` para copiar exclusivamente archivos versionados del corte. Conservá las skills versionadas de `.agents/skills/` que enlazan `AGENTS.md` y las fichas: las guardas del núcleo comprueban esos destinos aun sin módulos. Excluí `.git`, `.local`, `.codex`, configuración privada no versionada de `.agents`, secretos, `bin`, `obj`, `node_modules`, conexiones y directorios de datos. No uses bases productivas. Antes de cualquier borrado/movimiento recursivo en Windows, resolvé cada ruta absoluta y comprobá que sea descendiente del directorio **exacto** de esta copia; usá `Remove-Item`/`Move-Item -LiteralPath` en PowerShell de extremo a extremo, sin espejado con borrado ni pasar rutas a `cmd`.

Prepará una base PostgreSQL descartable vacía y aplicá la historia completa del corte. Conservá temporalmente `Domain/WhatsApp` y las tres carpetas `Modules/WhatsApp` para comparar el snapshot EF anterior con el modelo nuevo. Sólo en la copia, quitá la sentencia WhatsApp de `Api/Program.cs` y excluí temporalmente `WhatsAppModelContributor` de `PersistenceModelContributors.Discover()`. La exclusión debe alcanzar **runtime DI, DesignTime y DatabaseBootstrap**; retirar sólo DI no alcanza. No se incorpora un filtro productivo ni una excepción permanente al núcleo.

Construí y compará las tres vías reales: deben faltar exclusivamente las entidades del contribuidor retirado y conservarse las del núcleo y otros módulos. Desde la E11, WhatsApp declara:

- en `identity` (globales): `WhatsAppContact`, `WhatsAppMessage`, `WhatsAppCodeQuota`, `WhatsAppCodeQuotaIp`, `WhatsAppChannel`, `WhatsAppChannelUsage` y `WhatsAppTemplateState`;
- en `platform`: `PlatformWhatsAppChat`, `PlatformWhatsAppChatMessage`, `PlatformWhatsAppBot`, `PlatformWhatsAppTeam`, `PlatformWhatsAppTeamNotice`, `PlatformWhatsAppTemplate` y `WhatsAppRate`;
- en `tenant` (con RLS de organización): `WhatsAppChat`, `WhatsAppChatMessage`, `WhatsAppCustomer`, `WhatsAppBot`, `WhatsAppTeam`, `WhatsAppTeamNotice`, `WhatsAppTemplate`, `WhatsAppBroadcast` y `WhatsAppBroadcastRecipient`;
- en `engagement` (dato compartido, RLS de partes): `WhatsAppConversationLink` y `WhatsAppLinkedMessage`.

## Generar y revisar una migración nueva

Seguí [migración](migracion.md), dentro de la copia:

```text
dotnet ef migrations add DropWhatsApp --project src/ArquitecturaBaseMultitenant.Infrastructure --startup-project src/ArquitecturaBaseMultitenant.Api --output-dir Persistence/Migrations -- --environment Development --Logging:EventLog:LogLevel:Default None
dotnet ef migrations script <ULTIMA_MIGRACION_DEL_CORTE> <ID_GENERADO_DropWhatsApp> --idempotent --project src/ArquitecturaBaseMultitenant.Infrastructure --startup-project src/ArquitecturaBaseMultitenant.Api --output drop-whatsapp.sql -- --environment Development --Logging:EventLog:LogLevel:Default None
```

Antes de agregar DropWhatsApp, obtené el ID real de la última migración del corte desde `Persistence/Migrations` o con `dotnet ef migrations list --no-connect` usando los mismos proyectos y ambiente. Reemplazá `<ULTIMA_MIGRACION_DEL_CORTE>` por ese ID completo para exportar sólo el retiro; no uses un ID de otro corte ni el de la nueva DropWhatsApp. Generá la migración y Designer por CLI; no escribas el snapshot a mano ni alteres las históricas o sus Designers.

Revisá `Up`, `Down`, snapshot y SQL completos. Sólo se retiran las 25 tablas de esas entidades (`identity.WhatsApp*`, `platform.PlatformWhatsApp*`, `platform.WhatsAppRates`, `tenant.WhatsApp*` y `engagement.WhatsApp*`) con sus relaciones, políticas RLS, índices de búsqueda (`IX_*_Search_*`, creados por SQL) y grants exclusivos. Los permisos `whatsapp.*` y `platform.whatsapp.*` viven en el catálogo del núcleo desde K1 (`Permissions.cs`, `PlatformPermissions.cs`, sus resources y el seed de roles): en la copia se quitan de esos archivos (incluidas sus entradas `Area.*`, `Permission.*` y `PermissionDescription.*` de `Permissions.resx` y `Permissions.en.resx`, a la vez de los catálogos y de los dos `.resx`: [por qué](../rules/modulos.md#lo-verifica)) y DropWhatsApp agrega el SQL que saca esas claves de `tenant."Roles"` y de `platform."PlatformPermissionAssignments"` (las sumó la migración de datos `WhatsAppAttentionPermissions`), con el `SecurityEvent` de los operadores como en aquella. Conservá LoginMethods, cuentas, outbox, Data Protection, legales y todas las tablas de otros módulos. Las columnas durables `ReferenceKind`, `ReferenceId` y `ResponseLocation` de `platform.IdempotencyKeys` son neutrales y permanecen.

Las históricas describen las entidades por nombre y deben compilar sin las clases actuales. Revisá grants/RLS del `Down` nuevo: EF no reconstruye el SQL manual de creación. Si hay reversión estructural, reponé grants `mt_app`, políticas, índices y relaciones pertinentes: desde la E11, `EnableTenantRls` en las nueve de `tenant`, `EnablePartiesRls` en las dos de `engagement` (con su trigger), los grants que tenía cada tabla, los diez `IX_*_Search_*` y, desde la Tanda 17, la exclusión `EX_WhatsAppChannels_WabaId_Owner` de `identity.WhatsAppChannels` (`EXCLUDE USING gist`, con la extensión `btree_gist`, creada por SQL en `AddWhatsAppWabaOwnerExclusion`), que deja una sola organización dueña de cada cuenta de Meta. Comprobalo bajando una base con el `Down` nuevo y comparando su catálogo (RLS, políticas, grants, índices, claves y triggers) con el de una base en el corte. Las claves de permisos no vuelven con el `Down`. El `Down` no recupera datos eliminados. El factory DesignTime tiene un placeholder de localhost para describir el proveedor; todo `dotnet ef database update` requiere `--connection <CONEXION_POSTGRES_DESCARTABLE>` explícita. No uses el placeholder ni una conexión heredada del equipo y no publiques credenciales en logs.

## Retirar fuentes y bindings exclusivos

Después del scaffolding, quitá sólo en la copia:

- `Domain/WhatsApp` y `Modules/WhatsApp` de Application, Infrastructure y Api, incluidas opciones, resources propios, la tabla de tarifas (`Infrastructure/Modules/WhatsApp/ReferenceData`) y sus workers (cola de entrada, retención, «Chats esperando», sincronización de plantillas y difusiones).
- Los artículos de ayuda del módulo, que viven en el árbol del asistente: `Infrastructure/Modules/Assistant/Help/Articles/whatsapp/` y sus entradas `whatsapp.*` de `index.json`, junto con su guarda `ArchitectureTests/Modules/Assistant/WhatsAppHelpArticleTests.cs`, que necesita los dos módulos.
- La excepción de `meta-rates-*.json` en la lista de catálogos generados de `ReferenceDataHardcodeTests`, que nombra solo esa carpeta: el comentario y sus dos condiciones. La lista vuelve a terminar en los cinco catálogos de referencia.
- La línea `EmbeddedResource` de `Modules/WhatsApp` en el `.csproj` de Infrastructure (tarifas). «Chats esperando» no trae plantilla: usa el armado común de avisos del núcleo.
- Las secciones `WhatsApp` de `src/ArquitecturaBaseMultitenant.Api/appsettings.json` (versión de la Graph API, plantillas, países, topes y cola de entrada) y de `appsettings.Development.json` (la cuenta y el número de prueba): sin el módulo nadie las lee.
- `Domain.UnitTests/WhatsApp` y `Modules/WhatsApp` de Application.UnitTests, ArchitectureTests y Api.IntegrationTests. Estos árboles contienen bindings partial de DI, rutas/acceso anónimo, probes de error/cuota, casos Phone de avisos/recuperación y el caso de cambio de países de enlaces. Las otras partes de las clases conservan las pruebas neutrales.
- `Api.IntegrationTests/TestFeatures/WhatsAppBrowser` y sus pruebas exclusivas `WhatsAppBrowserFixtureTests`/`WhatsAppBrowserControlTests`; exclusivamente la rama `--whatsapp-browser` y sus referencias CLR en `tools/ArquitecturaBaseMultitenant.RealE2ESetup/Program.cs`.
- En `tools/ArquitecturaBaseMultitenant.RealE2ESetup/RecorridoHost.cs`, retirás el `using` de `TestFeatures.WhatsAppBrowser`, la llamada `RecorridoWhatsAppModule.Configure(builder)`, la construcción `new WhatsAppFileBridge(...)` y `bridge.TryExecuteAsync(...)`. Conservá `RecorridoHost`, `RecorridoApiHost`, `TestFeatures/Recorrido`, `ApiFactory.ForIsolatedDatabase`, la preparación E7, el certificado efímero, el bombeo de correo y todos los comandos núcleo. Compilá también RealE2ESetup en la copia para comprobar estos bindings.

En la raíz, `.mcp.json` y `.codex/config.toml` registran solo el MCP de Meta (`whatsapp_business_tools`): borrá los dos archivos, o solo esa entrada si les sumaste otros servidores.

**Conservá el ProjectReference de RealE2ESetup a Api.IntegrationTests.** `RecorridoHost`, `ApiFactory` con base externa y `E7Preparation` sostienen el recorrido núcleo Email/Google. Quitá la exclusión temporal del descubrimiento EF: el contribuidor ya no existe y el modelo debe seguir coincidiendo con el snapshot nuevo.

## Lo que usa WhatsApp desde afuera

Con las carpetas del módulo se van sus namespaces, y del catálogo sale su grupo de permisos: lo que queda afuera y los usa deja de compilar. [`ModuleRemovalGuideTests`](../rules/modulos.md#lo-verifica) exige que esta tabla lo nombre. Un test de otro módulo que da por instalado WhatsApp pierde esa parte.

| Qué queda afuera | Qué hacés |
|---|---|
| `Api.IntegrationTests/Features/TenantFeatureMultipleSourcesTests.cs` | Sacás el caso `WhatsApp_policy_without_a_session_reads_every_row_of_its_organization_only`, su ayudante `IsWhatsAppEnabledAsync` y los dos `using` de WhatsApp. |
| `Api.IntegrationTests/Security/IpAddressKeyTests.cs` | En `Each_hasher_counts_an_ipv6_by_its_64` sacás `WhatsAppQuotaIpHasher`, sus dos `Assert` y su `using`. |
| `Api.IntegrationTests/Tenancy/WhatsAppChatContentIsolationTests.cs` y `Api.IntegrationTests/Tenancy/WhatsAppChatRetentionUnreadableAdversarialTests.cs` | Los borrás: prueban el cifrado y la purga de los chats. |
| `Api.IntegrationTests/Modules/Assistant/AiKeyRingWhatsAppInboundTests.cs` | Lo borrás: prueba la cola de entrada de WhatsApp con otro anillo. |
| `Api.IntegrationTests/Modules/Assistant/AssistantProposalTests.cs` | La acción de prueba `Module` usa `WhatsAppFeature.Key` como el módulo apagado. Sin otro módulo con feature por organización, salen esa acción, su propuesta `module` y sus dos comprobaciones, con el `using`. |
| `Api.IntegrationTests/Modules/Assistant/AssistantWorkerActorTests.cs` | Sacás el caso `Org_pending_includes_whatsapp_number_without_payment_method_without_failing_the_turn` y su `using`. |
| `Api.IntegrationTests/Modules/Forms/FormCatalogIsolationTests.cs` | Los contactos de un catálogo salen de WhatsApp: sacás `Contacts_come_from_the_channel_without_numbers_with_the_exact_total_past_200_and_their_tags_as_detail`, `Contact_tag_counts_merge_tags_that_differ_only_in_case`, el ayudante `AddContactsAsync` (y su llamada en `Without_WhatsApp_a_contacts_catalog_is_unusable_with_the_channel_unavailable`), el tramo final de ese caso, que prende WhatsApp, y los tres `using`. |
| `Api.IntegrationTests/Modules/Forms/FormCatalogPermissionTests.cs` | Los contactos de un catálogo salen de WhatsApp: sacás `Contacts_sample_and_preview_without_whatsapp_customers_return_empty_with_restricted_reason_and_succeed_with_it`, el ayudante `AddContactsAsync` y los tres `using` de WhatsApp. |
| `Api.IntegrationTests/Modules/Forms/FormCatalogServiceTests.cs` | En `Sorting_by_status_groups_all_unusable_sources_together_and_matches_unusable_reason` sacás el tramo que prende WhatsApp y lo que depende de él, con su `using`. |
| `Api.IntegrationTests/Modules/Forms/FormRecordsTests.Detail.cs` | El origen de una respuesta sale de WhatsApp: borrás `The_origin_shows_the_conversation_only_with_the_permission_of_its_inbox_and_nothing_without_WhatsApp`, el ayudante `SendFormsAsync` (con su tipo `FormRecordOriginChat`, si queda sin uso) y los `using` de WhatsApp. |
| `Api.IntegrationTests/Modules/Forms/FormRecordRespondentNamesTests.cs` | Los clientes que cargan respuestas son contactos de WhatsApp: en `The_sheet_names_who_left_and_customers_but_not_a_deleted_account_an_unnamed_or_a_foreign_contact` sacás las dos llamadas a `WhatsAppAttentionJourney.EnableAsync`, los contactos y sus comprobaciones (nombres, teléfonos y búsqueda), y dejás las de las cuentas. Borrás `Without_WhatsApp_a_customer_has_no_name_and_the_search_finds_only_accounts`, el ayudante `AddContactsAsync` y los `using` de WhatsApp. |
| `Api.IntegrationTests/Modules/Forms/FormPublicationsTests.cs` y `Api.IntegrationTests/Modules/Forms/FormsContractExamplesTests.cs` | En los dobles de `IStructuredFormChannel`, reemplazás las constantes de `WhatsAppErrors` por códigos de prueba neutrales del canal (o retirás los ejemplos de errores `WhatsApp.Flow.*` si regenerás el contrato sin WhatsApp) y sacás el `using` de `Domain.WhatsApp`. |
| `ArchitectureTests/ModuleLimitControlProbe.cs` | Sacás `ChatRetentionKey`, `ChatRetention`, `ChatRetentionLimit` y su `using`. En `ModuleLimitArchitectureTests` salen la fila `whatsapp.chatRetentionDays` de `Maximums`, los tres `Assert` de WhatsApp del control y la fila `Domain.WhatsApp` de la teoría. Si retirás también el Asistente, seguí [su guía](quitar-asistente.md#lo-que-usa-al-asistente-desde-afuera). |
| `Domain.UnitTests/Common/IdentifierNormalizerTests.cs` | Sacás los `Assert` de `WhatsAppTemplateBase` y `WhatsAppTeamBase`, sus `<see cref>` del resumen y el `using`. |
| `tools/ArquitecturaBaseMultitenant.RealE2ESetup/FormsCommand.cs` | Sacás la orden `contactInbound` (le escribe al número de WhatsApp de la organización), con `ContactInboundAsync` y su `using`. |
| `Api.IntegrationTests/Contracts/Etapa9ContractTests.cs` | Sacás `PlatformPermissions.WhatsApp.Attend` de la condición que exime de la prueba reciente; si retirás también el Asistente, sale ese `foreach` entero. |
| `tools/ArquitecturaBaseMultitenant.RealE2ESetup/Program.cs` y `tools/ArquitecturaBaseMultitenant.RealE2ESetup/RecorridoHost.cs` | Lo de la lista de arriba. |

## Guardas que permanecen

- `ModuleIsolationTests` sigue escaneando assemblies productivos; sus controles sintéticos usan prefijos explícitos y funcionan sin módulos. No agregues whitelists ni Skip.
- `ExplicitRouteInventoryTests`, `RouteIsolationMatrixTests`, `AccessDeclarationTests` e `IdentityAccessTests` comparan listas cerradas; sus partial quitables (`Modules/WhatsApp/IdentityAccessTests.WhatsApp.cs` aporta los lectores globales del módulo) aportan exactamente las entradas del módulo. `WhatsAppHelpArticleTests` vive con la ayuda del asistente: sale con los artículos de WhatsApp, o con el asistente si se quita ese módulo.
- `IActiveMemberPhoneReader` e `IPlatformOperatorDisplayReader` (Application/Infrastructure de identidad) son puertos neutrales del núcleo y permanecen, con sus entradas en `IdentityStorageAccessTests`. `Etapa8ContractTests` conserva Phone sin canal y todo el inventario HTTP E8 del núcleo.
- `OutboxDeletionRaceTests` conserva sus pruebas y `OutboxPrivacyFixture`: reloj 2030-10-08, workers retirados, UoW, locks, cancelación, lease y preservación de Sent, sin seed WhatsApp.
- `PlatformOrganizationPhoneNoticeTests` conserva cuatro casos Email; `PlatformRecoveryDestinationConflictTests`, cuatro Email/Google en es/en y snapshots reales. Phone sale sólo con los partial de WhatsApp. `Support/PendingMethodJourney` y las pruebas Email de posesión permanecen.
- `AccountDeletionParticipantsTests` exige los participantes reales del núcleo y exactamente los módulos instalados, con privacidad e idempotencia. `ResourceParityTests` conserva los managers y placeholders del núcleo más los resources instalados, incluso vacío. `CoreTextsNeutralTests` y `ModuleRemovalGuideTests` quedan sin cambios ([módulos](../rules/modulos.md#lo-verifica)).
- La CSP del SPA pierde los orígenes de Meta con el módulo (`MetaContentSecurityPolicySource` y `WhatsAppContentSecurityPolicyTests`). La validación de fuentes de módulos y `SecurityHeadersTests` permanecen en el núcleo.
- El perfil de cuota `whatsAppWebhook` permanece sin uso en `PlatformRateLimits`, en las opciones `RateLimiting` y en el contrato de la configuración de Plataforma: los doce perfiles son cerrados (E9). Con el módulo salen la metadata del webhook (`[RateLimit]` y `WhatsAppWebhookRateLimitRejectionAttribute`) y su caso en `WhatsAppWebhookTests`.
- `RolePermissionCacheIsolationTests` conserva key legacy/current, invalidación de `roles.manage` y RLS entre organizaciones. La guarda privada de `AssistantPersistenceModelTests` permanece en núcleo; sólo el mapa concreto instalado está en `Modules/Assistant`.

El build regenera OpenAPI sólo en la copia. Ajustá allí las referencias documentales a lo retirado, que `HarnessTests` encuentra: los tests exclusivos que nombran las fichas (en `docs/operations/configuracion.md`, los de arranque, plantillas, webhook y cola de entrada, con el párrafo de la cola) y el ejemplo «Webhook y outbox» de `docs/rules/modulos.md`, cuyos archivos modelo son de WhatsApp. Conservá las referencias del Front que necesitan las guardas cruzadas, sin editar el Front compartido. Los hosts mantienen Google deshabilitado por defecto y operador sintético de `UseDevelopmentTestOwner`; los tests Google fijan sus opciones propias.

## Verificación final de Integración

Corré build, suites núcleo y `has-pending-model-changes`. Aplicá Drop a la base ya migrada y toda la historia con Drop en la vacía. En ambas verificá Email, Google, registro personal/empresarial, legales, recuperación y gestión de métodos; cero rutas/capacidades/canales WhatsApp y Phone no disponible. Compará las tres vías EF y verificá que el otro contribuidor no se aplique dos veces ni pierda tablas.

El retiro no relaja permisos ni guardas de los módulos que permanecen. Las salidas quedan en .local/ y en el plan se registra sólo la tabla final.

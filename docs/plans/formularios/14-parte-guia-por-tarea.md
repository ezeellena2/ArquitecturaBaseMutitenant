# E14 · Formularios: guía por tarea (spec, parte)

**Estado:** cerrado · se cerró el 2026-12-04, con el código listo, con la [spec de la E14](14-formularios.md), de la que es parte; ella dice cómo se cerró y qué falta verificar. Es la §18: lo común y las tareas del contrato y del back del plan, que se retiró al cerrar y queda en la historia de git, con sus archivos, su molde, su test y lo que no se hace. Las del front están en la [§19](14-parte-guia-front.md). Cada tarea es una subtarea de KAN-192 en Jira, con el mismo texto.

## 18. Guía por tarea

### 18.1 Lo que vale para todas

**Qué se comprobó el 2026-12-03** (back `2bf9eb77`, front `3bc0e512`):
- de la E14 no hay nada programado: ni `FormDefinition` en el back ni `FormsPage` en el front;
- existe todo lo que la E14 espera de la base, la E12 y la E13 (la lista de K0 del plan), salvo las dos piezas que crea la E14: `OrganizationWhatsAppConversationsControllerBase` e `IAccountCultureReader`;
- los tableros que el plan daba por redibujar (traspaso 18, tanda 2) ya están aprobados en el lienzo v186 (decisión 285), así que ninguna tarea espera al lienzo;
- `ServiceDependencyBudgetTests` no existe: el tope de dependencias de un servicio lo controla `ApplicationServicesTests`.

**Abreviaturas:** `D/`, `A/`, `I/`, `P/` son `src/ArquitecturaBaseMultitenant.{Domain,Application,Infrastructure,Api}/` del back; `T/` es `tests/ArquitecturaBaseMultitenant.`; `F/` es `../ArquitecturaBaseMutitenantFront/`.

**Cómo se trabaja cada tarea:**
1. **Antes:** mirá `git log --grep "Tarea: 14-formularios/<id>"`; si ya tiene commit, no se repite. Pasá su subtarea de Jira a «In Progress».
2. **Leé** la tarea en el plan, las secciones de la spec que nombra, las fichas de sus premisas y el `AGENTS.md` de cada carpeta que tocás.
3. **Programá** copiando la estructura del molde («Copia»). Escribí primero el test dirigido en rojo y después el código, hasta el verde.
4. **Probá** solo lo tuyo:
   - en el back, `node scripts/arneses/verificar.mjs --sin-build --proyecto <Proyecto> --clase <Clase>`, o con `--integracion --clase <Clase>` si es de integración, y al final `dotnet build ArquitecturaBaseMultitenant.slnx` sin advertencias;
   - en el front, `node scripts/verificar.mjs --archivos <tests>`, `npx tsc -b` y `npx oxlint <archivos tocados>`.
5. **Commiteá** en `main`, solo tus rutas: `git commit -m "feat(forms): <qué hace>" -m "Tarea: 14-formularios/<id>" -m "Jira: KAN-<n>" -- <rutas>`.
6. **En Jira:** comentá el commit y los tests que pasaron, y pasá la subtarea a «In Review». Nunca a «Done»: eso lo hace Claude en «Código listo» (KAN-248).

**Estas subtareas no van con el skill `ticket`:** son tareas de un plan aprobado. No llevan el análisis largo ni el PR propio de un ticket suelto. Van con la forma de trabajo de la etapa, que está en «Forma de trabajo» del plan y en `.local/antigravity/desarrollo.md`:
- cada tarea se evalúa antes de programarla, se avisa lo que se encuentra y se commitea en `main`, sin push;
- cada bloque sale en su PR, que el usuario revisa y mergea en GitHub (decisiones del usuario del 2026-12-03).

**Orden:** primero K0 y K1. Después van dos carriles a la vez, uno por repo: el back de B1 a B12, cada una después de la anterior; el front de F1 a F9, que arranca con K1 commiteado. Las tres tareas sueltas del front (P1 a P3) van antes de F2. Las del back están acá, en la §18.3; las del front, en la [§19](14-parte-guia-front.md).

**Premisas comunes** (las reglas de `AGENTS.md` y de `docs/rules/`, con el test que te frena):
- **Capas y helpers** ([capas-y-flujo](../../rules/capas-y-flujo.md), [duplicacion](../../rules/duplicacion.md)): Controller → `I<X>Service` → `<X>Service` → repositorio o reader. Un helper lleva un sufijo de la lista cerrada. Antes de escribir un método `private` para parsear, validar o paginar, buscá la pieza en `D/ValueObjects/`, `D/Common/`, `A/Common/` e `I/`. Te frenan `ApplicationServicesTests` (hasta 8 dependencias de negocio por servicio), `DuplicateCodeTests` y `ModuleIsolationTests`, que impide que el núcleo nombre `*.Modules.Forms`.
- **Guardado** ([guardado](../../rules/guardado.md)): una `ExecuteInTransactionAsync` por método público que escribe; adentro, locks, lecturas, reglas y escrituras; después del commit, la caché y los logs. **Nada de Meta adentro de una UoW:** el estado `InFlight` se commitea antes de cada llamada. Te frena `TransactionBoundaryTests`, que no se amplía.
- **Errores** ([result-y-errores](../../rules/result-y-errores.md)): `Result` con `<Entidad>Errors` y código `Area.Entidad.Motivo`, con los textos es y en de [«Textos de los errores»](14-parte-premisas-criterios-y-acciones.md#textos-de-los-errores).
- **Accesos** ([multitenancy](../../rules/multitenancy.md), [permisos](../../rules/permisos.md)): `[Access(Business)]`, `[FeatureGate("forms")]` y `[HasPermission]`. El tenant sale del claim, nunca se setea a mano, y lo de otra organización responde 404. Te frenan `AccessDeclarationTests`, `ExplicitRouteInventoryTests` y los `*IsolationTests`.
- **Concurrencia e idempotencia** ([concurrencia](../../rules/concurrencia.md), [idempotencia](../../rules/idempotencia.md)): el `PUT` de un borrador pide `version` y responde 409; cada `POST` con 201 o 202 lleva `[Idempotent]`; un trabajo de fondo corre una vez entre copias, con lease o `FOR UPDATE SKIP LOCKED`.
- **Tiempo y números** ([fechas-y-zonas](../../rules/fechas-y-zonas.md), [numeros-y-moneda](../../rules/numeros-y-moneda.md)): `TimeProvider`, `DateTime` UTC con sufijo `Utc` y `decimal`, nunca `double`. `BannedSymbols.txt` rompe el build.
- **Textos** ([textos-y-traducciones](../../rules/textos-y-traducciones.md)): todo en resx es y en, con voseo, y nunca «tenant». Los del sistema que llegan por WhatsApp salen de los recursos de WhatsApp, en el idioma de la cuenta; el contenido del formulario es de la organización y no tiene idioma (35). Te frenan `ResourceParityTests`, `PermissionTextsTests` y `CoreTextsNeutralTests`.
- **Logs** ([logs](../../rules/logs.md)): `[LoggerMessage]` y `OperationLog.RunAsync` en cada método público de un servicio. Nunca el `flow_token`, los valores de una respuesta, el texto de un mensaje ni un teléfono completo.
- **Datos y dos versiones** ([persistencia-ef](../../rules/persistencia-ef.md), [auditoria](../../rules/auditoria.md), [datos-personales](../../rules/datos-personales.md), [migración](../../guides/migracion.md)): cada tabla se clasifica (privada `ITenantOwned` con su helper RLS), se audita y declara su purga. Se agrega antes de borrar (ADR 0060). Una migración por vez, y después `ModelSnapshotTests`.
- **Carpetas nuevas:** cada una con su `AGENTS.md` de una a tres líneas, su `CLAUDE.md` con `@AGENTS.md` y su fila en `docs/architecture/arbol.md`. Te frena `HarnessTests`.
- **Front** (`F/docs/rules/`: `datos-y-api`, `formularios`, `paginado-y-listados`, `pantallas-y-ui`, `accesibilidad`, `responsive`, `errores`, `formatos`, `textos-y-traducciones` y `tests`): tipos generados y zod estricto, TanStack Query, `shared/format`, i18n con paridad, axe, y cada estado del tablero (§9). Las piezas son las de `F/src/shared/ui/`: `Page` (con `tabs`), `FilterBar`, `Picker`, `ConfirmDialog`, `InfoTip`, `PageLoading`, `FormSkeleton` y `DetailGrid`. Con la app levantada no se edita `F/src`.
- **Lo que manda sobre la spec:** el tablero del lienzo (`F/docs/design/lienzo/<Tablero>.dc.html`) en su última versión aprobada. Si un tablero contradice las decisiones 261 a 264 o la 275, manda la decisión. La 285 (2026-11-26) ajusta pantallas de la E14:
  - enviar un formulario abre sin uno elegido, y la pieza trae de a 20 y muestra solo el nombre;
  - en el editor, la fila de una pregunta no lleva el catálogo ni sus detalles, y el tipo puede ocupar dos renglones;
  - un problema de todo el formulario se rotula «En WhatsApp»;
  - la fila de un envío revisado sigue diciendo «Sin confirmar»;
  - el máximo de la plataforma para contestar va de 1 a 168 horas, y si baja por debajo de lo que guardó una organización, el error aparece al editar;
  - los datos de un valor de catálogo en la respuesta se rotulan «Código», «Detalle» y «Catálogo»;
  - en Catálogos, la tarjeta lleva de dónde salen, quién lo usa y el estado, y «Lo usan» ordena solo desde su encabezado.
- **Dudas:** una técnica la decidís vos, y la anotás en «Cambios al contrato» del plan si toca el contrato, o en una línea del plan si no. Una de producto se pregunta de a una, con la opción recomendada primero. Una tarea bloqueada se saltea y se anota.
- **Fuera de la E14:** lo de «No entra» de la §1 (Respuestas, Tablero, baja de Flows, fotos, reglas, biblioteca, asistente, límites por plan) y las acciones del asistente (§17).

### 18.2 Orden y dependencias

| Tarea | Repo | Espera a | Jira |
| --- | --- | --- | --- |
| K0, K1 | back | — | subtareas de KAN-192 |
| B1 → B12 | back | K1, y cada una a la anterior | subtareas de KAN-192 |
| P1, P2, P3 | front | nada | tareas sueltas del épico KAN-9 |
| F1 → F9 | front | K1 (F1 corre `npm run contracts`); F8 y F9 leen rutas de B8 a B10, con MSW mientras tanto | subtareas de KAN-192 |

### 18.3 Las tareas del contrato y del back

#### K0 · Confirmar lo que dejaron la base, la E12 y la E13

**Qué pasa.** La E14 se apoya en piezas de las etapas anteriores, y un nombre que cambió hace nacer mal el contrato. Prioridad alta: bloquea K1.

**Cómo verlo.** El 2026-12-03 estaban todos los nombres de la lista K0 del plan. Hay tres matices:
- `notifications` del front no está en ningún `registration.ts`: el campo existe en `F/src/shared/modules/types.ts:142` (`ModuleNotificationKind`), los avisos del núcleo están en `F/src/layouts/notifications/kinds.ts`, y Forms es el primer módulo que lo usa;
- las dos fichas que nombra F3, de formularios y de paginado y listados, son del front: `F/docs/rules/formularios.md` y `F/docs/rules/paginado-y-listados.md`;
- `WhatsAppConversationsControllerBase` la heredan hoy tres controllers de `P/Modules/WhatsApp/Controllers/OrganizationWhatsAppCustomerConversationsController.cs`: Clientes, Internos y Plataforma.

**Dónde está.** Plan, sección K0; spec §12.

**Qué hacer.**
1. Releé con `rg` cada nombre de la lista K0 contra el `HEAD` del momento.
2. Si alguno difiere, anotá el nombre real en «Cambios al contrato».
3. Si no difiere ninguno, anotá «K0 (<fecha>, <commit>): sin diferencias».

**Qué no hacer.** No programes ni renombres piezas de etapas anteriores.

**Cómo se comprueba.** `node scripts/arneses/arnes.mjs alinear-etapas --detectar` sin hallazgos de la E14, y la línea en «Cambios al contrato». Commit: `docs(formularios): K0 de la E14`.

#### K1 · Publicar el contrato de la E14

**Qué pasa.** El back y el front arrancan en paralelo solo cuando el contrato está publicado. Prioridad alta: bloquea B1 y F1.

**Cómo verlo.** `rg "forms.publish" src` no da nada, y `docs/contracts/openapi.json` no tiene `/api/organization/forms`.

**Dónde está.**
- `D/Authorization/Permissions.cs` (clase `Forms`) y `Permissions.resx` y `.en.resx`;
- `D/Forms/*Errors.cs` y `D/WhatsApp/WhatsAppErrors.cs`;
- `P/Modules/Forms/Controllers/BusinessFormsController.cs` (nuevo), `BusinessFormCatalogsController.cs` y `P/Modules/Forms/Contracts/`;
- `P/Modules/WhatsApp/Controllers/OrganizationWhatsAppConversationsControllerBase.cs` (nuevo) y `WhatsAppAttentionHttpContracts.cs`;
- `A/Modules/Forms/Models/`;
- `I/Persistence/Migrations/<fecha>_SystemRoleFormsPermissions.cs`;
- `docs/contracts/openapi.json` y `docs/rules/permisos.md`.

Copia el K1 de la E12 (`git show 8d48eb53`) y el de la E13 (`7bdf89e6`); la migración, de `20261010203618_SystemRoleAssistantPermissions.cs`.

**Qué hacer.**
1. **Permisos:** `forms.read`, `forms.manage`, `forms.publish`, `formrecords.create` y `formrecords.read`.
   - `forms.manage` y `forms.publish` incluyen `forms.read` (`Includes`). Los pares van en `T/Domain.UnitTests/Authorization/PermissionInclusionsTests.cs` y en «Hoy:» de `docs/rules/permisos.md`, en el mismo commit.
   - Los textos son los del plan (K1). Los de `forms.read` y `formrecords.read` salen de la §2 de la hoja de ruta, recortados a lo que existe.
   - Las áreas son `Area.forms` («Formularios», *Forms*) y `Area.formrecords` («Respuestas», *Responses*).
   - El Dueño recibe los cinco en el seed y en la migración.
   - `forms.publish` y `formrecords.create` se suman a `CatalogPermissionCodes` de `CoreTextsNeutralTests`.
2. **Errores:** los códigos de la §4 en sus clases (§8), con sus textos es y en.
3. **Rutas:** las de la tabla K1 del plan, que responden 501 hasta su tarea, cada una con su permiso, `[Idempotent]` donde dice y `[ResponseVersion("Version")]` en el `PUT` del borrador. `used-by` va en `BusinessFormCatalogsController`.
4. **WhatsApp:** nace `OrganizationWhatsAppConversationsControllerBase` (abstracta, hereda `WhatsAppConversationsControllerBase`), con `GET` y `POST {id}/forms`. Clientes e Internos pasan a heredarla; Plataforma no.
5. **Contratos y modelos:** los de la §5 y la §7 con los seis cambios del plan. Cada lista anidada declara su tope en `GrowingCollectionContractTests`.
6. **Cierre:** el build regenera `openapi.json`. Avisá al front que corra `npm run contracts`.

**Qué no hacer.**
- Nada de lógica ni de front.
- Ninguna cuota propia.
- Sin `[Idempotent]` en los `POST` que responden 200 (`publication-checks`, `check`, `resolution` y `discard`).

**Cómo se comprueba.** `PermissionInclusionsTests`, `PermissionTextsTests`, `ResourceParityTests`, `CoreTextsNeutralTests`, `AccessDeclarationTests`, `ModuleControllersTests`, `GrowingCollectionContractTests` y, de integración, `ExplicitRouteInventoryTests`; el build sin advertencias.

#### B1 · Dominio y tablas de Forms

**Qué pasa.** Sin entidades ni tablas no hay formularios, versiones, publicaciones ni respuestas. Prioridad alta: bloquea de B2 a B12. Riesgo de datos.

**Cómo verlo.** `rg "class FormDefinition" src` no da nada.

**Dónde está.**
- `D/Forms/`: `FormDefinition`, `FormDefinitionState`, `FormVersion`, `FormPublication`, `FormPublicationWork` (esquema `platform`), `FormRecord`, `FormRecordValue`, `FormQuestionType` y `FormDraft`;
- `I/Modules/Forms/Persistence/Configurations/`, una configuración por entidad, registradas en `FormsModelContributor`;
- las claves nuevas en `A/Interfaces/Persistence/UniqueKeys.cs`;
- `I/Persistence/Migrations/<fecha>_FormDefinitions.cs`, con los índices de la §3 y `platform.FormMetaCallCounters`.

Copia `D/Assistant/AssistantOrganizationSettings.cs`, `D/Assistant/AssistantTurnWork.cs`, `I/Modules/Assistant/Persistence/Configurations/` y `20261010011328_AssistantModule.cs`.

**Qué hacer.** El modelo de la §3 y las reglas de la §4: identidades de campos y opciones, el prefijo con su formato y su bloqueo al publicar, la numeración en `FormDefinitionState` y las transiciones de `FormPublication`. Cada tabla de la organización es `ITenantOwned`, con su helper RLS.

**Qué no hacer.** Sin columnas de tenant seteadas a mano, sin formularios sembrados (§11) y sin `double`.

**Cómo se comprueba.**
- `T/Domain.UnitTests/Forms/`:
  - un tipo cambiado da una identidad nueva;
  - pasar de «elegir una» a «elegir varias» también, y cambiar el rango la conserva;
  - el prefijo;
  - las transiciones;
  - la numeración.
- De integración: el RLS de cada tabla, la migración hacia arriba y hacia atrás, y `ModelSnapshotTests`.

#### B2 · Puertos neutrales de Forms y WhatsApp

**Qué pasa.** Forms y WhatsApp se hablan solo por cuatro puertos del núcleo, que tienen que andar apagados si falta un módulo. Prioridad alta: bloquea B3 a B10.

**Cómo verlo.** `rg "IStructuredFormSource" src` no da nada.

**Dónde está.**
- `A/Interfaces/Integrations/StructuredData/`: `IStructuredFormSource`, `IStructuredFormChannel`, `IStructuredRecordSink` e `IStructuredRecordSource`, con las firmas de la §7;
- sus modelos en `A/Models/StructuredData/`;
- `I/StructuredData/Disabled*.cs`, registradas con `TryAdd`.

Copia `IStructuredContactSource.cs` y `DisabledStructuredContactSource.cs` (E12).

**Qué no hacer.** Ningún nombre de formulario ni de WhatsApp en los puertos, y nada de lógica en las apagadas.

**Cómo se comprueba.** Un test por implementación apagada (no disponible y vacía) y `ModuleIsolationTests`.

#### B3 · Crear y guardar el borrador

**Qué pasa.** La lista «Formularios», el alta, el detalle y el borrador responden 501. Prioridad alta.

**Cómo verlo.** `GET /api/organization/forms` responde 501.

**Dónde está.**
- `A/Modules/Forms/Interfaces/Services/IFormDefinitionService.cs` y `Services/FormDefinitionService.cs`, con sus helpers `FormPrefixResolver` y `FormDraftEditor`;
- `IFormDefinitionRepository`, `IFormReader` y sus implementaciones en `I/Modules/Forms/Persistence/`;
- los `*Request` y `*Validator` de la lista, el alta y el borrador;
- las cuatro rutas de `BusinessFormsController`.

Copia `AssistantConversationService.cs` y `I/Persistence/Readers/RoleReader.cs`.

**Qué hacer.**
1. Los flujos de la §6: crear con el primer borrador y, sin `prefix`, uno libre que propone el servidor.
2. Guardar con `version` y 409. Las preguntas nuevas viajan sin `fieldId` y vuelven en el mismo orden.
3. Los títulos `{titleId?, text, start}` (T24) y «elegir varias» con su rango.
4. La lista con `sort` (264) y `filter-counts` (262).

**Qué no hacer.**
- Guardar sin cambios no emite identidades ni audita preguntas: solo escribe `ModifiedAtUtc`.
- Una respuesta o una publicación que termina en el medio no da un 409 falso.

**Cómo se comprueba.** `FormDefinitionsTests` (integración):
- 401, 403, feature apagada (404), validación, 409, idempotencia y paginado;
- «elegir varias» y los títulos;
- guardar sin cambios.

También los unitarios de los validadores, `SearchIndexTests` y `SortIndexTests`.

#### B4 · La pregunta de catálogo y «Lo usan»

**Qué pasa.** Una pregunta no puede tomar sus opciones de un catálogo de la E12, y un catálogo no dice qué formularios lo usan. Riesgo de permisos.

**Cómo verlo.** `GET /api/organization/forms/catalogs/{id}/used-by` responde 501.

**Dónde está.**
- `catalogId` y `presentation` en el borrador (§6b);
- el helper `A/Modules/Forms/Services/FormOfferBuilder.cs`;
- lo que se suma a `FormCatalogService.cs` (E12) y a `FormCatalogFieldEditor.cs` (E13): `usedByCount`, `inUse` y `usedIn`; `Forms.Catalog.FieldInUse` (409, con `uses` y `forms[]`, nulo sin `forms.read`), e `ItemInUse` con `uses: records`;
- la ruta `used-by`.

Copia el `uses: options` de la E13.

**Qué hacer.** La oferta trae una fila más que el tope para saber si se pasa, y corta los nombres con `FormOptionTitle`. Lo que se usa se lee con `IFormReader` sobre el índice de `FormRecordValues`.

**Qué no hacer.** No traigas todo el catálogo para quedarte con poco, ni digas qué formularios lo usan a quien no tiene `forms.read`.

**Cómo se comprueba.**
- Los cinco problemas de la oferta y los nombres largos (unitarios);
- `FieldInUse` con y sin `forms.read`, `uses: records` y `used-by` en su segunda página;
- volumen: 10.000 opciones y 20 campos, con `EXPLAIN`.

#### B5 · Comprobar, publicar y el worker de publicación

**Qué pasa.** No se puede publicar un formulario. Prioridad alta. Riesgos: Meta, trabajos de fondo y cuotas por alcance.

**Cómo verlo.** `POST /api/organization/forms/{id}/publications` responde 501.

**Dónde está.**
- `IFormPublicationService` y `FormPublicationService` (`CheckAsync`, `ClaimAsync`, `CompleteAsync`, `ResolveAsync` y `DiscardAsync`, §6, punto 4);
- el helper `FormVersionCreator`, con el `ContentHash` canónico;
- `IFormPublicationRepository` con `ListReadyAsync`;
- `I/Modules/Forms/FormPublicationWorker.cs` y `FormPublicationNotificationSource`;
- las rutas de publicar, consultar, «Salió» y «No salió» y descartar.

Copia `AssistantTurnService.cs`, `AssistantTurnWorker.cs` y `AssistantTurnRepository.ListReadyAsync`.

**Qué hacer.**
1. **El worker:**
   - entra con `ExecutionActor`;
   - no toma una publicación con `forms` apagada para su organización (`IFeatureService` con el actor; 0069 §5);
   - recibe `IEnumerable<IKeyRingReadiness>` y, como `WhatsAppTemplateSyncWorker`, no toma nada si uno dice que no (nunca `AiKeyRingReadiness`).
2. **El tope de consultas a Meta** es por organización y se cuenta en `FormMetaCallCounters` entre copias (429 `Forms.Meta.TooManyCalls`).
3. **La campana:** `formPublicationFailed` llega a quien tiene `forms.publish`.

**Qué no hacer.** Ninguna llamada a Meta dentro de una UoW, ni dos publicaciones abiertas por definición (`UniqueKeys.FormPublicationOpen`).

**Cómo se comprueba.** Con un canal de prueba:
- `Published`, `Uncertain`, `Failed` y `RequiresReview`;
- «Salió», «No salió» y `NotResolvable`;
- descartar una `Unconfirmed`, `NotDiscardable` e `InProgress` con el id;
- `DraftChanged`, la misma clave, la 103 y sin `forms.publish`;
- una copia con otro anillo no toma (copia `AiKeyRingWhatsAppInboundTests`);
- el tope por organización no frena a otra;
- la campana.

#### B6 · El Flow en Meta

**Qué pasa.** No hay quien arme ni publique el Flow de una versión en cada cuenta de WhatsApp Business. Prioridad alta. Riesgos: Meta y datos.

**Cómo verlo.** `rg "WhatsAppFlowBuilder" src` no da nada.

**Dónde está.**
- `A/Modules/WhatsApp/Services/WhatsAppFlowBuilder.cs`: el perfil `flow-static-7.3-r9` de la §14, `Check`, el nombre del Flow (165) y el patrón del número con la coma primero (O29);
- `D/WhatsApp/WhatsAppFlowBinding.cs`;
- `IWhatsAppFlowPublicationService` y su servicio;
- `IWhatsAppFlowClient` e `I/Modules/WhatsApp/WhatsAppFlowClient.cs` (141006 es `AccountUnavailable`);
- `WhatsAppStructuredFormChannel.cs`, que implementa `IStructuredFormChannel`;
- `<fecha>_WhatsAppFlowBindings.cs`.

Copia `WhatsAppTemplateClient.cs`, `WhatsAppTemplateIssuer.cs` y `20261014031304_WhatsAppInboxes.cs`.

**Qué no hacer.**
- Ningún texto fijo con «,]» o «,}», y ningún `data` vacío.
- Ningún POST sin `InFlight` commiteado antes.
- Sin Meta real: los tests usan un cliente falso.

**Cómo se comprueba.**
- Cada componente y sus límites, medidos en UTF-16;
- un test que recorre el JSON armado y falla con «,]» o «,}»;
- 2xx, 4xx, 5xx, 429, tiempo vencido y Create sin id;
- ante una duda, se verifica.

#### B7 · La vista oficial del Flow

**Qué pasa.** «Ver vista oficial» no tiene enlace. Riesgo de Meta.

**Cómo verlo.** `GET /api/organization/forms/{id}/versions/{versionId}/preview` responde 501.

**Dónde está.**
- `GetPreviewAsync` en Forms;
- `A/Modules/WhatsApp/Services/WhatsAppFlowPreviewLinkBuilder.cs` (§6, punto 5);
- la ruta, con `no-store`.

**Qué hacer.** El tope de 30 s da `WhatsApp.Flow.PreviewUnavailable` (503). Lleva las primeras 20 opciones activas y ninguna sin `formcatalogs.read`, con `interactive`, `navigate` y la primera pantalla, sin `debug`, y hasta 6000 caracteres escapados.

**Qué no hacer.** No cambies la CSP: ya permite `https://*.facebook.com` (`MetaContentSecurityPolicySource.cs`).

**Cómo se comprueba.** Los unitarios de la §10 (una opción con `%` y Meta que no contesta) y `WhatsAppContentSecurityPolicyTests` con `https://business.facebook.com`.

#### B8 · Mandar un formulario desde el chat

**Qué pasa.** En un chat de Internos o de Clientes no se puede mandar un formulario. Prioridad alta. Riesgos: Meta, datos y permisos.

**Cómo verlo.** `POST /api/organization/whatsapp/internal/conversations/{id}/forms` responde 501.

**Dónde está.**
- `IWhatsAppFormSendService` y `WhatsAppFormSendService` (con `ProtectedOffer`);
- `D/WhatsApp/WhatsAppFlowSession.cs` (con `SentAtUtc`) y `<fecha>_WhatsAppFlowSessions.cs`, con la excepción de la 0060 de T27 anotada;
- `FormStructuredSource`, la variante Flow de `WhatsAppCloudClient.BuildPayload` e `I/Identity/IAccountCultureReader` (sumalo a `IdentityAccessTests` e `IdentityStorageAccessTests`);
- las dos rutas en `OrganizationWhatsAppConversationsControllerBase`.

Copia `WhatsAppConversationService.SendAsync`, `WhatsAppReplyIssuer.cs` y `I/Identity/ActiveMemberPhoneReader.cs`.

**Qué hacer.**
1. **El tiempo para contestar (270):**
   - `WhatsAppModuleLimitContributor` suma `whatsapp.flowSessionHours` (`Count`, 24 de entrada, mínimo 1) con su máximo `MaxFlowSessionHours`, que lee de `WhatsAppPlatformSettingsRow`, como `MaxOrganizationChatRetentionDays`;
   - `FlowSessionHours` va en `WhatsAppOrganizationSettings` y `MaxFlowSessionHours` en `WhatsAppPlatformSettings`, con sus constantes en `WhatsAppSettingsLimits` (24, de 1 a 168);
   - el `PUT` de la organización valida con `ModuleLimitResolver.ResolveAsync`, y `get_MaxFlowSessionHours` entra en `Maximums` de `ModuleLimitArchitectureTests`;
   - la sesión vence con `ModuleLimitCeiling.Effective(FlowSessionHours)`, leído al mandar.
2. **El envío:** sale con `QueueOptions(OutboxPriority.Reply)`, y el mensaje por defecto, en el idioma de quien recibe.

**Qué no hacer.**
- Sin ruta en Plataforma.
- Un envío «Sin confirmar» no bloquea el chat (`SendPending` solo para uno en cola o en curso, 240).

**Cómo se comprueba.**
- El botón y sus motivos por bandeja;
- `TakenByOther`, `PaymentRequired`, `ReadOnly`, `SendPending` y `NotPublishedForNumber`;
- la misma clave;
- el idioma de quien recibe;
- el 409 del tiempo para contestar;
- bajar el máximo acorta solo las sesiones nuevas de esa organización;
- una sesión vieja conserva su vencimiento.

#### B9 · Recibir la respuesta y capturarla

**Qué pasa.** El `nfm_reply` de un Flow se descarta: no se crea la respuesta numerada. Prioridad alta. Riesgos: datos, cifrado y aislamiento.

**Cómo verlo.** `rg "nfm_reply" src` no da nada.

**Dónde está.**
- `WhatsAppWebhookReader.cs`: lee `interactive.nfm_reply` y guarda `ProtectedFlowResponse` (24 KiB);
- `WhatsAppInboundProcessor.cs`: lo pasa a `IWhatsAppFlowReplyService.ClaimAsync`, a la captura y a `CompleteAsync`, sin `ProcessAsync` ni bot;
- `WhatsAppFlowReplyVerifier.cs` y `FormRecordSink`, que llama a `IFormRecordService.CaptureAsync` con `FormRecordNumberIssuer` y `FormRecordWriter`;
- `<fecha>_WhatsAppFlowReplies.cs`.

Copia `WhatsAppInboundProcessor.cs`, `WhatsAppInboundService.cs` y `WhatsAppWebhookReader.cs`.

**Qué hacer.**
- Sellá el texto de la opción fuente de un campo «De un catálogo», leído por lote.
- `FailAsync` con los intervalos de la §16; lo que esta versión no entiende queda para otra copia (§6.7).
- Un número se lee con la región del idioma de la sesión (207).

**Qué no hacer.** Un `nfm_reply` nunca llega al bot, y nunca se loguean sus valores.

**Cómo se comprueba.**
- Captura idempotente, y dos capturas a la vez sin saltos;
- «1.500», «1,5», «1.5» y «1500», en es y en;
- más de 16 KiB, rechazada y visible;
- un perfil desconocido no queda `Rejected` antes del día;
- `FormRecordIsolationTests`.

#### B10 · La tarjeta en el chat, la lista y «Mensajes»

**Qué pasa.** La respuesta no se ve en el chat, la lista de chats no dice nada del formulario y «Mensajes» no muestra la tarjeta. Riesgos: datos, cifrado, permisos y aislamiento.

**Cómo verlo.** El mensaje del chat no tiene `form`, y la fila, `lastForm`.

**Dónde está.**
- `FormRecordSource`, el `form` del mensaje y `lastForm` (el chat guarda su último mensaje de formulario, y el estado se deriva al leer);
- `FormCard` en `WhatsAppLinkedMessage`: un JSON en `bytea` con `WhatsAppChatContentConverter.Linked` (ADR 0065);
- `<fecha>_WhatsAppFormCards.cs`.

Copia `WhatsAppConversationReader.cs` y `WhatsAppConversationLinkWriter.cs`.

**Qué no hacer.** Sin valores en la fila del chat, y sin valores para quien no tiene `formrecords.read`.

**Cómo se comprueba.** Con y sin `formrecords.read`, la fila sin valores, la tarjeta en «Mensajes», y que un cifrado copiado a otra fila se lea vacío.

#### B11 · Limpieza, baja de cuenta y retiro del módulo

**Qué pasa.** Las ofertas vencidas no se borran, la baja de una cuenta no olvida sus datos en Forms y no hay guía para quitar el módulo. Riesgos: trabajos de fondo y datos.

**Cómo verlo.** `rg "WhatsAppFlowSessionCleanupWorker|FormsAccountDeletionParticipant" src` no da nada.

**Dónde está.**
- `I/Modules/WhatsApp/WhatsAppFlowSessionCleanupWorker.cs`: una vez entre copias, por lotes con `FOR UPDATE SKIP LOCKED`;
- la retención de `ProtectedFlowResponse`: `ClearText` y `ClearPersonalData` la vacían, y `ListExpiredTextAsync` suma los mensajes que solo la tienen;
- `FormsAccountDeletionParticipant`, su repositorio de limpieza y `T/ArchitectureTests/Modules/Forms/FormsMaintenanceLayerTests.cs`;
- `FormsPersonalDataPurgeTests` (E12): suma `TextValue` a sus pistas y las tablas de Forms;
- `WhatsAppAccountDataRemover.ForgetOrganizationAuthorAsync`: olvida `SentByUserId` y `RecipientUserId`;
- `docs/guides/quitar-formularios.md`.

Copia `WhatsAppBroadcastWorker.cs`, `TenantJobRunner.cs`, `AssistantAccountDeletionParticipant.cs`, `AssistantMaintenanceLayerTests` y `quitar-asistente.md`.

**Qué no hacer.** No extiendas `AssistantMaintenanceLayerTests`: cada módulo tiene su guarda. `FormRecords` y `FormRecordValues` se conservan (23).

**Cómo se comprueba.**
- La oferta vencida se borra, también con dos corridas a la vez;
- la purga vacía la respuesta de un `nfm_reply` sin texto;
- la baja deja `RespondentUserId` en null;
- `FormsModuleOffKeepsDataTests` suma un formulario publicado, una publicación en curso y una respuesta: con `forms` apagada el worker no toma la publicación, y al prenderla sigue donde estaba.

#### B12 · Meta simulado para el recorrido

**Qué pasa.** El E2E y el recorrido no pueden publicar, mandar ni responder un formulario sin Meta. Prioridad media: la usa la verificación (KAN-262).

**Dónde está.** `T/Api.IntegrationTests/TestFeatures/WhatsAppBrowser/RecorridoWhatsAppModule.cs`:
- `FakeWhatsAppFlowClient`, que publica al primer intento;
- `FlowTokenRecordingSender`, en lugar de `ForbiddenWhatsAppSender`, que no sale a Meta y guarda el `flow_token`;
- la respuesta de un formulario por `WhatsAppFileBridge`.

Copia `WhatsAppBrowserControl.cs`.

**Qué no hacer.** Nada de esto entra en `src`.

**Cómo se comprueba.** Un test del módulo de recorrido que publica, manda y responde con lo simulado.

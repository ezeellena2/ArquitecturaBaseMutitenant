---
title: "Formularios"
sidebarTitle: "Resumen"
icon: "compass"
description: "Qué guarda el módulo y cómo se conectan sus partes."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/formularios/index) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Una organización arma listas de opciones y formularios, los publica en la app o por WhatsApp, recibe respuestas numeradas y les aplica reglas, aprobaciones y comprobantes. Lo usan quien diseña, quien responde y quien revisa; Plataforma administra la biblioteca de plantillas. Cómo se usa: [el manual](/manual/formularios/index).

Es el módulo quitable `Forms`. Se habla con WhatsApp y con el Asistente solo por puertos del núcleo: el núcleo nunca referencia `*.Modules.Forms` ([Módulos que se sacan](/rules/modulos), [Módulos por organización](/rules/modulos-habilitados)). Las decisiones técnicas que el código cita como `(C4)` o `(T7)` están en la [ADR 0082](/decisions/0082-decisiones-tecnicas-de-formularios); quitar el módulo, en [Formularios](/guides/quitar-formularios).

## El recorrido de un formulario

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se arma el borrador"] --> B["Se publica una versión"]
  B --> C["Responden por la app o por WhatsApp"]
  C --> D["Cada respuesta se guarda con su número"]
  D -->|"Si una regla lo pide"| E["Alguien la aprueba o la rechaza"]
  D --> F["Se ve en la planilla y sale en Excel"]
  E --> F
```

**Por ejemplo:** un formulario de visitas numera sus respuestas: `VIS-000123`. Si después se cambia una pregunta, se publica otra versión, y cada respuesta conserva las preguntas con las que se contestó.

**En pantalla.** En Formularios, Catálogos, Biblioteca y Datos de las personas, el nombre abre una consulta breve y el ⋮ tiene las acciones permitidas. En Documentos recibidos, abre el panel del documento. Al responder, tocar el nombre de una opción la elige: su detalle se lee en la misma fila. El submenú de Gestión de formularios muestra los destinos según el permiso. Las [carpetas](/features/formularios-carpetas) van en el menú lateral, entre los módulos y Administración, y cada persona ve las que tienen algo para ella; los listados suman el filtro «Carpeta» y las carpetas de cada fila. En el editor, las preguntas son una lista numerada y cada una se abre en su lugar con la vista previa al lado; **Probar cálculo** simula la cuenta sin guardar nada. La conversación de ejemplo que el [diseño aprobado](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/hoja-de-ruta.md#decisiones-del-traspaso-22) muestra en Sugerencias es una ilustración y no se programa.

## Rutas y permisos

- Todas las rutas de organización van bajo `/api/organization/forms`, con `[Access(Access.Business)]`, `[FeatureGate("forms")]` y `[HasPermission]`. Con la funcionalidad `forms` apagada responden 404 y los datos se conservan ([ADR 0069](/decisions/0069-modulos-y-suscripciones)). Un recurso ajeno responde 404, igual que uno inexistente.
- Los permisos viven en `Permissions.Forms` y sus inclusiones en `Permissions.Includes`: `forms.manage` y `forms.publish` incluyen `forms.read`; `formrecords.export` y `formrecords.correct` incluyen `formrecords.read`; `formcatalogs.manage` incluye `formcatalogs.read`. El Dueño los recibe por migraciones de rol de sistema. Plataforma usa `platform.formtemplates.manage` (`PlatformPermissions.Forms`).

| Controller | Ruta base | Permiso de la clase o de cada ruta |
|---|---|---|
| `BusinessFormCatalogsController` | `catalogs`, `catalogs/{id}/folders` | `formcatalogs.read` / `formcatalogs.manage`; `used-by` pide `forms.read` |
| `BusinessFormFoldersController` | `folders` (`menu`, `{id}/panel`, `options`, CRUD, `parent`, `{id}/forms`) | `menu`/`panel`: cualquier permiso de uso de formularios; `options`: suma `formcatalogs.read`/`manage`; gestión: `forms.manage` |
| `BusinessFormsController` | `/` (lista, borrador, publicación, ciclo de vida, `{id}/folders`) | `forms.read`, `forms.manage`, `forms.publish`; `overview` pide `formrecords.read` |
| `BusinessFormRecordsController` | `{id}/records`, `{id}/dashboard-settings` | `formrecords.read`; `export` pide `formrecords.export` |
| `BusinessFormEntryController` | `entry`, `{id}/entry`, `{id}/records` (POST), `{id}/own-records` | `formrecords.create` |
| `BusinessFormCorrectionsController` | `{id}/records/{recordId}/correction`, `corrections`, `void` | `formrecords.correct` |
| `BusinessFormRulesController` | `{id}/rules`, `{id}/pdf-design`, reintentos de ejecuciones | `formrules.manage`; `rules/proposals` suma `[FeatureGate("assistant")]` |
| `BusinessFormApprovalsController` | `pending`, `{id}/approvals`, `{id}/records/{recordId}/decision` | `formapprovals.decide` |
| `BusinessFormSuggestionsController` | `{id}/suggestions` | `formsuggestions.manage` |
| `BusinessFormPersonDataController` | `person-data` | `formpersondata.manage`; `values` suma `users.read`; `members/{memberId}` y `{id}/options`, `users.manage`; `options`, `forms.manage` |
| `BusinessFormSettingsController` | `settings` | `forms.read` / `forms.manage` |
| `BusinessFormTemplatesController` | `templates`, `template-categories` | `forms.manage` |
| `BusinessFormMissingTopicsController` | `missing` | `forms.manage`, con `forms` y `assistant` prendidas |
| `BusinessFormDocumentsController` | `documents` | `formrecords.read`; `form-proposal` y `form-drafts` suman `forms.manage` y `assistant` |
| `BusinessFormAuthoringController` | `assistant-proposals`, `catalogs/assistant-proposals`, `{id}/reading/*` | `forms.manage` / `formcatalogs.manage`; `reading/examples` suma `formrecords.read` |
| `PlatformFormSettingsController` | `/api/platform/forms/settings` | `platform.settings.manage` |
| `PlatformFormTemplatesController` | `/api/platform/forms/templates`, `template-categories` | `platform.formtemplates.manage` |

## Partes

Cada parte del módulo tiene su página:

| Parte | Página | Qué cubre |
|---|---|---|
| Catálogos | [Catálogos](/features/formularios-catalogos) | orígenes, guardar, importar y exportar, vista previa por permiso, propuestos, «Lo usan» y campos de un catálogo |
| Carpetas | [Carpetas](/features/formularios-carpetas) | dos niveles, qué ve cada permiso, asignar formularios y catálogos, bloqueos, menú y filtros |
| Datos de personas | [Datos de personas](/features/formularios-personas) | datos de los miembros y filtros por destinatario al publicar y al mandar |
| Diseño y publicación | [Diseño y publicación](/features/formularios-diseno) | borrador, publicación y su circuito, condiciones, cálculos e ítems, ciclo de vida y copiar, biblioteca de plantillas |
| Respuestas | [Respuestas](/features/formularios-respuestas) | captura, planilla, Excel y tablero, carga web y respuestas propias, archivos, corregir y anular |
| Reglas y aprobaciones | [Reglas y aprobaciones](/features/formularios-reglas) | reglas y ejecuciones, aprobación de un nivel y comprobante en PDF |
| Documentos y sugerencias | [Documentos y sugerencias](/features/formularios-documentos) | documentos recibidos y su lectura, sugerencias y formularios que faltan |
| Integración | [Integración](/features/formularios-integracion) | Asistente, reportes y MCP, puertos con el núcleo y retiro |

## Catálogos

Está en [Catálogos](/features/formularios-catalogos#catálogos).

## Campos de un catálogo

Está en [Catálogos](/features/formularios-catalogos#campos-de-un-catálogo).

## Formularios y publicación

Está en [Diseño y publicación](/features/formularios-diseno#formularios-y-publicación).

## Respuestas

Está en [Respuestas](/features/formularios-respuestas#respuestas).

## Datos de las personas y filtros por destinatario

Está en [Datos de personas](/features/formularios-personas#datos-de-las-personas-y-filtros-por-destinatario).

## Ciclo de vida y copiar

Está en [Diseño y publicación](/features/formularios-diseno#ciclo-de-vida-y-copiar).

## Diseño aprobado

**Referencia visual aprobada · 17/12/2026.** [V4A](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/da83aa32a50bf22b327a7ab51447b72aa57e960f/docs/design/estudio/V4A-Formularios/README.md) reúne los listados, carpetas, catálogos, biblioteca, personas y límites de Organización. A13 distingue pegar de reemplazar por archivo y A19 conserva la carpeta al reintentar la copia. Las carpetas de A01 a A08 ya están programadas, con un emoji en lugar de los doce íconos dibujados ([carpetas](/features/formularios-carpetas)). El [plan de modernización](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modernizacion-visual/plan-maestro.md#v4-por-tarea-y-acceso) separa la aprobación del desarrollo.

**Editor y ciclo de vida · 17/12/2026.** [V4B](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/43dcafcd5f74151b3bb38a9feb4c5ef48e696426/docs/design/estudio/V4B-Editor/README.md) es la referencia visual aprobada para borrador, reglas y publicación. En B09 separar la oferta del formulario de la gestión de sugerencias posteriores. B12 conserva el pedido por WhatsApp y la revisión del borrador en el editor. B17–B18 separan publicación de disponibilidad por modalidad. B19–B21 mantienen los bloqueos históricos. Ver [ampliaciones pendientes](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/traspasos/22/spec.md).

**Carga y conversación · 17/12/2026.** [V4C](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f65db7a9b1bdab752dec1bfaa4ec012a49741143/docs/design/estudio/V4C-Carga/README.md) aprobada en escritorio y celular. C01–C04 cubren ingreso y recuperación del comprobante. C05–C09 distinguen oferta, corrección del resumen, confirmación y seguimiento por el operador. C10–C12 separan la vinculación personal y la revisión privada del formulario externo. C24 conecta el hilo con Documentos y conserva la autorización por recurso. Ver [317](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/traspasos/22/spec.md) para el alcance planificado.

**Resultados, archivos y avisos · 17/12/2026.** [V4D](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/41b07d4a30f01ba2836f15e219e00abb8b694bbd/docs/design/estudio/V4D-Resultados/README.md) aprobada en ambas vistas. D01–D06 distinguen alcance global, tarea y autoría. D07–D09 mantienen revisión y motivo de la decisión. D10–D13 enlazan Excel, tablero, diseño del comprobante y lectura de documentos. D14–D19 separan acceso al hilo, archivo, aviso, destino y plantilla por idioma. Ver [Respuestas](/features/formularios-respuestas).

**Plataforma y cierre visual · 18/12/2026.** [V4E](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/V4E-Plataforma/README.md) completa las 97 parejas de Formularios y circuitos relacionados. La [decisión de gestión móvil](/features/formularios-diseno#biblioteca-de-plantillas) exige el mismo control de identidad y motivo en ambos tamaños. Revisar el [cruce de límites, biblioteca, asistencia y copias](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/revision-transversal.md#cruces-de-v4-con-el-resto-del-producto) antes de implementar.

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/Forms` | catálogos, formularios y versiones, respuestas, reglas, documentos, plantillas, topes y errores |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Forms` | servicios, helpers, fuentes de acciones, validadores, modelos y textos (`FormsTexts`) |
| `src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/StructuredData` | puertos neutrales con WhatsApp y el Asistente |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Forms` | modelo EF, repositorios, lectores, la planilla, datasets y trabajos |
| `src/ArquitecturaBaseMultitenant.Infrastructure/StructuredData` | versiones apagadas de los puertos |
| `src/ArquitecturaBaseMultitenant.Api/Modules/Forms` | controllers, contratos HTTP, barreras de archivos y el aporte al contrato |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Forms` | reglas puras |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Forms` | políticas, armadores y fuentes de acciones |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms` | HTTP, aislamiento, concurrencia, volumen y migraciones |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Forms` | forma del módulo, contrato y purga |

El front vive en `ArquitecturaBaseMutitenantFront/src/modules/forms`.

## Lo verifica

- Al reactivar Formularios, Plataforma guarda el mensaje `forms.resume-activation` junto con la habilitación. `FormActivationService` comprueba que siga vigente y llama a `FormActivationWriter` desde la primera página para reanudar publicaciones y acciones pendientes de esa organización. `FormActionFairnessTests` comprueba la continuación de 101 acciones y la paginación de publicaciones entre réplicas.

- Domain: `FormCatalogTests`, `FormCatalogFieldTests`, `FormDefinitionStateTests`, `FormDraftLogicTests`, `FormFormulaTests`, `FormApprovalDocumentTests`, `FormIconTests` y `FormFolderTests` frenan las reglas puras; `PermissionInclusionsTests`, las inclusiones de `Permissions.Forms`.
- Application: `FormCatalogFiltersPolicyTests` (qué ve cada permiso), `FormCatalogImportPolicyTests`, `FormRecipientFilterPolicyTests`, `FormLogicPolicyTests`, `FormRecordSheetBuilderTests`, `FormSuggestionPolicyTests`, `FormFolderQueryServiceTests` y `FormFolderActionSourceTests`.
- API: `FormCatalogConcurrencyTests`, `FormPersonDataTests` y `FormLifecycleTests` (cada bloqueo con dos actores); `FormPublicationsTests` (el circuito de la publicación); `FormRecordsTests` y `FormRecordExportTests`; `FormRuleManagementTests`, `FormActionExecutionTests` y `FormRecordVoidTests`; `FormTemplateUseTests`; `FormDocumentRecordTests` y `FormDocumentAutoLoadTests`; las de [carpetas](/features/formularios-carpetas#lo-verifica).
- Aislamiento y volumen: `FormCatalogIsolationTests`, `FormRecordIsolationTests` (también archivos y alcance propio), `RouteIsolationMatrixTests`, `FormCatalogVolumeTests` y `FormRecordsVolumeTests` (con `EXPLAIN`).
- Datos personales y retiro: `FormsMembershipEndTests`, `FormsAccountDeletionTests`, `FormsModuleOffKeepsDataTests` (apagar no borra), `FormsPersonalDataPurgeTests` (cada tabla tiene quién la purga), `ModuleIsolationTests` (Forms no referencia WhatsApp) y `ModuleRemovalGuideTests` (la guía de retiro nombra lo que usa el módulo).
- Contrato: `FormsContractExamplesTests` graba `docs/contracts/examples/forms.json`, `FormFolderCrudTests` graba `docs/contracts/examples/forms-folders.json`, `FormsContractExamplesCoverageTests` exige un ejemplo por ruta y `AssistantActionContractTests` cubre las acciones del Asistente; en el front, `contracts:check` valida esos ejemplos contra `openapi.json`.

---

*Revisado el 27/12/2026.*

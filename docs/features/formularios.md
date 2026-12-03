# Formularios

**Revisado:** 2026-12-03

Módulo quitable `Forms`: una organización arma catálogos de opciones y, desde la E14, formularios que manda por WhatsApp. Hoy tiene solo los catálogos (E12, [spec](../plans/formularios/12-catalogos.md)) y sus campos (E13, [spec](../plans/formularios/13-campos.md)). Es un módulo aparte de WhatsApp: se hablan por puertos neutrales del núcleo, y el núcleo nunca referencia `*.Modules.Forms`. Las reglas generales están en [AGENTS.md](../../AGENTS.md), [modulos](../rules/modulos.md) y [modulos-habilitados](../rules/modulos-habilitados.md); las decisiones de producto, en la [hoja de ruta de formularios](../plans/2026-10-12-formularios-dinamicos-hoja-de-ruta.md).

## Catálogos

- **Rutas:** `/api/organization/forms/catalogs`, en `BusinessFormCatalogsController`, con `[Access(Access.Business)]`, `[FeatureGate("forms")]` y `[HasPermission]`. Con la funcionalidad `forms` apagada responden 404, y los catálogos y sus opciones se conservan (0069). Un catálogo ajeno responde 404, igual que uno inexistente.
- **Permisos:** `formcatalogs.read` («Ver catálogos») y `formcatalogs.manage` («Administrar catálogos»), que incluye al primero, en el área «Catálogos» de un rol. Solo el Dueño los recibe por la migración `SystemRoleFormCatalogPermissions`.
- **Tres orígenes:**
  - **a mano:** hasta 10.000 opciones, con código, texto (30), detalle (300) y, en uno tipado, un valor entero, decimal o de fecha, guardado como texto canónico;
  - **de los miembros:** filtros por nombre, rol, empresa y estado, con una persona de ejemplo y «Sin incluir a quien lo recibe»; los lee `MembersCatalogSource` con `IMemberDirectoryReader`, del núcleo;
  - **de los contactos:** los de la bandeja Clientes, filtrados por etiqueta, por `IStructuredContactSource` (`Application/Interfaces/Integrations/StructuredData/`). Sin WhatsApp, el puerto queda en su versión apagada y el catálogo dice `ChannelUnavailable`. El filtro «Origen» del listado sigue ofreciendo este origen aunque la organización no tenga WhatsApp (decisión 288).
- **Guardar:** un `PUT` con la versión, las opciones nuevas, cambiadas, movidas o borradas, y «Ordenar por…» (224). Guardar sin cambios toca solo la fila del catálogo, para comparar la versión (409 común), sin reescribir ni auditar opciones. Una opción que algo usa no se borra (`Forms.Catalog.ItemInUse`, con sus motivos en `uses`). «Dar de baja» y «Reactivar» mandan el mismo `PUT`.
- **Importar y exportar:** una planilla `.xlsx`, o lo pegado como CSV, pasa por una revisión con sus altas, cambios, bajas y errores en páginas, y se aplica con la misma versión y el mismo archivo (`sha256`). Más de un 25 % de bajas o un 10 % de errores piden confirmación (`Forms.CatalogImport.ConfirmationRequired`), y otra operación de archivo de la misma persona da `Forms.CatalogImport.Busy`. Exportar y la plantilla nombran las columnas igual. La revisión, aplicar y exportar toman una barrera por persona (`FormWorkLeases`, `IFormWorkLease`), con un tope por organización y otro de la instalación (C11); los topes de archivo son técnicos y están en `appsettings`.
- **Vista previa y ejemplos:** `POST previews` arma hasta 200 opciones, con su texto y su detalle, y el total exacto, sin escribir. En `Contacts`, tanto `GET sample-contacts` como `POST previews` requieren además `whatsapp.customers`, que decide el canal por `IStructuredContactSource.IsRestrictedForCurrentUserAsync` (Forms no nombra permisos de WhatsApp); sin él devuelven lista vacía y `restrictedReason` (`Forms.Catalog.CustomersPermissionRequired`), sin 403 (KAN-158). En `Members`, `GET sample-members` sin `users.read` devuelve solo los nombres (`companies` y `roles` vacíos), y `POST previews` requiere `users.read` o `formcatalogs.manage`; sin ninguno devuelve lista vacía y `restrictedReason` (`Forms.Catalog.MembersPreviewPermissionRequired`), sin 403 (KAN-159). El detalle de un catálogo (`GET {id}`) trae su muestra guardada con las reglas de esas listas (`FormCatalogFiltersPolicy.FindVisibleSampleAsync`): sin el permiso del canal, el cliente de ejemplo llega con su id y `name` vacío, y sin `users.read`, la persona de ejemplo llega sin `detail` (sus empresas); el id queda para que guardar no la pierda. Sin el permiso del canal, `POST` y `PUT` rechazan elegir otro cliente con `Forms.Catalog.SampleContactNotFound`, exista o no, y el guardado, sin `sampleContactId` o con el mismo, pasa sin leerse (KAN-158).
- **Asistente:** `catalogoptions.edit@1` prepara cambiar las opciones de un catálogo a mano activo, y la persona confirma en el editor ([ADR 0068](../decisions/0068-acciones-del-asistente.md)). Queda registrada y sin ofrecer hasta que se califique.
- **Datos personales:** el nombre del perfil de WhatsApp se guarda cifrado en el mensaje, y un contacto sin nombre toma el de su perfil una sola vez (C14). `FormsPersonalDataPurgeTests` dice quién purga cada tabla de Formularios.

## Campos de un catálogo

- **Solo en los catálogos a mano:** hasta 20 campos activos (`FormCatalogField.MaxActive`) y 100 guardados entre activos y quitados; quitar uno libera su lugar y conserva sus valores, sin reactivarse desde la pantalla. Cada campo tiene identidad estable, nombre, clave (nace del nombre y queda fija al guardar), tipo, reglas, posición y estado. Se arman en el modal «Campos de …» y se guardan con el `PUT` del catálogo, con su versión; `fieldIdentityMap` devuelve el `id` de cada campo nuevo.
- **Tipos y reglas:** Texto (largo de 1 a 300), Número entero, Número con decimales, Fecha (con mínimo y máximo), Sí/No y «De un catálogo», que toma los valores de otro catálogo a mano activo de la misma organización (una fuente ajena se rechaza igual que una inventada). Obligatorio y Único se comprueban sobre las opciones activas, y un campo nace opcional.
- **Cambiar el tipo o las reglas** valida todas las opciones bajo el bloqueo del catálogo (`FormCatalogFieldChangePolicy`); un error revierte todo y llega por fila. Al convertir a número o fecha se lee con la cultura del pedido, y lo ambiguo no convierte.
- **Valores:** van en `FieldValuesJson` (jsonb, GIN `jsonb_path_ops`), canónicos y limpios como cualquier texto que entra. En el `PUT`, `items[i].fields` es un delta: ausente conserva y `null` limpia; la importación manda todos los campos activos de la fila. Un valor «De un catálogo» guarda la identidad de la opción fuente: uno nuevo exige una activa, y el que apunta a una dada de baja se conserva. Una opción que es valor de otro catálogo no se borra (`ItemInUse` con `uses: options`), y un catálogo fuente de campos activos no se da de baja (`Forms.Catalog.SourceInUse`).
- **Ordenar por un campo** activo y guardado (`sort.column` = su `id`): cada tipo compara en el suyo, con los vacíos al final.
- **Archivos:** pegar, importar, exportar y la plantilla (que se pide con `catalogId`) suman una columna por campo, reconocida por el nombre o por la clave; una fuente se acepta por identidad, código o texto único (sin mirar mayúsculas). Exportar y reimportar no da diferencias. De cada fuente se leen solo las opciones que nombran las celdas o que estaban guardadas, por identidad, por código y, si ningún código la nombra, por texto, en una pasada por la fuente; si son más de 500, la fuente entera, de a tandas y una sola vez (KAN-168).
- **Qué se ve en WhatsApp:** `presentation` arma el título (30) y la descripción (300) de cada opción con lugares (`text`, `code`, `value`, `detail` y `field:<id>`), unidos con « · ». El detalle trae `presentationIssues` (cuántas opciones no entran, con ejemplos) y cada opción su `presentationIssue`; guardar avisa y no frena. Lo arma `FormCatalogPresentationBuilder`.
- **Lectura por ids:** `GET {id}/items?ids=…` trae hasta 100 opciones nombradas, en su orden; el front pide así las opciones de una fuente, de a 100 y juntas por fuente.
- **Asistente:** `catalogoptions.edit@1` toma los campos activos del catálogo destino como dato, sin versión nueva, y la propuesta suma una columna por campo.

En el front, las pantallas están en `src/modules/forms` (listado, editor, modal de opciones, modal de campos, «En WhatsApp», «Columnas», importar, filtros y la propuesta del asistente), aportadas por `registration.ts` al panel «Gestión de formularios».

## Formularios (E14)

Lo planeado para la E14 ([spec](../plans/formularios/14-formularios.md), guía por tarea del [back](../plans/formularios/14-parte-guia-por-tarea.md) y del [front](../plans/formularios/14-parte-guia-front.md)); se completa al cerrarla:
- **La lista «Formularios»** (E14), en «Gestión de formularios», arriba de «Catálogos»: cada formulario se abre en «Diseño», con siete tipos de pregunta, «elegir varias», títulos de sección, el prefijo de numeración y la vista previa en el teléfono. El contenido no tiene idioma.
- **Publicar en WhatsApp** (E14): un Flow por versión y por cuenta de WhatsApp Business, con su estado en la etiqueta del encabezado («Publicando», «Publicado», «Sin confirmar», «Necesita revisión» o «No se pudo publicar»), «Salió» y «No salió» para lo que Meta no aclara, y la vista oficial en un diálogo.
- **Mandar y recibir** (E14): «Enviar formulario» desde un chat de Internos o de Clientes, según para quién es el formulario, con el tiempo para contestar de la Configuración de WhatsApp. La respuesta llega numerada (`VIS-000123`), sin duplicados, y se ve en una tarjeta del chat; sin `formrecords.read`, solo el número.
- **Preguntas de un catálogo** (E14): las opciones se arman al mandar, para cada destinatario, con un tope de 200 en «elegir una» y de 20 en «elegir varias». Una opción que eligió una respuesta no se borra, y el catálogo dice qué formularios lo usan.
- **Permisos** (E14): `forms.read`, `forms.manage`, `forms.publish`, `formrecords.create` y `formrecords.read`.

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/Forms` | catálogo, opción, barrera, topes de texto y errores |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Forms` | servicios, helpers, fuentes, validadores, modelos y textos |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Forms` | modelo EF, repositorios, lectores y la planilla |
| `src/ArquitecturaBaseMultitenant.Api/Modules/Forms` | rutas, contratos HTTP, la barrera de archivos y el aporte al contrato |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Forms` | reglas puras |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Forms` | validadores, políticas, orden y la acción del asistente |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms` | HTTP, aislamiento, concurrencia, importar, volumen y migración |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Forms` | forma del módulo, ejemplos del contrato y purga |
| `ArquitecturaBaseMutitenantFront/src/modules/forms` | pantallas, hooks y textos del front |

## Lo verifica

- Domain: `FormCatalogTests`, `FormCatalogItemTests`, `FormCatalogFieldTests` y `FormOptionTitleTests` (el corte de 30).
- Application: `CreateFormCatalogRequestValidatorTests`, `UpdateFormCatalogRequestValidatorTests`, `FormCatalogFiltersPolicyTests`, `FormCatalogImportPolicyTests`, `FormCatalogPositionEditorTests`, `FormCatalogPreviewBuilderTests`, `FormCatalogFieldValuePolicyTests`, `FormCatalogFieldChangePolicyTests`, `FormCatalogPresentationBuilderTests` y `FormCatalogActionSourceTests`.
- API: `FormCatalogServiceTests`, `FormCatalogConcurrencyTests`, `FormCatalogImportServiceTests`, `FormCatalogSpreadsheetTests`, `FormCatalogIsolationTests`, `FormCatalogPermissionTests`, `FormCatalogPermissionUpgradeTests`, `FormCatalogPersistenceTests`, `FormCatalogVolumeTests` (10.000 opciones, también con 20 campos y con un archivo de 10.000 filas contra una fuente de 10.000, con `EXPLAIN`), `FormCatalogsMigrationTests`, `FormWorkLeaseTests`, `FormCatalogFileSlotTests`, `FormsModuleOffKeepsDataTests`, `RouteIsolationMatrixTests` y `FormsContractExamplesTests`, que graba `docs/contracts/examples/forms.json`.
- Arquitectura: `FormsContractExamplesCoverageTests`, `FormsPersonalDataPurgeTests`, `ModuleControllersTests`, `ApplicationServicesTests` y `VersionedContractTests` de Forms.
- Front: los tests de `src/modules/forms` (páginas, `lib/` y `registration`) y `contracts:check`, que valida cada ejemplo de `forms.json` contra `openapi.json`.

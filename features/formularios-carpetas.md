---
title: "Carpetas de formularios y catálogos"
sidebarTitle: "Carpetas"
icon: "folder"
description: "Cómo se ordenan formularios y catálogos, y qué ve cada permiso."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/formularios/carpetas) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Ordenan formularios y catálogos en dos niveles y arman el menú de todos los días. Una carpeta no da ni quita permisos, y borrar una nunca borra lo que tiene. Lo común del módulo (rutas, permisos, carpetas del código y tests) está en el [resumen](/features/formularios). La [matriz por operación](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/etapas/26-carpetas/spec.md#matriz-por-operación-asistente-mcp-conocimiento-contextual-y-auditoría) dice qué se hace por pantalla, Asistente, WhatsApp y MCP.

## Carpetas, subcarpetas y vínculos

- `FormFolder` es la carpeta. Una sin padre es raíz y va en el menú; una con padre es subcarpeta. `FormFolderForm` y `FormFolderCatalog` son los vínculos: el mismo formulario o catálogo puede estar en varias.
- **Dos niveles y sin ciclos los garantiza la base.** `FK_FormFolders_Parent` compara también si el padre es raíz (`ParentIsRoot` con `IsRoot`), así que no entra un tercer nivel ni por SQL. EF no modela esa clave: va escrita en la migración, con el motivo.
- El nombre es único en su nivel, sin distinguir mayúsculas (`Forms.Folder.NameTaken`). El ícono es un solo emoji (`FormIcon`), y sin elegir se muestra 📁.
- Los topes están en `FormFolderLimits` y salen publicados en el contrato: 500 carpetas por organización, 200 formularios por guardado, 100 por carpeta en el panel y 2.000 en el panel entero.
- **Carpeta del sistema:** una plantilla puede declarar `systemFolderKey` y su copia va siempre a esa carpeta, que se crea sola la primera vez. Se puede renombrar, pero no mover ni borrar. Hoy ninguna plantilla la usa.

## Qué ve cada permiso

| Permiso | Menú y panel | Opciones (filtro y destinos) |
|---|---|---|
| `forms.manage` | todas las carpetas, también vacías, con sus acciones | todas |
| `forms.read` | las que tienen un formulario publicado | las que tienen algún formulario |
| `formrecords.read` | las que tienen un formulario publicado; abre las respuestas | las que tienen un formulario de su listado |
| `formapprovals.decide` | las que tienen algo que le toca decidir; abre la cola | las que tienen un formulario de su listado de pendientes |
| `formrecords.create` | las que tienen un formulario que puede cargar; abre la carga | las que tienen un formulario de su listado de carga |
| `formcatalogs.read` | ninguna | las que tienen un catálogo |
| `formcatalogs.manage` | ninguna | todas, sin datos de sus formularios |

`FormFolderQueryService` decide con los permisos vigentes de la persona o de la credencial. Una carpeta ajena o sin nada visible responde 404, igual que una que no existe. Al tocar un formulario, la app abre lo más útil: respuestas, cola de aprobación, carga o diseño.

## Cómo se guarda

**Qué pasa al borrar una carpeta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se pide borrar una carpeta"] -->|"Es del sistema"| Y["No se borra"]
  A -->|"Es propia"| B["Se muestra cuántas cosas tiene, y se confirma"]
  B -->|"Cambió algo adentro"| X["409: no se borra"]
  B -->|"Sigue igual"| C["Se borra, con sus subcarpetas"]
  C --> D["Los formularios y catálogos siguen existiendo"]
```

- **Una carpeta lleva `version` y avanza también cuando cambia lo que tiene adentro**: una subcarpeta creada, movida o borrada, o un formulario o catálogo que entra o sale. Por eso un borrado confirmado con recuentos viejos responde 409 y no se lleva lo que se agregó después.
- **Las carpetas de un formulario o catálogo llevan `revision`**, una huella del conjunto. No usan la versión del diseño, para no chocar con quien lo está editando. `version` es la misma huella como número: la piden las acciones del Asistente y de MCP.
- El orden de los bloqueos es siempre el mismo: formulario o catálogo, las carpetas de la organización y las filas por id, con la que contiene a cada una. Crear, editar, mover y borrar carpetas toman las de la organización enteras; asignar, usar una plantilla y borrar un formulario o un catálogo las comparten entre sí.
- Un pedido con algo que ya no existe se rechaza entero. Si falta un formulario, el 404 dice cuáles en `formIds` y la pantalla los saca de lo elegido.
- Borrar una raíz borra sus subcarpetas, y la base quita los vínculos en cascada. La pertenencia a una carpeta no cuenta como uso de un catálogo: no frena su borrado ni entra en su historial ([catálogos](/features/formularios-catalogos)).
- La auditoría guarda un hecho por cambio: la carpeta creada, editada o borrada, «Cambió los formularios de una carpeta» y «Cambió las carpetas de un formulario» o «de un catálogo».

## Menú, panel y listados

- El menú trae una fila por carpeta raíz y el panel, los primeros formularios de cada carpeta, cortados en la base. No hay caché: relee con el aviso en vivo de Formularios, que ahora también llega a quien carga, aprueba o ve respuestas.
- Los cuatro listados de Formularios y el de Catálogos aceptan `folderId` (una raíz incluye sus subcarpetas) o `withoutFolder`, nunca los dos. Cada fila trae hasta tres carpetas y el total.
- En el front, el módulo suma la sección al menú, su panel y su bloque en «Más» por el punto de extensión `ModuleSidebarExtension`; el marco no conoce Formularios.

## Asistente, MCP y ayuda

- Lecturas: `org_form_folders`, `org_form_folder`, `org_form_folder_menu` (con búsqueda, para «¿dónde abro Remito?») y `org_form_catalogs`; `org_forms` suma el filtro y las carpetas.
- Escrituras: siete acciones de `FormFolderActionSource`. Por MCP las hace `FormFolderMcpWriter`; en el Asistente se confirman en los mismos diálogos de la pantalla y se ofrecen cuando el modelo está calificado ([acciones](/features/asistente-acciones)).
- El artículo de ayuda de carpetas lo leen el Asistente y MCP (`org_help_v1` y `resources/read`), solo con un permiso que use carpetas.
- **Por WhatsApp no se consultan ni se cambian carpetas:** un cliente no tiene cuenta, y a un empleado el canal solo le ofrece consultar y preparar formularios y catálogos. Otra herramienta se rechaza aunque tenga el permiso. El motivo está en la matriz.

## Lo verifica

- `FormFolderCrudTests`, `FormFolderAssignmentTests` y `FormTemplateUseFolderTests`: reglas, topes y carreras con dos actores, también borrar un catálogo mientras se lo asigna, en los dos órdenes. `FormCatalogDeletionTests`: una carpeta no cuenta como uso.
- `FormFolderMenuTests` y `FormFolderListFilterTests`: cada permiso por separado, más de 20 filas y 500 carpetas. `FormFolderRlsTests` y `RouteIsolationMatrixTests`: dos organizaciones que no se ven.
- `McpFormFolderTests`: el camino completo por MCP y qué queda sin cada permiso. `FormFolderAssistantTests` y `AssistantActionContractTests`: las lecturas y las acciones en el Asistente. `FormFolderActionSourceTests`: qué destino elige cada propuesta y qué muestra. `AssistantAccessPolicyTests`: WhatsApp rechaza las carpetas aun con todos los permisos.
- En el front: `FormsFolderMenu`, `FolderDialogs`, `FolderProposalDialogs`, `EmojiField` y las `*.folders` de cada pantalla.

---

*Revisado el 26/12/2026.*

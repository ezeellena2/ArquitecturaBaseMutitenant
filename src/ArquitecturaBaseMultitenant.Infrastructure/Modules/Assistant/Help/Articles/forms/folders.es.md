# Carpetas de formularios y catálogos

Las carpetas permiten ordenar los formularios y catálogos de la organización en hasta **dos niveles** (carpetas de primer nivel y subcarpetas), con un límite de **500 carpetas por organización**. Solo ordenan: nunca agregan ni quitan permisos, ni cambian el alcance por empresa de un formulario o un catálogo.

## Qué puede ir en carpetas y cómo se ve

- Un mismo formulario o catálogo puede estar en **varias carpetas** a la vez.
- Cada carpeta lleva un nombre único dentro de su nivel o carpeta padre y un **emoji único** (por defecto `📁`), tanto en primer nivel como en subcarpetas.
- En el **menú lateral** aparecen únicamente los **formularios activos publicados** que cada persona puede abrir según su permiso: planilla de respuestas si ve respuestas, aprobaciones si tiene pendientes por decidir, carga si solo carga o diseño si solo administra. Los borradores y los catálogos no aparecen en el menú de formularios.
- En los listados de **Formularios** y **Catálogos** se puede filtrar por carpeta (elegir una carpeta de primer nivel incluye sus subcarpetas) o por **Sin carpeta**, y asignar carpetas desde **Carpetas…** en la fila o el editor.

## Permisos y acciones seguras

- Quien tiene permiso para administrar formularios (`forms.manage`) puede crear, editar nombre o emoji, mover entre primer nivel y subcarpetas, borrar carpetas y asignar formularios.
- Quien administra catálogos (`formcatalogs.manage`) puede ver todas las carpetas existentes de la organización para ubicar sus catálogos, sin ver formularios ni crear carpetas nuevas.
- **Borrado seguro:** borrar una carpeta (incluso una de primer nivel con subcarpetas) quita la carpeta, sus subcarpetas y los vínculos, avisando antes las cantidades afectadas, pero **conserva intactos todos los formularios, respuestas y catálogos**.
- Las **carpetas del sistema** (creadas para estándares de biblioteca) no se pueden mover ni borrar, pero sí cambiar de nombre o emoji.

## Cómo sugerir y organizar con el asistente o por MCP

- Para saber en qué carpeta se abre un formulario, buscalo con `search` en `org_form_folder_menu`.
- Para revisar qué falta ordenar, listá formularios y catálogos con `withoutFolder: true` y comparalos con las carpetas existentes (`org_form_folders`).
- Proponé una estructura clara en 1 o 2 niveles (por área, proceso o tipo de trámite), con nombres cortos y un emoji representativo.
- Si varias carpetas se llaman igual, indicá cuál con su identificador o como `Carpeta / Subcarpeta`.
- Al mover, indicá siempre el destino: vacío es el primer nivel. Antes de borrar, mirá los recuentos en `org_form_folder`.
- Por MCP, para asignar carpetas a un formulario o a un catálogo, mandá en `version` el `foldersVersion` que trae su fila en `org_forms` o en `org_form_catalogs`. Cada asignación devuelve la `version` que sirve para la siguiente.
- Por WhatsApp todavía no se consultan ni se cambian carpetas: se hace en la app.
- Creá o editá carpetas y asigná formularios o catálogos usando las acciones de carpetas respetando siempre los permisos vigentes del usuario o de la credencial conectada.

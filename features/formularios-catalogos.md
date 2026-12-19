---
title: "Catálogos"
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/formularios/catalogos) · [Recorridos de QA](/manual/pruebas/index)</Tip>

**Revisado:** 2026-12-13

Los catálogos de opciones del módulo: sus tres orígenes, cómo se guardan, importan y exportan, qué ve cada permiso en la vista previa, y los campos propios de un catálogo a mano. Lo común del módulo (rutas, permisos, carpetas y tests) está en el [resumen](/features/formularios).

## Catálogos

- **Tres orígenes** (`FormCatalogSource`): a mano (código, texto, detalle y, si es tipado, un valor canónico, C6); de los miembros (`MembersCatalogSource`, leído con `IMemberDirectoryReader`); y de los contactos de Clientes (`IStructuredContactSource`).
- Los orígenes dinámicos filtran con condiciones unidas con «y» (`FormConditionOperators`) y se leen con el plazo corto de consulta y una fila más que el tope (`exceedsLimit`). Si cambia la `Version` de la fuente, el catálogo queda «No se puede usar» (`SourceOutdated`); los otros motivos de `FormCatalogUnusableReason` (sin opciones activas, canal no disponible, rol o empresa que ya no existen) se calculan al leer.
- Los topes son constantes de `FormCatalogLimits` y `SpreadsheetScanner`.
- **Guardar** es un solo `PUT` con la versión y solo lo que cambió (C3); sin cambios toca solo la fila del catálogo (409 común), sin auditar opciones. Dar de baja y reactivar usan el mismo `PUT`.
- Una opción que algo usa no se borra: `Forms.Catalog.ItemInUse`, con sus motivos en `uses` (`options`, `records`, `forms`, `people`, `calculations`). Un catálogo fuente de campos activos no se da de baja (`Forms.Catalog.SourceInUse`).
- **Importar y exportar** (C7–C11): pegar agrega y un archivo reemplaza; aplicar relee el mismo archivo (`sha256`) con la misma versión, y muchas bajas o errores piden confirmación (`Forms.CatalogImport.ConfirmationRequired`). Cada persona trabaja de a un archivo (`IFormWorkLease`, `Busy`), con topes por organización y de la instalación (`Forms:CatalogFiles`, `TooManyAtOnce`).
- **Vista previa y ejemplos:** `POST previews` arma las opciones sin escribir. Las listas de ejemplo (`sample-members`, `sample-contacts`) y la muestra del detalle aplican `FormCatalogFiltersPolicy`:

| Origen | Sin el permiso | Qué llega |
|---|---|---|
| Contactos | `whatsapp.customers` (lo decide el canal: `IsRestrictedForCurrentUserAsync`) | lista vacía y `restrictedReason`, sin 403; el cliente de ejemplo con id y sin nombre; elegir otro da `Forms.Catalog.SampleContactNotFound` |
| Miembros, ejemplos | `users.read` | solo los nombres, sin empresas ni roles |
| Miembros, vista previa | `users.read` ni `formcatalogs.manage` | lista vacía y `restrictedReason` (`FormCatalogSourceRestrictions`) |

- **Propuestos:** un catálogo que propone el Asistente nace «Por aprobar», con autor, canal y momento; se edita e importa, pero no se usa en formularios. `POST catalogs/{id}/approval` lo activa con la versión y `DELETE catalogs/{id}?version=` descarta solo un pendiente.
- **Lo usan** (`GET catalogs/{id}/used-by`): las referencias (`FormCatalogReferences`, `FormCatalogFieldReferences`) y los contadores los mantienen triggers de PostgreSQL, así también los escribe la versión anterior de la app ([ADR 0060](/decisions/0060-dos-versiones-conviven)).

## Campos de un catálogo

- Solo en catálogos a mano. Los topes de activos y guardados son de `FormCatalogField`; quitar uno libera su lugar y conserva sus valores.
- La clave nace del nombre, evita `FormCatalogField.ReservedKeys` y queda fija al guardar. Los campos viajan en el `PUT` del catálogo y `fieldIdentityMap` devuelve el `id` de los nuevos.
- Tipos (`FormCatalogFieldType`): Texto, Número entero, Número con decimales, Fecha, Sí/No y «De un catálogo», que apunta a otro catálogo a mano activo de la organización. Obligatorio y Único se comprueban sobre las opciones activas; un campo nace opcional.
- Cambiar el tipo o las reglas valida todas las opciones bajo el bloqueo del catálogo (`FormCatalogFieldChangePolicy`); un error revierte todo y llega por fila. Convertir a número o fecha usa la cultura del pedido, y lo ambiguo no convierte (C9).
- Los valores van en `FieldValuesJson` (jsonb). En el `PUT`, `items[i].fields` es un delta: ausente conserva y `null` limpia. Un valor «De un catálogo» guarda la identidad de la opción fuente; uno nuevo exige una activa.
- El papel de un campo es Dato o Filtro (`role`); los de Filtro arman los filtros por destinatario ([Datos de las personas](/features/formularios-personas#datos-de-las-personas-y-filtros-por-destinatario)).
- Ordenar por un campo (`sort.column` = su `id`) compara en su tipo, con los vacíos al final. Archivos y exportación suman una columna por campo; exportar y reimportar no da diferencias.
- **En WhatsApp:** `FormCatalogPresentationBuilder` arma título y descripción de cada opción con lugares (`text`, `code`, `value`, `detail`, `field:<id>`); `presentationIssues` avisa lo que no entra, sin frenar el guardado.

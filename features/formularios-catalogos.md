---
title: "Catálogos"
icon: "list"
description: "Las listas de opciones que comparten varios formularios."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/formularios/catalogos) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Los catálogos de opciones del módulo: sus tres orígenes, cómo se guardan, importan y exportan, qué ve cada permiso en la vista previa, y los campos propios de un catálogo a mano. Lo común del módulo (rutas, permisos, carpetas y tests) está en el [resumen](/features/formularios).

## Catálogos

**La vida de un catálogo:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Lo arma una persona"] --> C["Activo: se usa en formularios"]
  B["Lo propone el Asistente"] --> P["«Por aprobar»: se edita, y no se usa"]
  P -->|"Se aprueba"| C
  P -->|"Se descarta"| D["Se borra"]
  C -->|"Dar de baja"| E["De baja"]
  E -->|"Reactivar"| C
```

**Cómo se importa una lista:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se pega una lista o se sube un archivo"] --> B["Se muestra qué se agrega, qué cambia y qué sale"]
  B -->|"Muchas bajas o errores"| C["Pide confirmarlo"]
  B -->|"Está bien"| D["Se aplica sobre la misma versión"]
  C --> D
  D -->|"Otro la cambió antes"| X["409: no se aplica"]
  D -->|"Sigue igual"| E["Pegar agrega; un archivo reemplaza"]
```

- **Tres orígenes** (`FormCatalogSource`): a mano (código, texto, detalle y, si es tipado, un valor canónico, C6); de los miembros (`MembersCatalogSource`, leído con `IMemberDirectoryReader`); y de los contactos de Clientes (`IStructuredContactSource`).
- Los orígenes dinámicos filtran con condiciones unidas con «y» (`FormConditionOperators`) y se leen con el plazo corto de consulta y una fila más que el tope (`exceedsLimit`). Si cambia la `Version` de la fuente, el catálogo queda «No se puede usar» (`SourceOutdated`); los otros motivos de `FormCatalogUnusableReason` (sin opciones activas, canal no disponible, rol o empresa que ya no existen) se calculan al leer.
- Los topes son constantes de `FormCatalogLimits` y `SpreadsheetScanner`.
- **Guardar** es un solo `PUT` con la versión y solo lo que cambió (C3); sin cambios toca solo la fila del catálogo (409 común), sin auditar opciones. Dar de baja y reactivar usan el mismo `PUT`.
- Una opción que algo usa no se borra: `Forms.Catalog.ItemInUse`, con sus motivos en `uses` (`options`, `records`, `forms`, `people`, `calculations`). Un catálogo fuente de campos activos no se da de baja (`Forms.Catalog.SourceInUse`).
- **Importar y exportar** (C7–C11): pegar agrega y un archivo reemplaza; aplicar relee el mismo archivo (`sha256`) con la misma versión, y muchas bajas o errores piden confirmación (`Forms.CatalogImport.ConfirmationRequired`). Un archivo sin filas de datos da `Forms.CatalogImport.FileInvalid` en `file`, antes de proponer bajas. Cada persona trabaja de a un archivo (`IFormWorkLease`, `Busy`), con topes por organización y de la instalación (`Forms:CatalogFiles`, `TooManyAtOnce`).
- **Vista previa y ejemplos:** `POST previews` arma las opciones sin escribir. Las listas de ejemplo (`sample-members`, `sample-contacts`) y la muestra del detalle aplican `FormCatalogFiltersPolicy`:

| Origen | Sin el permiso | Qué llega |
|---|---|---|
| Contactos | `whatsapp.customers` (lo decide el canal: `IsRestrictedForCurrentUserAsync`) | lista vacía y `restrictedReason`, sin 403; el cliente de ejemplo con id y sin nombre; elegir otro da `Forms.Catalog.SampleContactNotFound` |
| Miembros, ejemplos | `users.read` | solo los nombres, sin empresas ni roles |
| Miembros, vista previa | `users.read` ni `formcatalogs.manage` | lista vacía y `restrictedReason` (`FormCatalogSourceRestrictions`) |

- **Propuestos:** un catálogo que propone el Asistente nace «Por aprobar», con autor, canal y momento; se edita e importa, pero no se usa en formularios. `POST catalogs/{id}/approval` lo activa con la versión y `DELETE catalogs/{id}?version=` descarta solo un pendiente.
- **Lo usan** (`GET catalogs/{id}/used-by`): las referencias (`FormCatalogReferences`, `FormCatalogFieldReferences`) y los contadores los mantienen triggers de PostgreSQL, así también los escribe la versión anterior de la app ([ADR 0060](/decisions/0060-dos-versiones-conviven)).

### Comprobar el borrado (320)

La revisión de continuidad de `FormCatalogContinuity` queda en la clave del alta. Si falta un escritor, hubo una interrupción o la clave llegó de otra base, la barrera de PostgreSQL rechaza la eliminación ordinaria. Una referencia conocida siempre bloquea. El descarte de propuestas conserva su ruta y su auditoría.

La [confirmación de borrado](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/traspasos/22/spec-parte-catalogos.md) tiene dos pasos. `GET catalogs/{id}/deletion` exige acceso de empresa en la organización activa, Formularios y `formcatalogs.manage`. Revalida el permiso antes de entregar la versión y el total de opciones propias, incluidas las de baja. No entrega datos de las dependencias. Es parte de la confirmación humana de una operación irreversible, sin acción del Asistente, informe ni herramienta MCP.

Solo en `Development` puede aparecer `canDelete: true` con `reason: null` para una lista local sin uso y con continuidad desde su alta. Fuera de ese entorno, una lista sin usos conocidos devuelve `HistoryIncomplete`. La lectura combina las referencias actuales con `tenant.FormCatalogUses`, una marca por organización y catálogo sin datos de quien lo usó. La clave primaria cubre la consulta. Solo se puede insertar o consultar bajo RLS. La marca se traslada y recupera junto con Formularios. Es independiente de la vida de la referencia y de la versión del catálogo.

`DELETE catalogs/{id}/deletion?version=` requiere la revisión mostrada. Espera a los escritores y vuelve a comprobar el acceso, la revisión y la evidencia de uso. Una revisión vencida devuelve 409 `General.ConcurrencyConflict`. Un uso concurrente u otro impedimento devuelve 409 `Forms.Catalog.DeletionBlocked` con el mismo `reason` de la consulta. El éxito 204 confirma en una sola transacción el borrado de la lista, sus opciones propias y la auditoría del catálogo.

`FormCatalogUseHistory` instala triggers para los identificadores directos de las preguntas del borrador, versiones y revisiones de reglas, las fuentes de los campos de catálogo, los datos de persona y las respuestas simples o en filas. La misma transacción conserva los usos antes y después de una edición, incluso con la API anterior. `FormCatalogUseBackfill` reconstruye por organización y por lotes, sin excluir formularios borrados, versiones retiradas ni campos o datos inactivos.

La reconstrucción usa las mismas rutas que la captura. Incluye cruces de lectura de documentos, el mapa local al copiar una plantilla, condiciones de visibilidad, reglas y sugerencias con sus opciones selladas. Una opción manual se busca por organización e identificador en la clave primaria de `FormCatalogItems`. Se excluyen las preguntas con opciones propias aunque coincida un identificador. Las etiquetas y los valores libres se ignoran. La pregunta identifica el catálogo de un cálculo, presentación o filtro. El campo de otra lista y la definición de dato de persona identifican sus fuentes aunque estén de baja.

Una propuesta del Asistente de Inicio o WhatsApp que llega a crear un formulario pasa por el mismo guardado de borrador. Una importación aplicada a un catálogo existente deja un recibo `CatalogImport`. El alta del propio catálogo, su atribución y una propuesta sin materializar quedan fuera del historial de uso. No se consultan conversaciones.

`FormCatalogCapture` registra en `tenant.FormCatalogHistoryKeys` las altas posteriores a su instalación y el catálogo de cada opción que se retira. Conserva identificadores bajo RLS, sin etiquetas ni valores. El rol de la API solo puede leerlos. Una edición posterior no acredita el alta. Ambas tablas históricas deben viajar con la organización. Al trasladar o restaurar, hay que preservar las claves originales sin generar altas para los catálogos copiados. Para reponerlas, el dueño de la base activa `app.catalog_history_restore` solo dentro de la transacción de restauración: el alta copiada no se acredita ni se duplica, sin suspender triggers ni bloquear la tabla. La API no puede activarlo. La [prueba de restauración de K4](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/traspasos/22/spec.md#catálogos) lo cubre con opciones, formularios y sugerencias en un destino aislado. El traslado operativo de la organización sigue pendiente.

La primera marca toma un bloqueo compartido sobre la clave del catálogo hasta el fin de la transacción. Si gana el escritor, la eliminación física espera y relee la marca antes de borrar. Si gana la eliminación, la escritura de la referencia falla, incluso al reintentar una sugerencia con una opción que desapareció en cascada. Se conserva el descarte de propuestas. La misma barrera protege la confirmación en desarrollo.

La marca demuestra uso. Sin ella y sin otra evidencia el motivo sigue siendo `HistoryIncomplete`. Si una edición o la retención eliminó la única evidencia antes de la captura, la ausencia de marca sigue sin certificar el catálogo. `FormCatalogsMigrationTests` prueba reconstrucción, convivencia, reversión e inmutabilidad. `FormCatalogDeletionTests` comprueba formularios borrados, versiones reemplazadas, privacidad y aislamiento. `FormCatalogProposalLifecycleTests` cubre el descarte.

## Campos de un catálogo

- Solo en catálogos a mano. Los topes de activos y guardados son de `FormCatalogField`; quitar uno libera su lugar y conserva sus valores.
- La clave nace del nombre, evita `FormCatalogField.ReservedKeys` y queda fija al guardar. Los campos viajan en el `PUT` del catálogo y `fieldIdentityMap` devuelve el `id` de los nuevos.
- Tipos (`FormCatalogFieldType`): Texto, Número entero, Número con decimales, Fecha, Sí/No y «De un catálogo», que apunta a otro catálogo a mano activo de la organización. Obligatorio y Único se comprueban sobre las opciones activas; un campo nace opcional.
- Cambiar el tipo o las reglas valida todas las opciones bajo el bloqueo del catálogo (`FormCatalogFieldChangePolicy`); un error revierte todo y llega por fila. Convertir a número o fecha usa la cultura del pedido, y lo ambiguo no convierte (C9).
- Los valores van en `FieldValuesJson` (jsonb). En el `PUT`, `items[i].fields` es un delta: ausente conserva y `null` limpia. Un valor «De un catálogo» guarda la identidad de la opción fuente; uno nuevo exige una activa.
- El papel de un campo es Dato o Filtro (`role`); los de Filtro arman los filtros por destinatario ([Datos de las personas](/features/formularios-personas#datos-de-las-personas-y-filtros-por-destinatario)).
- Ordenar por un campo (`sort.column` = su `id`) compara en su tipo, con los vacíos al final. Archivos y exportación suman una columna por campo; exportar y reimportar no da diferencias.
- **En WhatsApp:** `FormCatalogPresentationBuilder` arma título y descripción de cada opción con lugares (`text`, `code`, `value`, `detail`, `field:<id>`); `presentationIssues` avisa lo que no entra, sin frenar el guardado.

---

*Revisado el 18/12/2026.*

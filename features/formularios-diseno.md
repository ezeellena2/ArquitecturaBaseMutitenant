---
title: "Diseño y publicación"
icon: "pencil-ruler"
description: "Del borrador a la versión publicada."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/formularios/publicar) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Cómo se arma y se publica un formulario: el borrador, el circuito de la publicación, las condiciones, cálculos e ítems, el ciclo de vida (dar de baja, reactivar, borrar y copiar) y la biblioteca de plantillas. Lo común del módulo (rutas, permisos, carpetas y tests) está en el [resumen](/features/formularios).

## Formularios y publicación

**Cómo se publica un formulario:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se revisa qué cambia"] -->|"Algo lo frena"| X["Se avisa y no se publica"]
  A -->|"Está bien"| B["Se sella una versión nueva"]
  B -->|"Solo en la app"| E["Publicado: ya se puede responder"]
  B -->|"Con WhatsApp"| C["Meta la revisa"]
  C -->|"La acepta"| E
  C -->|"La rechaza"| F["Falla, y avisa en la campana"]
  C -->|"No queda claro"| G["Se consulta de nuevo, sin repetir el envío"]
```

- El borrador lo escribe `FormDraftEditor` con `PUT {id}/draft` y su versión (409 común). El contenido no tiene idioma. El prefijo (`FormPrefixResolver`) queda fijo al publicar la primera versión.
- Trece tipos de pregunta (`FormQuestionType`); los topes de preguntas y títulos están en `FormLimits`. «Elegir una» y «elegir varias» toman opciones propias o de un catálogo; un catálogo que supera el tope de WhatsApp no se publica, y `FormOfferBuilder` aplica el mismo tope al mandar.
- Para quién es (`FormAudience`): Empleados, Clientes o ambos. Dónde se completa: en la app y por WhatsApp, o solo en la app.
- **Publicar:** `POST {id}/publication-checks` dice qué cambia y qué frena; `POST {id}/publications` (`[Idempotent]`, 202) sella la versión con `FormVersionCreator` y encola el mensaje `ExecuteFormPublication` en la cola `formpublications` en el mismo guardado. `FormPublicationRunner` publica un Flow por versión y por cuenta de WhatsApp Business por `IStructuredFormChannel`. Una publicación pendiente vuelve a controlar el permiso antes del envío.
- Hay una sola publicación abierta por formulario (`Forms.Publication.InProgress`). Una versión sale en todas las cuentas o en ninguna.
- Sin un número conectado, un formulario para Empleados (o para ambos) se publica solo en la app, al instante y sin Meta, con el aviso `NoConnectedNumber` (`FormVersion.PublishedWithoutNumber`); uno solo para Clientes frena con `ChannelUnavailable`.
- El circuito de la publicación (`FormPublicationState`, `FormPublicationWork`):

| Estado | Cómo llega y cómo sale |
|---|---|
| `Accepted` | publicar crea la publicación y su trabajo; una versión solo para la app pasa directo a `Published` |
| `Preparing` | el runner la reclama y llama al canal fuera de toda UoW; el canal reserva cada paso antes de llamar a Meta y, si se cortó, verifica en vez de repetir |
| `Publishing` | Meta la está revisando: se vuelve a consultar |
| `Unconfirmed` | Meta no aclaró: se vuelve a consultar; «Descartar esta publicación» la cierra `Failed` sin llamar a Meta (si no, `NotDiscardable`) |
| `NeedsReview` | la verificación no puede decidir; no se consulta sola. «Salió» la publica y «No salió» la cierra `Failed` (si no, `NotResolvable`) |
| `ActivationPending` → `Published` | en la misma UoW se activa la versión en `FormDefinitionStates` |
| `Failed` | un rechazo de Meta, con sus `issues` |

- Las consultas esperan de `FormPublicationWork.InitialRetryDelay` al doble hasta `MaxRetryDelay` y nunca repiten un POST. Descartar y resolver no llevan `version`: los protege el estado.
- Al reactivar Formularios se encola `forms.resume-activation` sin tocar acciones ni publicaciones. El consumidor recorre hasta 100 de cada una por página y guarda la continuación en la misma transacción que la página. Los reintentos por fallas técnicas cubren un día. Cada página verifica que el módulo siga habilitado. Una publicación ya reservada conserva su plazo y una futura conserva su fecha. Si se perdió la reserva de un paso externo, la copia anterior no puede confirmar ni repetir el envío.
- `FormPublicationSafetyNetParticipant` reencola las publicaciones listas desde la red de seguridad ([Trabajos de fondo](/rules/trabajos-de-fondo)); una falla avisa en la campana (`FormPublicationNotificationSource`).

## Condiciones, cálculos e ítems

- «Mostrar si» combina condiciones sobre preguntas anteriores, unidas con «y»; una pregunta oculta cuenta como sin respuesta, no guarda valor y no es obligatoria. Los topes están en `FormDraftLogic`.
- Hay un bloque de ítems por formulario, sin anidar, con mínimo y máximo; no admite Foto, Documento ni «elegir varias», y sus preguntas cuentan en el tope del formulario.
- Una fórmula usa las cuatro operaciones, paréntesis, números, preguntas, campos de catálogo y la suma de un bloque. Una división por cero, un dato que falta o un desborde la dejan sin respuesta sin frenar la carga; el resultado se guarda, con su moneda si es un monto.
- El borrador conserva las referencias incompletas y la publicación dice dónde corregirlas.
- Al capturar, el servidor evalúa la visibilidad y descarta los valores ocultos antes de validar, conserva el orden de los ítems y calcula en decimal ([Montos y números](/rules/numeros-y-moneda)).
- `FormRecordRowValues` guarda los valores de cada ítem por posición, con `FORCE RLS`. Las condiciones de un filtro sobre un bloque se cumplen en un mismo ítem.

## Ciclo de vida y copiar

**La vida de un formulario (se borra solo si nadie respondió):**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Borrador"] -->|"Publicar"| B["Publicado"]
  A -->|"Borrar"| D["Borrado: su prefijo no se vuelve a usar"]
  B -->|"Dar de baja"| C["De baja: conserva respuestas y numeración"]
  C -->|"Publicar otra vez"| B
  C -->|"Borrar"| D
```

- `GET {id}/lifecycle` (`forms.read`) da lo que muestran los diálogos: envíos abiertos, respuestas y retiro de los Flows.
- **Dar de baja** (`POST {id}/deactivation`, `forms.publish`, sin `version`): `FormLifecycleWriter` escribe solo la fila de estado bajo su bloqueo y lo audita. Conserva la versión activa, la planilla y la numeración; un envío abierto se responde hasta vencer. Con una publicación abierta da `Forms.Publication.InProgress`.
- Qué se ofrece y se manda lo decide un solo filtro, `FormAvailabilityPolicy`, con su par en SQL `FormAvailabilityQueryFilters`: toda lectura que ofrezca formularios usa ese par.
- **Reactivar** es publicar: sella una versión nueva aunque el borrador no cambie, y la baja se limpia en la UoW que activa la versión. `publication-checks` dice si reactiva (`reactivates`) y `publications` lo confirma (`reactivate`); si no coincide, 409.
- **Borrar** (`DELETE {id}?version=`, `forms.manage`) es lógico (`ISoftDeletable`) y el prefijo queda reservado. No se puede con respuestas (`Forms.Definition.HasRecords`), con envíos abiertos (`HasOpenSends`) ni con una publicación abierta. Lo borrado no cuenta en «Lo usan»; lo dado de baja sí.
- **Copiar** (`GET {id}/copy-proposal`, `POST {id}/copies`, `[Idempotent]`): `FormDefinitionCopyCreator` propone el nombre con «(copia)» y el primer prefijo libre, y crea un borrador con las identidades, catálogos, presentación, filtros y sugerencias del original, sin versiones, publicaciones ni respuestas.
- El retiro de los Flows lo hace WhatsApp: Forms le dice qué versiones ya no se usan (`IStructuredFormSource.FilterRetiredAsync`) y `FormRetirementBuilder` le pregunta el estado (`IStructuredFormChannel.GetRetirementAsync`), siempre fuera de toda transacción ([WhatsApp](/features/whatsapp)).

## Biblioteca de plantillas

- En la organización, `templates` lista las plantillas publicadas y `templates/{id}/use` crea un borrador y reserva su prefijo en una transacción (`[Idempotent]`). Si la plantilla trae catálogos, pide además `formcatalogs.manage` (`Forms.Template.CatalogPermissionRequired`).
- La copia conserva las identidades de preguntas, opciones y campos, así las reglas, el PDF y las fórmulas apuntan a lo mismo; los catálogos se crean siempre nuevos y el diseño del PDF entra como revisión 1.
- Cada organización cuenta una sola vez en el uso de una plantilla, aunque borre la copia (`FormTemplateUsages`, con `ON CONFLICT`).
- Las reglas sugeridas no se copian: se leen de la versión de la plantilla mientras el formulario no tenga reglas, y se aplican cuando una persona las revisa y guarda.
- En Plataforma, publicar y retirar reciben un motivo, al igual que crear, modificar, mover y eliminar categorías. Publicar valida el paquete y el perfil de WhatsApp sin llamar a Meta; las versiones publicadas quedan selladas. Retirar impide copias nuevas y conserva las existentes. Los topes están en `FormTemplateLimits`; republicar sin cambios da `Forms.Template.NothingToPublish` y una categoría en uso no se borra.

### Gestión móvil de Plataforma · Decisión del 17/12/2026

Se eligió gestión completa desde teléfono y escritorio, siempre con `platform.formtemplates.manage`, la confirmación de identidad del operador y un motivo. Desde el teléfono ya se puede consultar, publicar, retirar y administrar las categorías. Cancelar la confirmación conserva el motivo escrito y no publica nada.

Crear una plantilla y guardar su borrador, con sus reglas de ejemplo, la lectura y el PDF, se hace solo en escritorio: en `FormLibraryHttpContracts.cs`, `CreateFormTemplateHttpRequest` y `SaveFormTemplateDraftHttpRequest` todavía no reciben el motivo. Antes de habilitarlo en el teléfono hay que alinear contrato, validación, registro del motivo, confirmación de identidad y pruebas en ambos dispositivos ([pendiente](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/backlog.md#rediseño-v7b-a-v7h)). [V4E](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/V4E-Plataforma/README.md) es el diseño aprobado: E03–E06 exigen motivo e identidad al guardar y E07–E09 pertenecen al paquete del borrador.

---

*Revisado el 17/12/2026.*

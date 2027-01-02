---
title: "Documentos y sugerencias"
icon: "file-scan"
description: "Leer un documento con IA y revisar lo que propone."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/formularios/documentos) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Los documentos que llegan por WhatsApp y su lectura con IA, las sugerencias de otro formulario después de una respuesta y los formularios que faltan. Lo común del módulo (rutas, permisos, carpetas y tests) está en el [resumen](/features/formularios).

## Documentos recibidos

**La vida de un documento:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega por WhatsApp una foto, un PDF, un Word o un Excel"] --> B["La IA lo lee"]
  B -->|"Reconoce el formulario"| C["Propuesta para revisar"]
  B -->|"No lo reconoce"| D["Sin clasificar"]
  B -->|"Es seguro, y así se eligió"| E["Se carga solo"]
  C -->|"Una persona confirma"| F["Se guarda como respuesta"]
  D -->|"Se elige el formulario"| F
  C -->|"Se descarta"| G["Descartado: se puede volver a abrir"]
```

- Un documento (foto, PDF, Word o Excel) llega por WhatsApp por `IStructuredDocumentSink`; la bandeja `documents` lo lista con filtros en el cuerpo y abre el original privado (`forms:document`).
- **Filtros de Documentos recibidos.** Se combinan los valores de cada filtro por coincidencia con cualquiera de ellos y se aplican los demás filtros a la vez. Un error al cargar opciones permite reintentar sin perder la selección. Búsqueda y totales usan la misma consulta. Durante la transición de versiones se elige un solo formulario.
- Si no hay candidatos para quien envía una foto o un PDF, `FormDocumentReceiveService` devuelve un recibo vacío. El original queda como adjunto del chat, sin registro en Documentos ni confirmación de carga. Con la [emisión de listas habilitada en el segundo despliegue](/features/whatsapp-atencion#bot), WhatsApp ofrece las opciones del número si le corresponde responder. También lo hace si Formularios está apagado o retirado. Un archivo que ya no está disponible con el módulo activo conserva su error. Lo verifica `WhatsAppDocumentMenuTests`. Ver [Formularios por WhatsApp](/manual/formularios/por-whatsapp).
- Estados: `Received`, `Proposed`, `Unclassified`, `Confirmed`, `AutoLoaded` y `Discarded`. Cuando la lectura no sale, la fila dice el motivo (`FormDocumentUnreadReason`).
- La lectura se configura en el borrador del formulario y publicar la sella; la hacen los mensajes `ReadFormDocument` y `ExtractFormDocument` en la cola `forms` ([ADR 0056](/decisions/0056-lectura-de-documentos-con-ia)).
- Revisar, pasar al formulario, descartar y volver a abrir comprueban el permiso de la bandeja de origen (`Forms.Document.InboxForbidden`) y la versión (`AlreadyResolved`).
- Pasar al formulario guarda la respuesta a nombre de quien mandó el documento (`document:<id>`), enlaza el original, registra quién lo revisó y dispara las reglas; un posible repetido pide confirmación.
- «Cargar solo si es seguro» (`FormAutoLoadPolicy`, mensaje `AutoLoadFormDocument`) carga solo si reconoce el documento, pasa las validaciones, no es repetido y las últimas cargas confirmadas fueron precisas; nunca por la seguridad que declara el modelo.
- «Armar formulario con la IA» (`form-proposal`, `form-drafts`) propone un borrador o una plantilla parecida; la persona crea, revisa y publica ([ADR 0057](/decisions/0057-la-ia-propone-y-una-persona-crea)).
- Los límites de la bandeja los fija la organización dentro del máximo de Plataforma (`FormDocumentLimits`); las lecturas por día son de costo y van en `appsettings` (`Forms:DocumentReadsPerPersonPerDay`, `DocumentReadsPerOrganizationPerDay`). La bandeja, el detalle, la descarga y las acciones aplican los plazos efectivos antes de la limpieza. Una propuesta vencida se trata como descartada desde que venció. Un descarte manual conserva su fecha. Hasta el fin de conservación, la acción confirmada `formdocuments.reopen@1` vuelve a abrir el documento con el permiso de la bandeja y la versión vigente. Después se oculta y no puede reabrirse ni prolongarse por descarte. `FormDocumentRetentionJob` reparte los lotes entre organizaciones una vez por día (04:00 UTC). Hasta esa pasada, lo que terminó su conservación sigue guardado y no cuenta como repetido: el mismo archivo entra como un documento nuevo.

## Sugerencias y formularios que faltan

- Cada formulario guarda por revisión qué formularios sugerir después de una respuesta, en modo `Assistant` o `Always`, con los datos que se prellenan; el tope es `FormSuggestionLimits.PerForm`. La copia de un formulario las lleva.
- El destino tiene que seguir disponible, y la cadena evita volver a un formulario que ya apareció en ella. La planilla y el detalle muestran el origen y lo que la persona corrigió al completar.
- «Cuándo lo ofrece el asistente» (`offerWhen`) se edita en el diseño y no pide volver a publicar.
- «Armar desde un texto» (`rules/proposals`) prepara una regla que la persona revisa y guarda por el contrato habitual de reglas.
- «Formularios que faltan» agrupa por tema lo que se quiso registrar sin un formulario (`ConversationTopic`: `Unreviewed`, `Open` al revisarlo o `Dismissed`; uno descartado vuelve si llega una pregunta nueva), con control de concurrencia. Los alimenta el asistente de WhatsApp por `IStructuredMissingFormSink` ([Asistente](/features/asistente)).
- Un pedido de Internos que nombra un único formulario «Solo en la app» no queda como faltante: `WhatsAppAppOnlyFormReplyBuilder` contesta con el enlace a su carga (decisión 302). La persona tiene que poder cargarlo (`IStructuredFormSource.FindAppOnlyAsync`: cuenta activa y `formrecords.create`). `FormAppOnlyMatchPolicy` compara las palabras, sin tildes ni artículos. Con ninguno, con varios o sin permiso, el pedido sigue como faltante. Si el turno derivaba a una persona, deriva igual, con ese texto. Justo antes de salir, `WhatsAppAppOnlyFormGuard` vuelve a mirar en la base el teléfono, el permiso y el formulario: si algo cambió, el enlace se descarta sin cambiar el modo de atención ni generar una derivación. Lo prueban `WhatsAppAppOnlyFormReplyTests` y `FormAppOnlyMatchPolicyTests`.

---

*Revisado el 28/12/2026.*

---
title: "Formularios y Flows"
sidebarTitle: "Formularios por WhatsApp"
icon: "clipboard-list"
description: "Cómo se responde un formulario sin salir del chat."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/whatsapp/index) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Cubre cómo Formularios usa WhatsApp para mandar y recibir formularios, y lo que exige Meta en un Flow. Lo común del módulo (rutas, permisos y puertos) está en el [resumen](/features/whatsapp).

## Formularios por WhatsApp

Formularios y WhatsApp se hablan solo por los puertos de `Application/Interfaces/Integrations/StructuredData/` (`IStructuredFormChannel`, `IStructuredFormSource`, `IStructuredRecordSink`, `IStructuredRecordSource`, `IStructuredContactSource`, `IStructuredDocumentConversation`), con su versión apagada si falta uno de los dos módulos. La conducta del formulario está en [Formularios](/features/formularios).

**Cómo se manda un formulario por chat y vuelve la respuesta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["En el chat se toca «Enviar formulario»"] --> B["Se comprueba que se pueda y sale el envío"]
  B -->|"Vence sin respuesta"| C["«Venció sin respuesta»"]
  C -->|"Contesta tarde"| G["«Vencida»: no se guarda"]
  B -->|"La persona lo completa"| D["Se verifica contra lo que se ofreció"]
  D -->|"Coincide"| E["«Guardada»"]
  D -->|"No se puede guardar"| F["«No se pudo guardar»"]
```

**Cómo se retira de Meta una versión que ya no se usa:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Versión dada de baja, borrada o reemplazada"] --> B["Se espera que no queden envíos abiertos"]
  B --> C["Se pide a Meta retirar el Flow"]
  C -->|"Meta lo confirma"| D["«Deprecado»"]
  C -->|"No se confirma"| E["Se consulta o reintenta con espera"]
  E --> C
  E -->|"4 rechazos o unos 3 días"| F["«No se pudo deprecar»"]
```

- **Para empleados no hace falta un número conectado:** el formulario se publica en la aplicación ([Publicar un formulario](/manual/formularios/publicar)). Una propuesta en cola vuelve a comprobar el vínculo y los permisos al entregar.
- **Publicar** arma un Flow por versión y por cuenta de Meta (`WhatsAppFlowBinding`, `WhatsAppFlowClient`); ver [Lo que exige Meta en un Flow](#lo-que-exige-meta-en-un-flow).
- **Enviar formulario** desde Clientes o Internos (`GET`/`POST …/conversations/{id}/forms`): el `GET` trae con cada formulario lo que impide mandarlo (`Forms.Offer.*`). El envío crea una `WhatsAppFlowSession` con su token y la oferta cifrada, que vence según el plazo de la Configuración de WhatsApp de la organización (`flowSessionHours`, hasta el máximo de Plataforma).
- **Pedido de ubicación:** un formulario puede pedir una ubicación antes de abrir el Flow; el chat muestra si llegó o se omitió y la ubicación se valida con la versión sellada.
- **La respuesta** llega como `nfm_reply`, se guarda cifrada, nunca pasa por el bot y se verifica contra la oferta antes de capturarse; una falla técnica se reintenta con espera, y una respuesta que no se puede abrir se asienta como no reconocida. Si entre un intento y otro se perdió su contenido o su contacto, el envío que la estaba recibiendo se cierra como rechazado. `WhatsAppFormMessageStateBuilder` y `WhatsAppFormCardBuilder` arman la tarjeta del chat; ver los valores pide `formrecords.read`.
- **Respuesta perdida:** el aviso `131052` programa `ResendLostFlowReply`, que reenvía la misma versión si el remitente original sigue con permiso y la ventana abierta, sin tomar el chat.
- **Avisos de reglas:** los avisos automáticos de Formularios salen detrás de las respuestas del mismo chat; dentro de la ventana, texto o PDF directo; fuera, una plantilla vigente (con documento si corresponde). Un PDF se abre bajo la organización del outbox y se sube a `/media`. Los avisos con PDF o mapa los habilita `Forms:EnableDocumentNotices`.
- **Retiro de los Flows:** dar de baja, borrar o reemplazar una versión, o una publicación fallida, deprecan sus Flows cuando vence el último envío abierto (`WhatsAppFlowDeprecationService`), con reintentos acotados; borrar un formulario con envíos abiertos da `Forms.Definition.HasOpenSends`. Lo que quedó en duda se consulta antes de repetir: solo se pide el retiro de un Flow con el mismo id, nombre y cuenta que siga publicado, también si Meta lo limitó o lo frenó. Uno que la consulta no encuentra se da por retirado solo si tampoco está en el listado completo de su cuenta. Cuatro rechazos, o unos tres días sin poder confirmarlo con esperas de 5 minutos a 6 horas, dejan «No se pudo deprecar». `WhatsAppFlowSessionCleanupJob` borra las ofertas vencidas.
- **Qué retoma un retiro:** una señal por RabbitMQ (`CheckWhatsAppFlowDeprecation`), que se guarda en la misma transacción que deja algo por hacer: el cambio del formulario, el último vencimiento, el fin de una reserva o la espera de un reintento. Una respuesta que llegó a tiempo retiene la versión aunque su envío haya vencido. En ese caso no se agenda nada: la despierta quien cierra la última respuesta que la retenía, aunque ya no exista la cuenta que la mandó. Con mil personas contestando a la vez avisa una, no mil. Una versión en uso no se vuelve a mirar hasta que cambia su formulario. Prender WhatsApp en la organización y arrancar una copia retoman lo que haya quedado sin señal. Nada lo busca por reloj.
- **Documentos recibidos** (con Formularios y Asistente): una foto, PDF, Word o Excel puede alimentar la lectura de un formulario publicado; en Internos se comprueban cuenta activa, teléfono verificado y `formrecords.create`. El Flow puede ir prellenado o con el original adjunto (perfil r14). Una ubicación o un contacto compartido pueden completar el último formulario pendiente. La autoría por WhatsApp muestra un resumen con acciones que se vuelven a comprobar al crear (`WhatsAppAuthoringButtonPolicy`). Detalle: [Formularios](/features/formularios) y [Asistente](/features/asistente).
- La prueba real con Meta de estos envíos es de la I1 de la E10 ([e2e de WhatsApp](/guides/e2e-whatsapp)).

## Lo que exige Meta en un Flow

Lo arma `WhatsAppFlowBuilder` (partes `.Screens`, `.Logic`, `.LogicPlan`, `.Conditions`, `.Prefill` y `.Documents`) con los topes de `WhatsAppFlowLimits`; lo publica y verifica `WhatsAppFlowClient` y lo manda `WhatsAppCloudClient`. Es Flow JSON `7.3` estático (sin endpoint), en la versión de Graph de `WhatsApp:GraphApiVersion`.

**Cómo se publica un formulario en Meta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se publica una versión, con un número conectado"] --> B["Por cada cuenta de Meta se crea y publica el Flow"]
  B -->|"No se sabe si salió"| C["Solo se consulta: no se repite"]
  B -->|"Meta lo acepta"| D["Se verifica el Flow publicado"]
  B -->|"Meta rechaza un paso"| F["La publicación falla"]
  C -->|"Si Meta dio su id"| D
  D -->|"Coincide"| E["Queda publicado en esa cuenta"]
  D -->|"No coincide"| G["Queda para revisar"]
```

**Perfiles** (`WhatsAppFlowBinding`). Cada binding guarda el suyo y la respuesta se verifica con él; se aceptan respuestas de r9 a r14, y una de un perfil desconocido se deja para otra copia y, pasado un día, se rechaza.

| Perfil | Qué lleva |
|---|---|
| `flow-static-7.3-r9` · `r10` | pantallas `FORM`, `FORM_A`…: el layout de una columna de Meta (tipo SingleColumnLayout) > `Form` > controles + `Footer`; la última hace `complete` con `field_<GuidN>`. r10 suma fotos y documentos |
| `r11` · `r12` | condiciones y bloque, con `routing_model`; r12 con una pregunta Correo |
| `r13` | el que se publica hoy (`BuildPublishedProfile`): el que corresponda, más valores iniciales |
| `r14` | r13 con el original de un documento adjunto a la sesión |

**Componentes.** Texto corto: `TextInput` con `max-chars` (Correo, `input-type: email`). Texto largo: `TextArea`. Número: `TextInput` con `WhatsAppFlowBuilder.NumberPattern`. Fecha: `CalendarPicker`. Sí/no: `RadioButtonsGroup` (`true`/`false`). Elegir una: `Dropdown`. Elegir varias: `CheckboxGroup`. Foto y documento: `PhotoPicker` y `DocumentPicker`. Títulos: `TextSubheading`. Los topes van como números JSON.

**Límites** (`WhatsAppFlowLimits`, en UTF-16; no se recorta: «Comprobar» marca la pregunta): largo de etiqueta, ayuda, opción, título, botón y nombre del Flow; cantidad de preguntas, opciones, componentes por pantalla (`TooManyComponents`) y 1 MiB de JSON. Una «elegir una» con ayuda frena (`WhatsApp.Flow.UnsupportedConfiguration`). La respuesta tiene un presupuesto de 16 KiB (64 KiB con archivo o bloque) calculado sobre el peor caso; si se pasa, no se publica (`ResponseTooLarge`).

**Publicar** (con `InFlight` commiteado antes de cada POST):
1. `GET {waba}/phone_numbers`: números y ninguno sin medio de pago;
2. `POST {waba}/flows` con `categories: ["OTHER"]`;
3. `POST {flow}/assets` con `asset_type=FLOW_JSON`; cada `validation_errors[].pointers[].path` se ubica en su pregunta;
4. `POST {flow}/publish`;
5. verificar el Flow (`status`, WABA, `health_status`) y, publicado, bajar el asset solo de `mmg.whatsapp.net` o `*.fbcdn.net`, sin redirecciones y hasta 1 MiB, con SHA-256 igual a `FlowJsonHash`. `DRAFT`, `PENDING` y `THROTTLED` se vuelven a mirar; `DEPRECATED` y `BLOCKED` fallan.

El nombre del Flow es único en la cuenta: formulario, versión y los últimos 8 caracteres del id de la publicación («Visita a cliente · v4 · ab63a1f9»).

**Errores de Meta.** Inciertos, que se verifican y no se repiten: 5xx, 429, tiempo agotado, cuerpo ilegible (salvo un 401), un Create 2xx sin id. Definitivos: los demás 4xx y `validation_errors` (`ValidationFailed` o `ValidationUnlocated`). El 141006 (sin medio de pago) es `WhatsApp.Flow.AccountUnavailable`.

**Vista previa.** `GET {flow}?fields=preview.invalidate(false)` da `preview_url` (https de `business.facebook.com`). `WhatsAppFlowPreviewLinkBuilder` quita `debug`, suma `interactive=true`, `flow_action=navigate` y `flow_action_payload`; Meta decodifica el payload dos veces, así que cada `%` del JSON va como `%`. El enlace no pasa de 6.000 caracteres. El marco lo habilita `MetaContentSecurityPolicySource`.

**El mensaje.** `interactive.type: flow` con `flow_message_version: "3"`, `flow_id`, `flow_token`, `flow_cta`, `flow_action: navigate` y `flow_action_payload: {screen: "FORM", data?}`; `data` vacío no se manda, porque Android no abre el Flow.

**La respuesta.** `nfm_reply` con `response_json`. Elegir varias y archivos llegan como arreglos; una opcional vacía llega omitida. Un número se lee con el separador del idioma de la sesión (lo ambiguo da `WhatsApp.Flow.NumberAmbiguous`); una fecha, `yyyy-MM-dd`.

**Condiciones e ítems.** Cada `If` lleva una sola comparación (Meta rechaza `&&` y `||`), anidadas hasta 3; una pantalla lee otra con `${screen.<pantalla>.form.<campo>}`; ninguna pantalla que envía navega a otra rama: el cierre envía todo lo visitado; cada ítem del bloque usa `field_<GuidN>_r<n>`. Lo que no se puede mostrar frena con `WhatsApp.Flow.ConditionNotSupported` y su `reason` (`number`, `date`, `multiple`, `file`, `email`, `catalogValues`, `chain`, `unansweredConditional`).

**Lo que ya costó aprenderlo:** ningún texto fijo lleva una coma seguida de `]` o `}`, porque el cliente de los Flows la borra; los topes van como números; no se declara `data` vacío.

---

*Revisado el 13/12/2026.*

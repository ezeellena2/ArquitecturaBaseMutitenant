---
title: "Plantillas de WhatsApp"
icon: "layout-template"
description: "Cada mensaje que Meta tiene que aprobar, con su texto."
---

Las plantillas son los mensajes que Meta deja mandar fuera de las 24 horas posteriores al último mensaje de la persona. Un mensaje libre solo sale dentro de esa ventana: por eso el bot de ingreso no necesita plantilla para el botón «Entrar a mi cuenta», el registro ni la respuesta neutra al operador. Este documento cuenta las plantillas **del sistema**, que manda el número de Plataforma, y cómo cargarlas en Meta. La conducta del módulo está en [WhatsApp](/features/whatsapp#plantillas).

## Plantillas del sistema

Son 17 nombres en español y en inglés (34 variantes): una Authentication y dieciséis Utility, salvo `invitacion_organizacion` en español, que Meta aprobó como Marketing y quedó así ([ADR 0038](/decisions/0038-whatsapp-de-atencion)): cuesta algo más y no le llega a quien apagó las promociones de esa empresa. Ninguna otra va como Marketing. Las claves y sus nombres predeterminados están en `WhatsAppTemplateOptions` (`Infrastructure/Modules/WhatsApp/WhatsAppOptions.cs`) y el orden de los parámetros en `WhatsAppTemplateCatalog.cs`; una instalación puede cambiar un nombre con `WhatsApp:Templates:<Clave>`. Eso configura el envío, no crea ni aprueba nada en Meta. [ADR 0043](/decisions/0043-las-pantallas-dicen-si-hay-cuenta), [0045](/decisions/0045-mi-cuenta-sin-codigo-de-confirmacion) y [0049](/decisions/0049-precisiones-whatsapp-y-asistente) fijan qué avisos existen.

| Nombre en Meta | Categoría | Cuándo sale y qué datos lleva |
|---|---|---|
| `codigo_ingreso` | Authentication | El código para ingresar, registrarse, probar un método nuevo o recuperar la cuenta. **No** confirma cambios en Mi cuenta. |
| `invitacion_organizacion` | Marketing (es), Utility (en) | Quien invita, la organización y el vencimiento; botón al mismo enlace de la invitación por correo. |
| `aviso_metodo_ingreso` | Utility | Cambió un método de ingreso: qué cambió, el método enmascarado y la fecha. |
| `revisa_metodos_ingreso` | Utility | Dejó de ser miembro de una organización: revisar sus métodos de ingreso. |
| `baja_cuenta_pedida` | Utility | La persona pidió borrar su cuenta: la fecha de borrado. |
| `baja_cuenta_cancelada` | Utility | Se canceló el borrado. Sin variables. |
| `cuenta_eliminada` | Utility | La cuenta se borró. Sin variables. |
| `baja_cuenta_plataforma` | Utility | Plataforma pidió borrar una cuenta activa, que puede cancelarlo: la fecha. |
| `baja_cuenta_plataforma_suspendida` | Utility | Plataforma pidió borrar una cuenta suspendida, que no puede cancelarlo: la fecha y el soporte. |
| `recuperacion_recibida` | Utility | Al método nuevo, cuando se registró un pedido de recuperación. |
| `recuperacion_aprobada` | Utility | Al método nuevo, cuando se aprobó la recuperación; botón para ingresar. |
| `recuperacion_rechazada` | Utility | Al método nuevo, cuando se rechazó; no revela datos de la cuenta. |
| `recuperacion_aviso_cuenta` | Utility | A los métodos activos de la cuenta, cuando alguien pidió recuperarla: el soporte; nunca el método nuevo. |
| `organizacion_aprobada` | Utility | Plataforma aprobó el alta de la organización. |
| `organizacion_rechazada` | Utility | Plataforma rechazó el alta de la organización. |
| `pagina_publica_moderada` | Utility | Plataforma despublicó la página pública o permitió volver a publicarla. |
| `soporte_novedad` | Utility | Novedades de un pedido de soporte fuera de la ventana. Solo el nombre de la organización y el botón con dirección fija. |

**Cómo se elige.** El núcleo emite un aviso de la cuenta por `IAccountNoticeChannel` y WhatsApp elige el nombre según el tipo; el pedido de borrar la cuenta tiene tres plantillas según quién lo pidió y si se puede cancelar. No hay una variante del aviso por cada nombre de Meta. Los avisos de organización aprobada, rechazada y página moderada no llevan enlace ni botón.

**Retiradas:** `metodo_ingreso_en_uso` y `recuperacion_metodo_en_uso` no se crean ni se mandan: la pantalla avisa que el número está ocupado, sin código ni aviso al dueño (ADR 0043). La exportación de datos, la invitación de un operador y los correos de costo del asistente van solo por correo.

## Textos para cargar en Meta

Los cuerpos definitivos, con el orden de las variables y muestras ficticias. En Utility no hay encabezado ni pie: el texto preventivo va en el cuerpo. Los destinos nunca van en la plantilla y ningún cuerpo termina en una variable (Meta lo rechaza con «Leading or Trailing Params Not Allowed»).

| Nombre / idioma | Cuerpo | Variables y muestras | Botón |
|---|---|---|---|
| Nombre / idioma | Cuerpo definitivo | Variables y muestras | Botón |
|---|---|---|---|
| codigo_ingreso / es | Tu código de verificación es *&#123;&#123;1&#125;&#125;*. Por tu seguridad, no lo compartas. | &#123;&#123;1&#125;&#125;: 483920 | Copiar código |
| codigo_ingreso / en | *&#123;&#123;1&#125;&#125;* is your verification code. For your security, do not share this code. | &#123;&#123;1&#125;&#125;: 483920 | Copy code |
| invitacion_organizacion / es | Hola. &#123;&#123;1&#125;&#125; te invitó a sumarte a &#123;&#123;2&#125;&#125; en ArquitecturaBase. La invitación vence el &#123;&#123;3&#125;&#125;. Podés revisarla con el botón. | &#123;&#123;1&#125;&#125;: Lucía Fernández; &#123;&#123;2&#125;&#125;: Grupo Delta; &#123;&#123;3&#125;&#125;: 04/10/2026 | Ver la invitación |
| invitacion_organizacion / en | Hello. &#123;&#123;1&#125;&#125; invited you to join &#123;&#123;2&#125;&#125; in ArquitecturaBase. The invitation expires on &#123;&#123;3&#125;&#125;. You can review it using the button. | &#123;&#123;1&#125;&#125;: Lucy Smith; &#123;&#123;2&#125;&#125;: Delta Group; &#123;&#123;3&#125;&#125;: 10/04/2026 | View invitation |
| aviso_metodo_ingreso / es | Cambiaron los métodos de ingreso de tu cuenta de ArquitecturaBase: &#123;&#123;1&#125;&#125; &#123;&#123;2&#125;&#125; el &#123;&#123;3&#125;&#125;. Si no fuiste vos, entrá a tu cuenta y revisá tus métodos de ingreso. Si no podés entrar, usá «Recuperá tu cuenta». | &#123;&#123;1&#125;&#125;: agregaste; &#123;&#123;2&#125;&#125;: •••• 4521; &#123;&#123;3&#125;&#125;: 27/09/2026 a las 14:35 | Ninguno |
| aviso_metodo_ingreso / en | Your ArquitecturaBase account's sign-in methods changed: you &#123;&#123;1&#125;&#125; &#123;&#123;2&#125;&#125; on &#123;&#123;3&#125;&#125;. If this was not you, sign in and review your sign-in methods. If you cannot sign in, use “Recover your account”. | &#123;&#123;1&#125;&#125;: added; &#123;&#123;2&#125;&#125;: •••• 4521; &#123;&#123;3&#125;&#125;: 09/27/2026 at 2:35 PM | None |
| revisa_metodos_ingreso / es | Ya no sos miembro de &#123;&#123;1&#125;&#125;. Tu cuenta de ArquitecturaBase sigue activa. Si entrabas con un correo de esa organización, puede que ya no te sirva: revisá tus métodos de ingreso desde Mi cuenta. | &#123;&#123;1&#125;&#125;: Grupo Delta | Ninguno |
| revisa_metodos_ingreso / en | You are no longer a member of &#123;&#123;1&#125;&#125;. Your ArquitecturaBase account is still active. If you used that organization's email to sign in, it may no longer work: review your sign-in methods in My account. | &#123;&#123;1&#125;&#125;: Delta Group | None |
| baja_cuenta_pedida / es | Pediste borrar tu cuenta de ArquitecturaBase. Se borra el &#123;&#123;1&#125;&#125;. Si no fuiste vos o te arrepentiste, ingresá antes de esa fecha para cancelar el borrado. | &#123;&#123;1&#125;&#125;: 27/10/2026 | Ninguno |
| baja_cuenta_pedida / en | You requested deletion of your ArquitecturaBase account. It will be deleted on &#123;&#123;1&#125;&#125;. If this was not you or you changed your mind, sign in before that date to cancel it. | &#123;&#123;1&#125;&#125;: 10/27/2026 | None |
| baja_cuenta_plataforma / es | La plataforma inició el borrado de tu cuenta de ArquitecturaBase y cerramos todas tus sesiones. Se borra el &#123;&#123;1&#125;&#125;. Si creés que es un error, ingresá antes de esa fecha para cancelar el borrado. | &#123;&#123;1&#125;&#125;: 27/10/2026 | Ninguno |
| baja_cuenta_plataforma / en | The platform started deletion of your ArquitecturaBase account and closed all your sessions. It will be deleted on &#123;&#123;1&#125;&#125;. If you believe this is a mistake, sign in before that date to cancel it. | &#123;&#123;1&#125;&#125;: 10/27/2026 | None |
| baja_cuenta_plataforma_suspendida / es | La plataforma inició el borrado de tu cuenta de ArquitecturaBase. Se borra el &#123;&#123;1&#125;&#125;. Tu cuenta está suspendida, así que no podés cancelar el borrado. Si creés que es un error, escribí a &#123;&#123;2&#125;&#125; para pedir ayuda. | &#123;&#123;1&#125;&#125;: 27/10/2026; &#123;&#123;2&#125;&#125;: soporte@ejemplo.com | Ninguno |
| baja_cuenta_plataforma_suspendida / en | The platform started deletion of your ArquitecturaBase account. It will be deleted on &#123;&#123;1&#125;&#125;. Your account is suspended, so you cannot cancel deletion. If you believe this is a mistake, contact &#123;&#123;2&#125;&#125; for help. | &#123;&#123;1&#125;&#125;: 10/27/2026; &#123;&#123;2&#125;&#125;: support@example.com | None |
| baja_cuenta_cancelada / es | Cancelaste el borrado de tu cuenta de ArquitecturaBase. Tu cuenta sigue activa. Si no fuiste vos, entrá a tu cuenta y revisá tus métodos de ingreso. Si no podés entrar, usá «Recuperá tu cuenta». | Sin variables | Ninguno |
| baja_cuenta_cancelada / en | You canceled deletion of your ArquitecturaBase account. Your account is still active. If this was not you, sign in and review your sign-in methods. If you cannot sign in, use “Recover your account”. | No variables | None |
| cuenta_eliminada / es | Tu cuenta de ArquitecturaBase fue borrada, con sus métodos de ingreso y tu espacio personal. Este número ya no está asociado a ninguna cuenta. | Sin variables | Ninguno |
| cuenta_eliminada / en | Your ArquitecturaBase account was deleted, including its sign-in methods and your personal space. This number is no longer associated with any account. | No variables | None |
| recuperacion_recibida / es | Recibimos tu pedido para recuperar tu cuenta de ArquitecturaBase. Lo revisa una persona de la plataforma y te avisamos por acá. Si no pediste esto, ignorá este mensaje. | Sin variables | Ninguno |
| recuperacion_recibida / en | We received your request to recover your ArquitecturaBase account. A person from the platform will review it and we will notify you here. If you did not request this, ignore this message. | No variables | None |
| recuperacion_aprobada / es | Aprobamos tu pedido: ya podés entrar a ArquitecturaBase con este número, que quedó como tu método principal. | Sin variables de cuerpo | Ingresar |
| recuperacion_aprobada / en | We approved your request: you can now sign in to ArquitecturaBase with this number, which is your primary method. | No body variables | Sign in |
| recuperacion_rechazada / es | Revisamos tu pedido para recuperar tu cuenta de ArquitecturaBase y no pudimos confirmar que sea tuya. Podés hacer un pedido nuevo desde la pantalla de ingreso. | Sin variables | Ninguno |
| recuperacion_rechazada / en | We reviewed your request to recover your ArquitecturaBase account and could not confirm that it belongs to you. You can submit a new request from the sign-in page. | No variables | None |
| recuperacion_aviso_cuenta / es | Alguien pidió recuperar tu cuenta de ArquitecturaBase. Una persona de la plataforma revisa el pedido antes de cambiar algo. Si fuiste vos, no tenés que hacer nada. Si no fuiste vos, escribí a &#123;&#123;1&#125;&#125; para pedir ayuda. | &#123;&#123;1&#125;&#125;: soporte@ejemplo.com | Ninguno |
| recuperacion_aviso_cuenta / en | Someone requested recovery of your ArquitecturaBase account. A person from the platform will review the request before changing anything. If this was you, you do not need to do anything. If it was not you, contact &#123;&#123;1&#125;&#125; for help. | &#123;&#123;1&#125;&#125;: support@example.com | None |
| organizacion_aprobada / es | Aprobamos &#123;&#123;1&#125;&#125; y terminamos el alta. Ya podés entrar como Dueño de tu organización. Ingresá con los métodos de tu cuenta y elegí tu organización. | &#123;&#123;1&#125;&#125;: Taller del Sur | Ninguno |
| organizacion_aprobada / en | We approved &#123;&#123;1&#125;&#125; and completed its setup. You can now sign in as the owner of your organization. Use your account's sign-in methods and select your organization. | &#123;&#123;1&#125;&#125;: South Workshop | None |
| organizacion_rechazada / es | No aprobamos la solicitud de alta de &#123;&#123;1&#125;&#125;. Tu cuenta y tu espacio personal siguen funcionando. | &#123;&#123;1&#125;&#125;: Taller del Sur | Ninguno |
| organizacion_rechazada / en | We did not approve the application to create &#123;&#123;1&#125;&#125;. Your account and personal space continue to work. | &#123;&#123;1&#125;&#125;: South Workshop | None |
| pagina_publica_moderada / es | La página pública de &#123;&#123;1&#125;&#125;: &#123;&#123;2&#125;&#125;. Tu organización y sus accesos siguen funcionando. | &#123;&#123;1&#125;&#125;: Taller del Sur; &#123;&#123;2&#125;&#125;: la plataforma la despublicó; quedó en borrador y no se puede publicar hasta que la plataforma lo permita | Ninguno |
| pagina_publica_moderada / en | The public page of &#123;&#123;1&#125;&#125;: &#123;&#123;2&#125;&#125;. Your organization and its access continue to work. | &#123;&#123;1&#125;&#125;: South Workshop; &#123;&#123;2&#125;&#125;: the platform unpublished it; it is a draft and cannot be published until the platform allows it | None |
| soporte_novedad / es | Hay novedades en un pedido de soporte de &#123;&#123;1&#125;&#125; en ArquitecturaBase. Podés verlas con el botón. | &#123;&#123;1&#125;&#125; Grupo Delta | Ver pedido |
| soporte_novedad / en | There is an update on a support request from &#123;&#123;1&#125;&#125; in ArquitecturaBase. You can view it using the button. | &#123;&#123;1&#125;&#125; Delta Group | View request |

En `soporte_novedad` configurá la dirección pública fija de cada instalación. Prueba y producción necesitan aprobación por separado. Si falta la variante Utility aprobada para el idioma y la cuenta del número de Plataforma, fuera de la ventana solo queda el aviso en la campana. La plantilla nunca incluye el asunto, la conversación ni archivos.

En `pagina_publica_moderada`, cuando la plataforma permite volver a publicar, &#123;&#123;2&#125;&#125; es «la plataforma permitió volver a publicarla; podés revisarla y publicarla desde tu organización» / “the platform allowed publishing it again; you can review and publish it from your organization”: habilita la acción, no republica sola.

**El código** (`codigo_ingreso`) usa los componentes oficiales de Authentication: recomendación de seguridad, pie de vencimiento de **10 minutos** y botón Copiar código. Su único parámetro va igual en el cuerpo y en el botón, y el código nunca se copia a la tabla de mensajes. La vigencia del código está fija en 10 minutos (`WhatsAppOptionsValidator`) para coincidir con el pie aprobado.

Solo los botones de `invitacion_organizacion` y `recuperacion_aprobada` usan **URL con sufijo variable**. En ambos casos, el botón ocupa el índice 0. Al cargarlos se fija el origen público HTTPS de la instalación y `{{1}}` como sufijo variable (por ejemplo `https://app.example.com/{{1}}`, con muestras `invitacion/ejemplo-de-carga` y `login`). Al enviar, se separa el origen del resto del enlace del aviso, sin crear otra ruta ni otro token. El origen aprobado debe coincidir con el de la instalación. Desarrollo y producción se aprueban por separado.

**Los datos** de fecha y hora salen de `DisplayFormatter` con cultura y zona explícitas, y el método de ingreso va enmascarado. Si no hay correo de soporte configurado, la variable usa la instrucción localizada de contacto con soporte, sin inventar una dirección. El aviso de recuperación a la cuenta anterior nunca muestra el método nuevo.

## Aviso de Soporte por Plataforma (S2b)

El catálogo incluye `soporte_novedad` en ambos idiomas. La prueba usa dobles y no habilita envíos. Verificá en cada instalación el idioma y la aprobación del botón antes de habilitarlos. El único parámetro es el nombre de la organización. Se excluyen el título del pedido, el contenido, las capturas y los datos de quien respondió. Dentro de las 24 horas desde el último mensaje entrante se prepara texto con un enlace al pedido. Al cumplirse el plazo se necesita la plantilla. Sin teléfono verificado, número conectado o plantilla cuando hace falta, queda la campana. El acuse incierto requiere conciliación antes de cualquier reenvío.

## Plantillas de las organizaciones

Cada organización crea las suyas, Utility o Marketing, desde WhatsApp › Plantillas; la app las manda a Meta en la cuenta de cada número vigente, les agrega el botón «No recibir más» si son Marketing y guarda el estado que informa Meta. Cuándo lo consulta: [Plantillas y difusiones](/features/whatsapp-plantillas-y-difusiones#plantillas). Plataforma crea las suyas «Para consultas», solo Utility. Cómo funcionan: [WhatsApp](/features/whatsapp#plantillas); cómo se usan: [manual](/manual/whatsapp/plantillas).

## Plantillas con documento

Una plantilla Utility o Marketing puede llevar un PDF en el encabezado (`HeaderFormat`). Las crea la organización y se ofrecen en las reglas de Formularios que adjuntan el comprobante; chats y difusiones sin adjunto las descartan.

- **El alta** (`WhatsAppTemplateDocumentUpload`): la app sube a Meta su propio PDF de ejemplo, generado en el momento y sin datos de ninguna organización, con `POST /<APP_ID>/uploads` y después `POST /upload:<sesión>`, que devuelve el handle `h`. La plantilla va a `POST /<WABA>/message_templates` con `{"type":"HEADER","format":"DOCUMENT","example":{"header_handle":["<h>"]}}`. Meta acepta solo PDF de ejemplo y revisa la plantilla en hasta 24 horas. Necesita `WhatsApp:AppId`.
- **El envío** lleva el documento por su id de `/media` o por un enlace público.
- **El flag:** `WhatsApp:EnableDocumentTemplateCreation` (apagado por defecto) abre el alta. Se prende recién cuando todas las imágenes que se pueden desplegar o revertir conocen `HeaderFormat` ([ADR 0060](/decisions/0060-dos-versiones-conviven)) y pasó la prueba real de abajo. Apagado, el alta responde el rechazo `document_templates_disabled`.

**La prueba real con Meta** (I1 de la E10, pendiente en el [backlog](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/backlog.md#controles-con-meta-real-pendientes)). La hace el usuario con la cuenta de desarrollo, que necesita su medio de pago (sin él, Meta responde 131042); ninguna clave pasa por un agente:
1. En business.facebook.com, **WhatsApp Manager › Administrar plantillas › Crear plantilla**: «Utilidad», nombre `prueba_documento_e21`, idioma «Español (ARG)», encabezado «Documento» con un PDF cualquiera y el cuerpo `Hola {{1}}, te mandamos el comprobante {{2}}.`, con los ejemplos «Ana» y «VIS-000001». Enviar y esperar «Activa».
2. En developers.facebook.com/tools/explorer, elegir la app, **Get User Access Token** con `whatsapp_business_messaging` y **Generate Access Token**.
3. `POST <id del número>/messages` (el id está en **App Dashboard › WhatsApp › Configuración de la API**) con `{"messaging_product":"whatsapp","to":"<tu número>","type":"template","template":{"name":"prueba_documento_e21","language":{"code":"es_AR"},"components":[{"type":"header","parameters":[{"type":"document","document":{"link":"<un PDF público>"}}]},{"type":"body","parameters":[{"type":"text","text":"Ana"},{"type":"text","text":"VIS-000001"}]}]}}`. El PDF tiene que llegar al teléfono.
4. Repetir con `"text":"Ana\nGómez"` y anotar el código: Meta da 132018 a un parámetro inválido.

Con la plantilla aprobada, el PDF recibido y el código del paso 4, se prende el flag.

## Cómo cargarlas y comprobarlas

1. En [Meta Business Suite](https://business.facebook.com/), WhatsApp Manager › Administrar plantillas, elegí la cuenta de WhatsApp correcta: desarrollo comparte la de ArquitecturaBase y producción tiene la propia ([WhatsApp y Meta](/despliegue/whatsapp-y-meta#1-la-app-de-meta)).
2. Creá cada nombre de la tabla: Authentication solo para el código, Utility para los demás.
3. Cargá español e inglés por separado, con el cuerpo, el orden de variables y las muestras de arriba. Configurá el botón URL con sufijo variable para `invitacion_organizacion` y `recuperacion_aprobada`. Para `soporte_novedad`, usá la URL pública fija de la instalación.
4. Mandalas a revisión antes de programar un envío nuevo, así la aprobación avanza en paralelo. Comprobá que las dos variantes estén activas en la cuenta usada: creada, aprobada y entregada son estados distintos, y pueden cambiar; mirá el estado antes de cada prueba con Meta.
5. Los tests del catálogo verifican los 17 nombres, las dos culturas, la variante elegida y el orden de los parámetros. No acreditan aprobación ni entrega.

## Reglas

- Nunca un mensaje libre fuera de las 24 horas, ni usar «entregado» para abrir esa ventana.
- Envío siempre por el outbox cifrado y las llamadas a Meta fuera de la transacción; nunca un código o un enlace en los logs ni en los mensajes guardados.
- Corregir solo el texto de una plantilla aprobada se edita en Meta con el mismo nombre (así se pasó de «baja» a «borrar» en las de la cuenta). Cambiar sus variables o su categoría rompe los envíos en curso: se crea otra con sufijo (`_v2`) y conviven mientras se migra ([módulos](/rules/modulos)).
- Un mensaje nuevo del producto suma su fila acá y su plantilla se carga antes de programar el envío.

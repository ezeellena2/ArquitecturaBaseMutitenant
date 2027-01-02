---
title: "Cómo quedó configurado Meta y WhatsApp"
sidebarTitle: "Cómo quedó Meta"
icon: "camera"
description: "La configuración real de desarrollo, relevada el 14/12/2026."
---

Es una foto de la configuración real de desarrollo, relevada el 14/12/2026 en modo de solo lectura, con el MCP de WhatsApp Business y los user-secrets (solo los nombres de las claves). Para instalarlo desde cero, seguí [WhatsApp y Meta](/despliegue/whatsapp-y-meta). Esta página no tiene ningún token, secreto ni PIN: dice dónde está cada uno y quién lo carga.

## En una mirada

| Pieza | Qué hay hoy |
|---|---|
| Portafolio de negocio | **Servicios Ya**, verificado y con medio de pago. Es el dueño de la app del proyecto |
| App de Meta | **Plantilla Multitenant** (App ID `1482265200631609`), **publicada** y con el webhook configurado |
| Cuenta de WhatsApp | **Test WhatsApp Business Account**, de prueba, con un número público de prueba. Se comparte con ArquitecturaBase |
| Número de Plataforma | En desarrollo es, con toda probabilidad, el número de prueba de esa cuenta (ver [lo que falta confirmar](#lo-que-falta-confirmar)) |
| Plantillas | 42 aprobadas en la cuenta de prueba, con las 16 del sistema en `es` y `en` |
| Alta embebida | Configurada, con Facebook Login for Business y la plantilla Embedded Signup v4 |
| Webhook | Por el túnel de desarrollo de Aspire: `https://<túnel>/webhooks/whatsapp` |
| App de producción | **Todavía no existe.** Es plan del despliegue en Azure |

El portafolio tiene además otras apps y otra cuenta de WhatsApp que son de otros proyectos. Esta plantilla no las usa.

## La app «Plantilla Multitenant»

Es la app de desarrollo ([ADR 0038](/decisions/0038-whatsapp-de-atencion)). Una app tiene **una sola** URL de webhook y firma cada aviso con su secreto, por eso cada instalación lleva la suya. Tiene que estar publicada: sin publicar, Meta solo manda los webhooks de prueba del panel.

Tiene suscritos 14 campos del webhook:
- **los 9 que pide la app:** `messages`, `account_update`, `message_template_status_update`, `template_category_update`, `phone_number_name_update`, `phone_number_quality_update`, `history`, `smb_app_state_sync` y `smb_message_echoes`;
- **5 que la app todavía no lee:** `account_alerts`, `account_review_update`, `calls`, `message_template_quality_update` y `security`.

El `WhatsApp:AppId` cargado en los user-secrets de la Api coincide con el id de esta app.

## Números

| Número | Para qué | Dónde se cambia |
|---|---|---|
| El de Plataforma | Manda códigos, invitaciones y avisos, y atiende el bot de ingreso | Plataforma › WhatsApp › Número (`/plataforma/whatsapp/numero`), con el alta embebida. No tiene «Desconectar» |
| Los de cada organización | Atienden a sus clientes y empleados | `/org/whatsapp/numeros`, con el alta embebida |

`WhatsApp:PhoneNumberId` y `WhatsApp:AccessToken` solo sirven en el arranque: si la base todavía no tiene número de Plataforma, la Api lo crea con esos valores. Después manda el que está guardado en `identity.WhatsAppChannels`.

Ningún número está pendiente de verificar o registrar. **El agente de IA de Meta tiene que estar apagado** en cada número conectado: si está prendido, los mensajes llegan por `standby` y la app no los lee.

El teléfono del dueño de Plataforma está cargado en `Seed:PlatformOwner:Phone`. Por eso, cuando escribe al bot de Plataforma, recibe «Para entrar, usá la web.»: para probar «Entrar a mi cuenta» hace falta el número de una cuenta común.

## El bot

| Bot | Dónde se guarda | Dónde se configura |
|---|---|---|
| El de Plataforma | `platform.PlatformWhatsAppBots` | Plataforma › WhatsApp › Bot ([manual](/manual/whatsapp/whatsapp-de-la-plataforma)) |
| Uno por número de organización | `tenant.WhatsAppBots` | WhatsApp › Bot de la organización ([manual](/manual/whatsapp/bot-y-equipos)) |

El bot no se apaga. Si nunca se configuró, responde con los valores iniciales: de lunes a viernes, de 9 a 18, sin menú.

- **El bot de Plataforma** responde según quién escribe:
  - a una cuenta común, con «Entrar a mi cuenta»;
  - a un operador, con «Para entrar, usá la web.»;
  - a un desconocido, con «Crear mi cuenta».
- **El bot de una organización:**
  - a un miembro activo lo pasa al equipo de Internos;
  - a un cliente le manda la bienvenida o el aviso de fuera de horario, con su menú.

Los países que reciben códigos por WhatsApp se eligen en `/plataforma/configuracion`.

## Webhook y túnel

- **La verificación:** la Api atiende `GET /webhooks/whatsapp` y la confirma con `VerifyToken`.
- **Los avisos:** llegan por `POST /webhooks/whatsapp`, firmados en `X-Hub-Signature-256` con `AppSecret`.
- **En local, el túnel:**
  - el AppHost levanta un Dev Tunnel en Brazil South;
  - lo prende `DevTunnel:Enabled`;
  - `DevTunnel:TunnelId` lo fija, así la URL cargada en Meta no cambia;
  - la sesión de `devtunnel user login` vence cada tantos días: `devtunnel user show` dice si sigue activa.
- **Proyectos que comparten la app:** ArquitecturaBase y esta plantilla usan la misma app y el mismo número de prueba. Se levanta uno por vez; si no, contestan los dos bots.

Si no llega un webhook, lo primero es mirar la URL cargada en la app de Meta.

## Alta embebida

- **Qué es:** Facebook Login for Business, con una configuración armada desde la plantilla Embedded Signup v4.
  - Tiene los seis interruptores de OAuth prendidos.
  - El dominio permitido es `localtest.me`, con `https://localtest.me:5174/`.
- **Las claves:** `WhatsApp:AppId` y `WhatsApp:EmbeddedSignupConfigId` están cargadas en los user-secrets de la Api.
- **El vencimiento:** el acceso de esta configuración de desarrollo vence a los **60 días**. El código no lo renueva: se renueva a mano en Meta.
- **Qué hace la Api al terminar el alta:**
  1. canjea el código, que dura 30 segundos;
  2. suscribe la app a la cuenta de WhatsApp;
  3. registra el número con un PIN de 6 dígitos.
- **Al desconectar el último número** de una cuenta, la Api desuscribe la app. Eso afecta a todos los entornos que la comparten.
- **Pendiente:** evaluar la versión 5.

## Plantillas

La cuenta de prueba tiene 42 plantillas, todas aprobadas.

- **Las 16 del sistema** están en `es` y `en`: `codigo_ingreso` (Authentication), `invitacion_organizacion` (Marketing en `es` y Utility en `en`, como está previsto) y 14 de Utility sobre métodos de ingreso, bajas, recuperaciones, organizaciones y la página pública. La lista completa y cómo se cargan están en [Plantillas de WhatsApp](/operations/whatsapp-plantillas).
- **El resto** son de ArquitecturaBase, de Formularios o ejemplos de Meta.
- **Falta crear** `prueba_documento_e21`, para la prueba real con un documento (pendiente en el [backlog](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/backlog.md)).

## Tokens y secretos

En el repo no hay ningún valor. Cada clave la carga el dueño en la pantalla de configuración o en los user-secrets; nunca pasa por un agente.

| Clave | Qué es | Dónde vive | Cómo se renueva |
|---|---|---|---|
| `WhatsApp:AccessToken` | Token del usuario del sistema de Meta, solo para el arranque del número de Plataforma | En local, user-secrets de la Api (cargada); en producción, `WhatsApp__AccessToken` en el gestor de secretos | Desde el usuario del sistema del portafolio. Después del arranque manda el token guardado en la base |
| `WhatsApp:AppSecret` | Secreto de la app, verifica la firma del webhook | user-secrets de la Api (cargada) | Se rota desde el panel de la app de Meta, y después en el secreto |
| `WhatsApp:VerifyToken` | Palabra que verifica el webhook; fuera de Development y Testing, de 32 caracteres o más | user-secrets de la Api (cargada) y la misma en la app de Meta | No vence |
| `WhatsApp:PhoneNumberId`, `WhatsApp:AppId` y `WhatsApp:EmbeddedSignupConfigId` | Ids de la instalación, no son secretos | user-secrets de la Api (cargadas) | La configuración del alta embebida vence a los 60 días |
| El token y el PIN de cada número | Los da el alta embebida | En la base, cifrados con Data Protection, en `identity.WhatsAppChannels` | Nadie los tipea: el alta los genera. Al desconectar se descarta el token y se guarda el PIN para reconectar |
| `DevTunnel:Enabled` y `DevTunnel:TunnelId` | Configuración del túnel | user-secrets del AppHost (cargadas) | La sesión de `devtunnel` vence cada tantos días |
| El MCP de WhatsApp Business | Sesión del cliente de cada agente | En el cliente; el repo guarda solo la dirección en `.mcp.json` | Se vuelve a autorizar desde el cliente |

`WhatsApp:BusinessAccountId` y `WhatsApp:DisplayPhoneNumber` existen en la [referencia de configuración](/despliegue/referencia), pero no están cargadas en local.

## Cómo comprobar el alta de clientes de Tech Provider

Separá las comprobaciones por cuenta y por número de prueba. Una entrega a un teléfono desde un número ya conectado acredita ese envío. Para saber si una organización nueva puede incorporar su número, hay que comprobar el alta por separado.

| Qué querés verificar | Dónde comprobarlo | Qué resultado buscar |
|---|---|---|
| Alta de un cliente | [Conectar un número](/manual/whatsapp/conectar-un-numero) | Terminá el alta con la cuenta autorizada y verificá el número, a quién atiende y su estado en la lista. Si se cancela, [la lista debe quedar igual](/manual/pruebas/whatsapp#cancelar-la-conexión-de-un-número). |
| Aprobación de una plantilla | [Plantillas](/manual/whatsapp/plantillas) | Revisá el estado en Meta. Mientras esté en revisión, comprobá que no se ofrezca para una difusión. |
| Entrega de una difusión | [Resultados de la difusión](/manual/whatsapp/difusiones#qué-cambia) | Distinguí un mensaje en cola, uno aceptado sin entrega y uno entregado. Antes de repetir un envío incierto, conciliá el resultado con el proveedor. |

Para una prueba real, usá una cuenta y un destinatario de prueba autorizados. Si preparás una demostración, evitá mostrar datos de clientes, códigos, tokens o credenciales. Para comprobar el estado de la revisión de la app, consultá el panel de Meta.

## Bloqueo observado en el alta embebida el 14/12/2026

En la prueba de desarrollo del 14/12/2026, Meta mostró la primera pantalla. Al tocar **Editar configuración** respondió «Servicios Ya no puede incorporar clientes en este momento». En esa prueba, con y sin coexistencia, las organizaciones no pudieron conectar un número desde `/org/whatsapp/numeros`. Para conocer el estado actual, comprobá el alta con la configuración del entorno correspondiente.

Para investigar el aviso, revisá la aprobación del acceso avanzado de `whatsapp_business_management` y `whatsapp_business_messaging`, la vigencia de la configuración de desarrollo y el límite de altas que tenga el portafolio. El mensaje por sí solo no identifica la causa.

Lo revisa el dueño en el panel de la app «Plantilla Multitenant» y en el Business Manager de «Servicios Ya». En la pantalla de Meta no hay que tocar «Sí, compartir mi información de contacto».

## Lo que falta confirmar

1. **El número de Plataforma de desarrollo.** No es el de la otra cuenta del portafolio, y el MCP oculta el número de prueba. El que manda es el guardado en `identity.WhatsAppChannels`.
2. **La URL de webhook cargada hoy** en la app, y si es la del túnel fijo.
3. **Si `WhatsApp:AccessToken` es permanente** o de 60 días.
4. **Cuándo vence el acceso** de la configuración del alta embebida.
5. **La calidad de los números,** que el MCP no informa.

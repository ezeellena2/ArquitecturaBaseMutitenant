---
title: "WhatsApp y Meta"
icon: "message-circle"
description: "Conectar la cuenta de Meta desde cero."
---

WhatsApp es un módulo: manda códigos, invitaciones y avisos desde el número de Plataforma, atiende el bot de ingreso y deja que cada organización conecte su número con el alta embebida de Meta. Habla con la API de WhatsApp Cloud de Meta y recibe sus avisos por un webhook. Sin configurarlo, la app arranca igual y el ingreso ofrece solo correo y Google.

## Qué tenés que hacer

### 1. La app de Meta

Cada instalación usa su propia app de Meta, porque una app tiene **una sola** URL de webhook y Meta firma cada aviso con el secreto de esa app. La decisión vigente son dos apps: una de desarrollo, con el túnel y una cuenta de prueba, y otra de producción, del portafolio de la plataforma. La de producción es **plan** ([Despliegue en Azure](/despliegue/azure)).

La app de desarrollo tiene que estar **publicada** (en modo live): sin publicar solo recibe los webhooks de prueba del panel, nunca los mensajes reales. Con el acceso estándar de Meta, solo conectan números las personas que tienen un rol en la app.

**El agente de IA de Meta va apagado** en los números conectados: WhatsApp Manager ofrece uno que responde solo, y con él como primer respondedor los mensajes llegan por el campo `standby` del webhook, que la app no lee.

### 2. Las claves

| Para qué | Claves | Notas |
|---|---|---|
| Arrancar el número de Plataforma | `WhatsApp:PhoneNumberId` y `WhatsApp:AccessToken` (secreto) | van juntas |
| Recibir el webhook | `WhatsApp:AppSecret` y `WhatsApp:VerifyToken` (secretos) | van juntas; fuera de Development y Testing, `VerifyToken` de 32 caracteres o más |
| Ofrecer «Conectar número» | `WhatsApp:AppId` y `WhatsApp:EmbeddedSignupConfigId` | van juntas y piden las dos del webhook |

`PhoneNumberId` y `AccessToken` solo sirven para el arranque: si todavía no hay número de Plataforma, la Api crea uno con esos valores. Después se reemplaza desde Plataforma › WhatsApp › Número (`/plataforma/whatsapp/numero`), y cada organización conecta el suyo en `/org/whatsapp/numeros`. Los tokens y PIN que llegan por el alta embebida se guardan cifrados con Data Protection ([Identidad y certificados](/despliegue/identidad-y-certificados)). El front recibe `AppId` y `EmbeddedSignupConfigId` de la Api, no de variables propias.

En local van en los user-secrets de la Api (por ejemplo `dotnet user-secrets set "WhatsApp:AppSecret" "<tu-valor>" --project src/ArquitecturaBaseMultitenant.Api`); en producción, como `WhatsApp__AppSecret` y las demás, en el gestor de secretos.

### 3. El webhook

La Api atiende `GET /webhooks/whatsapp` (la verificación con `VerifyToken`) y `POST /webhooks/whatsapp` (los avisos, firmados en `X-Hub-Signature-256` con `AppSecret`, de hasta 5 MB). En la app de Meta cargás la URL `https://<origen público>/webhooks/whatsapp`, el mismo `VerifyToken`, y suscribís los campos `messages`, `account_update`, `message_template_status_update`, `template_category_update`, `phone_number_name_update`, `phone_number_quality_update`, `history`, `smb_app_state_sync` y `smb_message_echoes`.

**En local**, Meta necesita una dirección de Internet. El AppHost levanta un túnel de desarrollo (región Brazil South) que expone solo el HTTPS de la Api:

1. Iniciá sesión en el túnel con `devtunnel user login` (vence cada tantos días; `devtunnel user show` lo dice).
2. Prendelo en los user-secrets del AppHost:

   ```powershell
   dotnet user-secrets set "DevTunnel:Enabled" "true" --project src/ArquitecturaBaseMultitenant.AppHost
   ```

3. Opcional: fijá su id con `DevTunnel:TunnelId`, así la URL no cambia y no hay que tocar la app de Meta.
4. `aspire run` y cargá `https://<túnel>/webhooks/whatsapp` en la app de desarrollo.

Si otro proyecto comparte la app y el número de prueba, levantá uno por vez: con los dos arriba, a los dos les llega cada mensaje y contestan los dos bots. **Si no llega un webhook**, mirá primero la URL cargada en la app de Meta, antes que el túnel o la Api.

### 4. El alta embebida

En la app de Meta, Facebook Login for Business con una configuración creada desde la plantilla de Embedded Signup (su id va en `EmbeddedSignupConfigId`), con los productos que se ofrecen. En OAuth van prendidos los seis interruptores: Client OAuth, Web OAuth, Enforce HTTPS, Embedded Browser OAuth, Strict Mode y el ingreso con el SDK de JavaScript. En «Allowed domains» y «Valid OAuth redirect URIs» va el dominio principal exacto, sin comodín: en local `localtest.me` y `https://localtest.me:5174/`. El alta se abre solo ahí, porque la organización sale de la sesión.

El acceso de la configuración de desarrollo vence a los 60 días: renovalo antes, y después comprobá un envío y un webhook reales. El código no lo renueva solo.

Al terminar el alta, la Api canjea el código en el servidor, suscribe la app a la cuenta de WhatsApp (`POST /<WABA_ID>/subscribed_apps`) y registra el número con un PIN de 6 dígitos, que queda como verificación en dos pasos del número; al reconectar un número vigente usa el que guardó. En Coexistencia (la app WhatsApp Business que la persona ya usa) no hay registro. Al desconectar el último número vigente de una cuenta, la Api la desuscribe (`DELETE /<WABA_ID>/subscribed_apps`) y la app deja de recibir sus webhooks **en todos los entornos** que comparten esa app y esa cuenta: cada entorno usa su propia cuenta de prueba, o se vuelve a conectar el número donde haga falta.

### 5. Las plantillas

Los avisos fuera de la ventana de 24 horas usan 16 plantillas aprobadas por Meta. Sus nombres están en `WhatsApp:Templates:*` (`appsettings.json`), y cuáles son, cuándo y cómo se crean está en [Plantillas de WhatsApp](/operations/whatsapp-plantillas). En una cuenta nueva hay que crearlas y aprobarlas antes de abrir. Configurar un nombre no prueba que Meta lo haya aprobado. Para mandar plantillas y difusiones, la cuenta de WhatsApp tiene que tener un medio de pago (abajo).

### 6. Los cupos

La Api limita por día los códigos y las invitaciones que salen del número de Plataforma, por debajo de su nivel de mensajería en Meta; cuando Meta lo sube, se suben (`WhatsApp__Quotas__*` y los demás de la [Referencia de configuración](/despliegue/referencia)), sin pasar del nivel nuevo menos lo que usan los códigos. Los países que reciben códigos y la retención de los chats se editan en Plataforma, en **Configuración** › **WhatsApp** (`/plataforma/configuracion`; [Lo que se configura en pantalla](/despliegue/en-pantalla)).

Los códigos de ingreso cuentan por número de Plataforma y por día UTC:

- `WhatsApp:DailyAuthCodeLimit` es el único total del día.
- `WhatsApp:ProtectedAuthCodeFraction` guarda una parte del total, redondeada hacia arriba, para entrar con un teléfono ya verificado: los números nuevos usan el resto. Los verificados pueden usar todo el total.
- `WhatsApp:DailyNewAuthCodeIpLimit` limita los códigos a números nuevos por dirección IP.
- Al agotarse, la respuesta trae `Retry-After` hasta la medianoche UTC. Un código gasta cupo solo cuando queda encolado para salir, y una falla posterior en Meta no lo devuelve.

### 7. El MCP de Meta para los agentes

`.mcp.json` (Claude) y `.codex/config.toml` (Codex) registran el servidor oficial [WhatsApp Business Tools](https://developers.facebook.com/documentation/mcp/whatsapp-business-tools-mcp); el repo guarda solo su dirección. Para usarlo, autenticalo desde el cliente (en Claude, `/mcp` › `whatsapp_business_tools` › **Authenticate**) con una cuenta de Meta que administre el negocio y la app. La autorización queda en tu sesión y ninguna clave pasa por el agente.

## Lo que pide Meta

Según la documentación de Meta consultada el 2026-10-13:

- **Alta embebida v4:** el `code` que devuelve vive 30 segundos. Coexistencia pide la app WhatsApp Business 2.24.17 o más nueva y admite 20 mensajes por segundo.
- **Medio de pago:** sin él, Meta entrega solo los primeros 1.000 mensajes de servicio del mes de cada número y nunca una plantilla (error 131042). Se ve con `GET /<WABA_ID>?fields=primary_funding_id`: sin `primary_funding_id` no hay medio de pago. Cada organización le paga a Meta con su propia tarjeta.
- **Precios:** por mensaje, según país y categoría. Argentina, en USD: marketing 0,0618; utility, authentication y service 0,0260.
- **Altas de organizaciones y destinatarios:** los límites de Meta, que dependen de verificar la empresa y de App Review, están en [WhatsApp en producción](/despliegue/azure#whatsapp-en-producción).
- **Graph API:** la Api usa la v26.0 (`WhatsApp:GraphApiVersion`); la v25.0 vence el 29/07/2028.

## Qué pasa si falta

- **Sin `PhoneNumberId` ni número guardado**, WhatsApp queda apagado y la app arranca. El chequeo `whatsapp` de `/health` siempre responde sano: solo dice si está configurado.
- **Sin `AppSecret` ni `VerifyToken`**, el webhook queda apagado con un aviso en el log, y el envío funciona igual.
- **La Api no arranca** si va una clave de un par sin la otra, si el alta embebida no tiene las del webhook, si `VerifyToken` es corto fuera de desarrollo, si `WhatsApp:GraphApiVersion` no tiene la forma `v26.0`, o si `Authentication:LoginCode:LifetimeMinutes` no es 10 (la plantilla de códigos aprobada dice diez minutos). Los mensajes nombran la clave, nunca el valor: ver [Qué frena el arranque](/despliegue/arranque).

## Dónde está en el código

- Las opciones y sus reglas: [`WhatsAppOptions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/WhatsAppOptions.cs) y [`WhatsAppOptionsValidator.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/WhatsAppOptionsValidator.cs).
- El registro, el aviso de webhook apagado y el chequeo `whatsapp`: [`WhatsAppInfrastructureModule.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs).
- El webhook: [`WhatsAppWebhookController.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Modules/WhatsApp/Controllers/WhatsAppWebhookController.cs).
- El túnel: [`AppHost.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.AppHost/AppHost.cs).
- Cómo probarlo de punta a punta: [Probar WhatsApp sin Meta](/guides/e2e-whatsapp).

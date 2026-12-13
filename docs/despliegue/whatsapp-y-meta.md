# WhatsApp y Meta

WhatsApp es un módulo: manda códigos, invitaciones y avisos desde el número de Plataforma, atiende el bot de ingreso y deja que cada organización conecte su número con el alta embebida de Meta. Habla con la API de WhatsApp Cloud de Meta y recibe sus avisos por un webhook. Sin configurarlo, la app arranca igual y el ingreso ofrece solo correo y Google.

## Qué tenés que hacer

### 1. La app de Meta

Cada instalación usa su propia app de Meta, porque una app tiene **una sola** URL de webhook y Meta firma cada aviso con el secreto de esa app. La decisión vigente son dos apps: una de desarrollo, con el túnel y una cuenta de prueba, y otra de producción, del portafolio de la plataforma. La de producción es **plan** ([Despliegue en Azure](azure.md)).

### 2. Las claves

| Para qué | Claves | Notas |
|---|---|---|
| Arrancar el número de Plataforma | `WhatsApp:PhoneNumberId` y `WhatsApp:AccessToken` (secreto) | van juntas |
| Recibir el webhook | `WhatsApp:AppSecret` y `WhatsApp:VerifyToken` (secretos) | van juntas; fuera de Development y Testing, `VerifyToken` de 32 caracteres o más |
| Ofrecer «Conectar número» | `WhatsApp:AppId` y `WhatsApp:EmbeddedSignupConfigId` | van juntas y piden las dos del webhook |

`PhoneNumberId` y `AccessToken` solo sirven para el arranque: si todavía no hay número de Plataforma, la Api crea uno con esos valores. Después se reemplaza desde Plataforma › WhatsApp › Número (`/plataforma/whatsapp/numero`), y cada organización conecta el suyo en `/org/whatsapp/numeros`. Los tokens y PIN que llegan por el alta embebida se guardan cifrados con Data Protection ([Identidad y certificados](identidad-y-certificados.md)). El front recibe `AppId` y `EmbeddedSignupConfigId` de la Api, no de variables propias.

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

Si otro proyecto comparte la app y el número de prueba, levantá uno por vez.

### 4. El alta embebida

En la app de Meta, Facebook Login for Business con una configuración de Embedded Signup (su id va en `EmbeddedSignupConfigId`). En «Allowed domains» y «Valid OAuth redirect URIs» va el dominio principal exacto, sin comodín: en local `localtest.me` y `https://localtest.me:5174/`. El alta se abre solo ahí, porque la organización sale de la sesión.

### 5. Las plantillas

Los avisos fuera de la ventana de 24 horas usan 16 plantillas aprobadas por Meta. Sus nombres están en `WhatsApp:Templates:*` (`appsettings.json`), y cuáles son, cuándo y cómo se crean está en [Plantillas de WhatsApp](../operations/whatsapp-plantillas.md). En una cuenta nueva hay que crearlas y aprobarlas antes de abrir.

### 6. Los cupos

La Api limita por día los códigos y las invitaciones que salen del número de Plataforma, por debajo de su nivel de mensajería en Meta; cuando Meta lo sube, se suben (`WhatsApp__Quotas__*` y los demás de la [Referencia de configuración](referencia.md)). Los países que reciben códigos y la retención de los chats se editan en `/plataforma/whatsapp` ([Lo que se configura en pantalla](en-pantalla.md)).

## Qué pasa si falta

- **Sin `PhoneNumberId` ni número guardado**, WhatsApp queda apagado y la app arranca. El chequeo `whatsapp` de `/health` siempre responde sano: solo dice si está configurado.
- **Sin `AppSecret` ni `VerifyToken`**, el webhook queda apagado con un aviso en el log, y el envío funciona igual.
- **La Api no arranca** si va una clave de un par sin la otra, si el alta embebida no tiene las del webhook, si `VerifyToken` es corto fuera de desarrollo, si `WhatsApp:GraphApiVersion` no tiene la forma `v26.0`, o si `Authentication:LoginCode:LifetimeMinutes` no es 10 (la plantilla de códigos aprobada dice diez minutos). Los mensajes nombran la clave, nunca el valor: ver [Qué frena el arranque](arranque.md).

## Dónde está en el código

- Las opciones y sus reglas: [`WhatsAppOptions.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/WhatsAppOptions.cs) y [`WhatsAppOptionsValidator.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/WhatsAppOptionsValidator.cs).
- El registro, el aviso de webhook apagado y el chequeo `whatsapp`: [`WhatsAppInfrastructureModule.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs).
- El webhook: [`WhatsAppWebhookController.cs`](../../src/ArquitecturaBaseMultitenant.Api/Modules/WhatsApp/Controllers/WhatsAppWebhookController.cs).
- El túnel: [`AppHost.cs`](../../src/ArquitecturaBaseMultitenant.AppHost/AppHost.cs).
- Cómo probarlo de punta a punta: [e2e-whatsapp](../guides/e2e-whatsapp.md).

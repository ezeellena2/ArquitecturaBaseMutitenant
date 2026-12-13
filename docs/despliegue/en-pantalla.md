# Lo que se configura en pantalla

Una parte de la configuración no va en archivos ni en variables de entorno: la cargan Plataforma o cada organización desde una pantalla, se guarda en la base y se lee en cada uso, así un cambio vale enseguida en todas las copias sin desplegar. La regla es la de [reglas de negocio en pantalla](../operations/configuracion.md#reglas-de-negocio-en-pantalla-270): **ningún tope, plazo o valor por defecto de negocio va fijo en el código ni en `appsettings`**, y tampoco las claves de proveedores de una organización.

## Qué se configura y dónde

| Qué | Pantalla | Tabla | Cifrado |
|---|---|---|---|
| Alta de personas y de empresas, organizaciones por dueño, días de gracia de una baja, correos de ventas y soporte, las cuotas de los trece perfiles, plazos de retención (ingresos, códigos, invitaciones cerradas, comentarios de integraciones), las vigencias de la cola de salida, nombre de la app, remitente y logo de los correos | `/plataforma/configuracion` | `platform.PlatformSettings` | no |
| Cultura, zona horaria y moneda por defecto de la organización | `/org/configuracion` | `tenant.TenantSettings` | no |
| Países que reciben códigos por WhatsApp, retención de chats y su máximo, máximo de horas de una sesión de Flow | `/plataforma/whatsapp` | `platform.WhatsAppPlatformSettings` | no |
| Retención de chats y horas de Flow de la organización | `/org/whatsapp/configuracion` | `tenant.WhatsAppOrganizationSettings` | no |
| Número de WhatsApp de Plataforma y de cada organización, con el token y el PIN que entrega Meta en el alta embebida | `/plataforma/whatsapp/numero`, `/org/whatsapp/numeros` | `identity.WhatsAppChannels` | sí: `EncryptedToken` y `EncryptedPin` |
| Asistente de Plataforma: modelo por defecto y permitidos, esfuerzo, cupos, presupuestos, retención y **la clave de Anthropic** | `/plataforma/asistente/configuracion` | `platform.AssistantPlatformSettings` | sí: `EncryptedApiKey` |
| Catálogo de modelos del asistente y sus precios | pestaña de catálogo de la misma pantalla | `platform.AssistantModelPrices` | no |
| Asistente de la organización: modo (clave de Plataforma o propia), modelo, cupo, presupuesto, retención y **la clave propia** | `/org/asistente/configuracion` | `tenant.AssistantOrganizationSettings` | sí: `EncryptedApiKey` |
| Tamaño máximo de archivo de Formularios | `/plataforma/formularios/configuracion`, `/org/formularios/configuracion` | `platform.FormPlatformSettings`, `tenant.FormOrganizationSettings` | no |
| Credenciales de integraciones (MCP) | `/org/configuracion/integraciones` | `tenant.IntegrationCredentials` e `identity.IntegrationCredentialSecrets` | el secreto no se guarda: queda solo un hash de 32 bytes |
| Autenticador y códigos de recuperación de cada operador | el ingreso a Plataforma | `identity.PlatformAuthenticators` | sí: la clave TOTP con Data Protection; los códigos, como HMAC |

## Qué tenés que hacer

Nada en archivos. Después del primer arranque, un operador entra a Plataforma y revisa estas pantallas; cada organización ajusta las suyas. Lo que conviene dejar listo antes de abrir el sistema al público:

1. En `/plataforma/configuracion`, el modo de alta, los correos de contacto y el nombre de la app y del remitente.
2. Si hay WhatsApp, el número de Plataforma en `/plataforma/whatsapp/numero` y los países en `/plataforma/whatsapp`.
3. Si hay asistente, la clave de Anthropic y los modelos permitidos en `/plataforma/asistente/configuracion`.

## Los valores de arranque

Algunas claves de `appsettings` sirven solo de respaldo mientras la pantalla no guardó un valor:

- `Email:AppName`, `Email:Smtp:FromName` y `Email:LogoUrl`: el nombre, el remitente y el logo, hasta que Plataforma los guarde.
- `RateLimiting:<Perfil>`: las cuotas, que se usan una sola vez, cuando la siembra crea `PlatformSettings`; después manda la pantalla.
- `WhatsApp:AllowedCountries`: los países, hasta que Plataforma guarde los suyos.
- `WhatsApp:PhoneNumberId` y `WhatsApp:AccessToken`: el número de Plataforma; al arrancar se copia a `identity.WhatsAppChannels`.
- `Assistant:Platform:ApiKey`: la clave de Anthropic; una clave guardada en pantalla manda sobre ella.

Cuando una clave de respaldo deja de usarse, se retira en dos despliegues, porque conviven dos versiones de la Api ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)).

## Qué pasa si falta

- **Sin valor guardado**, cada pantalla muestra y usa el respaldo o el valor por defecto de su entidad; nada se rompe.
- **Sin clave del asistente**, la app arranca y el chat queda pendiente de configuración.
- **Si se pierde el anillo de Data Protection** o el certificado que lo cifra (`DataProtection:Certificate:Base64`), todo lo que dice «sí» en la columna de cifrado queda ilegible: tokens de Meta, claves de IA y autenticadores. El anillo vive en `platform.DataProtectionKeys` y se respalda con la base; el certificado se guarda aparte, en el gestor de secretos. El chequeo `ai-keyring` de `/health` frena una copia que arranca con otro anillo.

## Dónde está en el código

- Las entidades: [`PlatformSettings`](../../src/ArquitecturaBaseMultitenant.Domain/Settings/PlatformSettings.cs), [`TenantSettings`](../../src/ArquitecturaBaseMultitenant.Domain/Settings/TenantSettings.cs), [`WhatsAppPlatformSettings`](../../src/ArquitecturaBaseMultitenant.Domain/WhatsApp/WhatsAppPlatformSettings.cs), [`AssistantPlatformSettings`](../../src/ArquitecturaBaseMultitenant.Domain/Assistant/AssistantPlatformSettings.cs) y sus vecinas en `Domain/`.
- El cifrado: [`WhatsAppTokenProtector`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/WhatsAppTokenProtector.cs) y [`AssistantKeyProtector`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AssistantKeyProtector.cs).
- El respaldo de la marca: [`PlatformSettingsService`](../../src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformSettingsService.cs).
- La siembra de las cuotas: [`PlatformSeeder`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Seed/PlatformSeeder.cs).

---
title: "Lo que se configura en pantalla"
sidebarTitle: "Lo que se cambia en pantalla"
icon: "monitor-cog"
description: "Topes, plazos y conexiones que se ajustan sin tocar archivos."
---

Una parte de la configuración no va en archivos ni en variables de entorno: la cargan Plataforma o cada organización desde una pantalla, se guarda en la base y se lee en cada uso, así un cambio vale enseguida en todas las copias sin desplegar.

**La regla: ningún tope, plazo, cupo, espera o valor por defecto de negocio va fijo en el código ni en `appsettings`**, y tampoco las claves de proveedores de una organización. Va en la configuración de su dueño, con su valor por defecto, su mínimo y su máximo, se guarda con revisión (un cambio sobre una versión vieja da 409) y se lee de la base en cada uso. Cada organización ajusta lo suyo dentro del máximo que fija Plataforma, y lo que no es de ninguna organización lo fija Plataforma. Un tope de un módulo con máximo de Plataforma se declara en el aporte del módulo, `ModuleLimitResolver` da ese máximo en cada uso y la organización elige dentro de él ([módulos habilitados](/rules/modulos-habilitados)).

## Qué se configura y dónde

| Qué | Pantalla | Tabla | Cifrado |
|---|---|---|---|
| Alta de personas y de empresas, organizaciones por dueño, correos de ventas y soporte, las cuotas de los trece perfiles, plazos de retención (ingresos, códigos, invitaciones cerradas, comentarios de integraciones), las vigencias de la cola de salida, nombre de la app, remitente y logo de los correos (la gracia de una baja, 30 días, es fija: `PlatformSettings.DeletionGraceDays`) | `/plataforma/configuracion` | `platform.PlatformSettings` | no |
| Cultura, zona horaria y moneda por defecto de la organización | `/org/configuracion` | `tenant.TenantSettings` | no |
| Países que reciben códigos por WhatsApp, retención de chats y su máximo, máximo de horas de una sesión de Flow | `/plataforma/configuracion`, sección WhatsApp | `platform.WhatsAppPlatformSettings` | no |
| Retención de chats y horas de Flow de la organización | `/org/whatsapp/configuracion` | `tenant.WhatsAppOrganizationSettings` | no |
| Número de WhatsApp de Plataforma y de cada organización, con el token y el PIN que entrega Meta en el alta embebida | `/plataforma/whatsapp/numero`, `/org/whatsapp/numeros` | `identity.WhatsAppChannels` | sí: `EncryptedToken` y `EncryptedPin` |
| Asistente de Plataforma: modelo por defecto y permitidos, esfuerzo, cupos, consultas a la vez (10 por organización y 50 con la clave de Plataforma, KAN-708), presupuestos, retención y **la clave de Anthropic** | `/plataforma/asistente/configuracion` | `platform.AssistantPlatformSettings` | sí: `EncryptedApiKey` |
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

Cuando una clave de respaldo deja de usarse, se retira en dos despliegues, porque conviven dos versiones de la Api ([ADR 0060](/decisions/0060-dos-versiones-conviven)): primero sale la versión que lee la base, y la clave se borra con la reconstrucción siguiente.

## Lo que se queda en archivos y por qué

En `appsettings` (o fijo en el código) queda solo lo secreto, lo que fija un proveedor, lo técnico y lo que frena el abuso o el costo. Lo demás va a una pantalla.

| Valor | Dónde | Motivo |
|---|---|---|
| Historial de 90 días, purga de 500 por final y 3 segundos por anotación | `ScheduledJobRunService`, `ScheduledJobDispatcher` y `ScheduledJobLocks` | Acotan las escrituras del registro técnico sin detener la tarea |
| Ventana de 30 días, límite visible de 1.000, esperas de publicación, toma y recuperación, demora del calendario y ejecución prolongada | `StuckWorkPolicy` y `WorkStatePolicy` | Hacen comparables los resultados de las copias y separan las fallas de las esperas normales |
| Vigencia, largo, intentos, espera para reenviar y bloqueo de los códigos de ingreso | `Authentication:LoginCode` | seguridad: frenan la adivinación, y valen igual para todas las organizaciones |
| Vigencia de una invitación | `Authentication:Invitations:LifetimeDays` | seguridad: es lo que dura un enlace que da acceso a una organización |
| Vida del código de autorización, del token, del refresh y de la cookie | `Authentication:Lifetimes` | seguridad de la sesión |
| Emisor de la app autenticadora de los operadores | `Email:AppName` | queda guardado en cada autenticador al vincularlo: cambiarlo en pantalla dejaría el mismo factor con dos nombres |
| Topes diarios de correo | `Email:Quotas` | costo y abuso ([ADR 0063](/decisions/0063-topes-de-correo-de-la-plataforma)) |
| Cupos de códigos y de invitaciones por WhatsApp | `WhatsApp:DailyAuthCodeLimit` y vecinas, `WhatsApp:Quotas` | costo y abuso: Meta cobra cada mensaje, y si marca el número de Plataforma por calidad se cae el ingreso por WhatsApp de todos |
| Nombres de las plantillas de Meta | `WhatsApp:Templates` | los fija el proveedor al aprobarlas |
| Versión de Graph, esperas y reintentos de la entrada y de la cola de salida | `WhatsApp:GraphApiVersion`, `InboundLeaseSeconds`, `InboundMaxAttempts`, `Messaging:Outbox` | técnico |
| Copia global de la entrada de WhatsApp y sus estados de entrega (90 días) | fijo en `WhatsAppMessageRetentionService` | técnico: descarta un webhook repetido y une cada estado con su mensaje; nadie la ve, y el texto se borra al pasar a la organización |
| Filas de la cola de salida (30 días desde que terminan) | fijo en `OutboxRetentionPolicy` | técnico: es una cola, no un historial; conserva la de una invitación pendiente |
| Espera de un minuto, pausa de cinco minutos tras tres esperas vencidas seguidas | fijo en `HelpdeskClassificationRequester` y `PlatformClassificationOutageGuard` | técnico: evita que un proveedor colgado ocupe los dos lugares de la cola de Soporte |
| Modelo, proveedor, tamaños y precios máximos de la clasificación de Soporte | `Helpdesk:Classification:*` | técnico y costo: los precios y tamaños definen el máximo que se reserva por pedido y tienen que coincidir con la ruta del proveedor. Cuánto se gasta se decide en pantalla, con los presupuestos diario y mensual. El modelo queda acá por ahora, porque cambiarlo exige revisar también su proveedor y su tarifa |
| Vigencia de la idempotencia | `Idempotency` | técnico |
| Reservas, renovaciones, cierre, latidos y gracia de adjuntos del asistente | valores internos | coordinación técnica; no se editan como variables de entorno |

Los modelos por tarea, la clave y modelo de transcripción y los ajustes operativos de tiempo y subidas se administran en **Asistente → Configuración → Funcionamiento** de Plataforma. Se guardan con motivo y revisión, y se leen de la base sin reiniciar. Los respaldos `Assistant` y `Speech:OpenAI` anteriores sirven para compatibilidad mientras no haya configuración guardada. Cambiar de modelo exige que el catálogo y el adaptador soporten sus capacidades y su forma de facturación.

Los valores de cada clave están en la [Referencia de configuración](/despliegue/referencia).

## Qué pasa si falta

- **Sin valor guardado**, cada pantalla muestra y usa el respaldo o el valor por defecto de su entidad; nada se rompe.
- **Sin clave del asistente**, la app arranca y el chat queda pendiente de configuración.
- **Si se pierde el anillo de Data Protection** o el certificado que lo cifra (`DataProtection:Certificate:Base64`), todo lo que dice «sí» en la columna de cifrado queda ilegible: tokens de Meta, claves de IA y autenticadores. El anillo vive en `platform.DataProtectionKeys` y se respalda con la base; el certificado se guarda aparte, en el gestor de secretos. El chequeo `ai-keyring` de `/health` frena una copia que arranca con otro anillo.

## Dónde está en el código

- Las entidades: [`PlatformSettings`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Settings/PlatformSettings.cs), [`TenantSettings`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Settings/TenantSettings.cs), [`WhatsAppPlatformSettings`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/WhatsApp/WhatsAppPlatformSettings.cs), [`AssistantPlatformSettings`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Assistant/AssistantPlatformSettings.cs) y sus vecinas en `Domain/`.
- El cifrado: [`WhatsAppTokenProtector`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/WhatsAppTokenProtector.cs) y [`AssistantKeyProtector`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AssistantKeyProtector.cs).
- El respaldo de la marca: [`PlatformSettingsService`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformSettingsService.cs).
- La siembra de las cuotas: [`PlatformSeeder`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Seed/PlatformSeeder.cs).

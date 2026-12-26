---
title: "Qué frena el arranque"
icon: "octagon-alert"
description: "Qué se controla al iniciar y qué hacer con cada mensaje."
---

La Api prefiere no arrancar antes que arrancar a medias. Cada configuración que puede dejarla en un estado inseguro o roto se controla al iniciar, y el mensaje nombra la clave que falla, nunca su valor. Esta página sigue el orden en que ocurren los controles, porque el primero que falla es el único que vas a ver en el log.

## 1. Al registrar los servicios

Antes de construir la aplicación, fuera de Development y Testing, se cargan dos certificados. Si fallan, la Api no llega ni a conectarse a la base.

| Qué se controla | Mensaje |
|---|---|
| Los PFX de OpenIddict: `Authentication:Certificates:Signing` y `Encryption`, cada uno con `Base64` o `Path` (gana `Base64`) | `Missing 'Authentication:Certificates:<uso>:Base64' or '…:Path'`, o `'…:Base64' is not valid base64` |
| El PFX de Data Protection: `DataProtection:Certificate:Base64`, con clave privada, y su `Password` si la tiene | `Missing DataProtection:Certificate:Base64 outside Development and Testing`, `… must contain a private key` o `Invalid … or DataProtection:Certificate:Password` |

En Development, OpenIddict usa certificados de desarrollo y Data Protection no cifra su anillo; en Testing, OpenIddict usa claves efímeras.

## 2. La base

| Qué se controla | Mensaje |
|---|---|
| `ConnectionStrings:appdb` existe | `Missing runtime database connection 'appdb'.` |
| En Development: `ConnectionStrings:postgres-bootstrap` y `ConnectionStrings:appdb-admin` existen, y las cadenas usan `mt_owner` y `mt_app` sobre la misma base | `Missing bootstrap database connection.`, `Missing administrator database connection.` o `Bootstrap requires mt_owner and mt_app connections to the same database.` |
| En Development: una base con otra collation y con tablas no se recrea | `The existing database has user tables and cannot be recreated …` |
| Fuera de Development: el rol de la Api y la base, con `RuntimeRoleValidator` | `The runtime role must be unprivileged and the database must use ICU es-AR. Violations: …` |

Cada violación tiene un nombre corto: el rol no es `mt_app` (`role_name`), tiene privilegios de más (`superuser`, `bypassrls`, `createdb`, `createrole`, `privileged_role_membership`, `owner_membership`), es dueño de la base o de una tabla (`database_owner`, `relation_owner`), puede crear en un esquema (`schema_create`), la base no es ICU `es-AR` (`locale_provider`, `icu_locale`) o faltan los esquemas `hangfire` o `messaging` con sus permisos (`background_schema_grants`). Hoy, sobre una base nueva fuera de Development, sale siempre esta última, porque nadie instala Hangfire: ver [Base de datos](/despliegue/base-de-datos).

## 3. La siembra

Fuera de Testing, la Api siembra antes de atender. Mientras no exista ningún operador de Plataforma, exige el operador inicial:

| Qué se controla | Mensaje |
|---|---|
| `Seed:PlatformOwner:Email` existe y es un correo válido | `Seed:PlatformOwner:Email is required when no platform operator exists.` o `… must be a valid email address.` |
| `Seed:PlatformOwner:FirstName` y `LastName` no superan el largo permitido | `Seed:PlatformOwner name parts exceed the allowed length.` |
| `Seed:PlatformOwner:Phone`, si está, es un móvil internacional | `Seed:PlatformOwner:Phone must be an international mobile number.` |
| Si el correo ya existe, es un método verificado y no administrado por una organización | `Seed:PlatformOwner:Email must reference a verified, unmanaged email method.` |
| El `Phone` solo se siembra en la cuenta del operador configurado, nunca en una cuenta común ni en uno que ya verificó otra cuenta | `Seed:PlatformOwner:Phone cannot verify an ordinary account.`, `… requires the configured platform operator.` o `… belongs to another account.` |

La siembra es la misma en todos los ambientes y corre con un lock, así dos copias que arrancan a la vez no la duplican: datos de referencia, el cliente OIDC `web`, los documentos legales, los ajustes de Plataforma (con las cuotas de arranque de `RateLimiting:*`) y lo que aporta cada módulo. Nunca crea personas ni organizaciones de ejemplo. El operador inicial es una cuenta sin acceso Personal ni contraseña, con el correo como método principal verificado; los nombres se aplican solo al crearla, y si el correo ya era de una cuenta, esa cuenta pasa a ser operadora. Con un operador ya creado, los arranques siguientes no tocan sus datos y solo aseguran el `Phone`, si está configurado. `Seed:PlatformOwner:DisplayName` es el nombre de antes: se usa solo si no hay `FirstName` ni `LastName` (una de las dos vacía ya cuenta como cargada).

## 4. Las opciones, al iniciar el host

Después, el host valida todas las opciones registradas con `ValidateOnStart`. Si alguna falla, sale una `OptionsValidationException` con el texto de cada regla rota. Las que más se ven:

- **Redis** (`ConnectionStrings:cache`): obligatoria y válida en todo ambiente; no acepta `redis://`. Fuera de Development y Testing exige contraseña, rechaza `abortConnect=true` y pide TLS 1.2 o 1.3 con control de revocación, salvo `Cache:AllowInsecureInternalConnection=true`. Ver [Redis y caché](/despliegue/redis-y-cache).
- **Correo**: `Email:Delivery=PickupDirectory` solo en Development y Testing; con `Smtp`, `Email:Smtp:Host`, `UserName`, `Password`, `FromName` y `FromAddress` son obligatorias y `Security` tiene que ser `StartTls` o `SslOnConnect`. Ver [Correo](/despliegue/correo).
- **Cliente web**: `Authentication:Clients:Web:RedirectUris` y `PostLogoutRedirectUris` con al menos una URI cada una.
- **Google**: si hay `Authentication:Google:ClientId`, falla sin `ClientSecret` (`Missing Authentication:Google:ClientSecret.`).
- **Recuperación de operadores**: `Authentication:PlatformRecovery:HashKey` de al menos 32 bytes en base64, y lo mismo cada entrada de `PreviousKeys`.
- **WhatsApp**: `PhoneNumberId` sin `AccessToken`; `AppSecret` y `VerifyToken` van juntas; `AppId` y `EmbeddedSignupConfigId` van juntas y piden las dos del webhook; `VerifyToken` de al menos 32 caracteres fuera de Development y Testing; `Authentication:LoginCode:LifetimeMinutes` tiene que ser 10. Ver [WhatsApp y Meta](/despliegue/whatsapp-y-meta).
- **Cola de salida**: la entrega más lenta más `CompletionTimeoutSeconds` tiene que entrar en el apagado del host (`HostOptions:ShutdownTimeout`, 30 s).
- **Asistente**: `Assistant:UseFakeChatClient` solo en Testing o en el E2E aislado.
- **Formularios**: los plazos de las planillas de catálogo (`Forms:CatalogFiles:BodyTimeout` y `RequestTimeout`) y del Excel de respuestas (`Forms:RecordExports:Budget`) no pueden pasar los 5 minutos que dura como mucho la barrera de esas operaciones.
- **Rangos y coherencia**: pools, colas, trabajos programados, vidas de sesión, topes y cuotas se validan con sus rangos; la [Referencia](/despliegue/referencia) dice cuáles.

## 5. Al armar el pipeline

`ForwardedHeaders:TrustAll` combinado con `KnownProxies` o `KnownNetworks`, o una entrada que no es una IP o una red CIDR, frena con `'ForwardedHeaders:…' must be …`. Ver [Dominios y proxies](/despliegue/dominios-y-proxies).

## Lo que no frena y debería

- **`Authentication:Issuer`** no se valida: sin él, OpenIddict deduce el issuer del pedido y los subdominios públicos no se resuelven.
- **`Authentication:LoginCode:HashKey`** se valida recién la primera vez que se usa, no al arrancar.
- **Sin proxies conocidos** fuera de Development la Api arranca igual; la guarda que lo impide está planeada (B6).
- **Colas sin ruta activa.** Una escritura que necesita encolar falla y se revierte. Revisá el [procedimiento de corte](/despliegue/base-de-datos).

## Qué tenés que hacer

Si la Api no arranca, buscá en el log la primera excepción: su mensaje nombra la clave. Corregila en los user-secrets (local) o en la variable de entorno (producción) y volvé a arrancar.

## Dónde está en el código

- [`Program.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Program.cs): el orden de la base y la siembra.
- [`CertificateLoader.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Identity/OpenIddict/CertificateLoader.cs), [`IdentityRegistration.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Identity/IdentityRegistration.cs) y [`RuntimeRoleValidator.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Rls/RuntimeRoleValidator.cs).
- [`PlatformSeeder.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Seed/PlatformSeeder.cs).
- Los validadores `*OptionsValidator` de `Infrastructure/Caching`, `Infrastructure/Messaging` y `Infrastructure/Modules`.

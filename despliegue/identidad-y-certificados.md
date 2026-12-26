---
title: "Identidad y certificados"
icon: "file-key"
description: "El dominio que emite las sesiones y los certificados que las firman."
---

La Api es su propio servidor de identidad: emite los tokens del front con OpenIddict, guarda las cookies y cifra datos con Data Protection. Para eso necesita tres cosas que dependen de cada instalación: el **emisor** (el dominio principal), el **cliente web** con sus direcciones de vuelta, y los **certificados** con que firma, cifra y protege. Google es opcional.

## El emisor

`Authentication:Issuer` es el origen que ve el navegador en el dominio principal, con la barra final: `https://<tu-dominio>/`. Es la autoridad de los tokens y el origen de los subdominios. Tiene que ser **idéntico** a `VITE_AUTH_ISSUER` del front, que se fija al compilarlo ([El front](/despliegue/front)).

En local lo fija el AppHost: le pasa `https://localtest.me:5174/` a la Api y al front. `appsettings.Development.json` trae el mismo valor.

**Qué pasa si falta:** nada lo frena al arrancar. OpenIddict deduce el emisor de cada pedido, que detrás de un proxy no es el correcto, y el origen público queda vacío: no se resuelve ningún subdominio y el tablero `/ops/hangfire` responde 404. En producción cargalo siempre.

## El cliente web

El front es el cliente público `web`, que vuelve a `<origen>/auth/callback` después de entrar y renueva en silencio con `<origen>/silent-renew.html`. Esas direcciones van en `Authentication:Clients:Web:RedirectUris`, y las de después de salir (`<origen>/` y `<origen>/invitacion`) en `Authentication:Clients:Web:PostLogoutRedirectUris`. En local están en `appsettings.Development.json`; en producción se cargan con el dominio real (por ejemplo `Authentication__Clients__Web__RedirectUris__0`).

Los subdominios de las organizaciones no se registran: la Api valida cada uno contra los sitios publicados, sin comodín. **Si alguna de las dos listas queda vacía, la Api no arranca.**

## Los certificados

| Para qué | Claves | En Development | Fuera de Development y Testing |
|---|---|---|---|
| Firmar los tokens | `Authentication:Certificates:Signing:{Base64,Path,Password}` | certificado de desarrollo de OpenIddict | PFX obligatorio |
| Cifrar los tokens | `Authentication:Certificates:Encryption:{Base64,Path,Password}` | ídem | PFX obligatorio |
| Proteger el anillo de Data Protection | `DataProtection:Certificate:{Base64,Password}` | opcional | PFX RSA con clave privada, obligatorio |

En Testing los de OpenIddict son efímeros. En ellos, `Base64` (el PFX entero en base64) gana sobre `Path` (un archivo en disco); en un contenedor conviene `Base64`, cargado como secreto. Usá tres certificados distintos, y ninguno el del sitio HTTPS.

**Qué tenés que hacer en producción:**

1. Generá los tres PFX una sola vez y guardalos fuera de la base y de sus backups.
2. Cargá cada uno en base64 con su contraseña en el gestor de secretos ([Secretos](/despliegue/secretos)).
3. Usá los **mismos** en todas las copias y en cada reinicio. Nunca uno por contenedor.

**Qué pasa si falta:** la Api no arranca. Los mensajes dicen `Missing 'Authentication:Certificates:Encryption:Base64' or 'Authentication:Certificates:Encryption:Path'` (o `Signing`), `Missing DataProtection:Certificate:Base64 outside Development and Testing.`, o que el PFX es inválido o no tiene clave privada. Nunca muestran el valor.

**Por qué el de Data Protection importa tanto:** las claves de Data Protection viven en `platform.DataProtectionKeys`, con el nombre de aplicación `ArquitecturaBaseMultitenant`, y ese certificado las cifra. Con ellas se protegen las cookies, los tokens de Meta, las claves de IA, el contenido de los chats, lo que espera en la cola de salida y los factores de los operadores. Perder el PFX vuelve todo eso ilegible aunque la base esté entera. Una copia con otro anillo no queda lista: lo detecta el chequeo `ai-keyring` ([IA](/despliegue/ia)).

El certificado cifra solo las claves que se crean después de cargarlo. Si un ambiente escribió claves sin él, esas quedan en claro en `platform.DataProtectionKeys` y en sus backups: hay que tratar ese anillo antes de exponer un backup.

## Google

`Authentication:Google:ClientId` (dato de la instalación) y `Authentication:Google:ClientSecret` (secreto). Sin `ClientId` el botón de Google no aparece y todo lo demás funciona; **con `ClientId` y sin secreto, la Api no arranca**. En la consola de Google, en el cliente OAuth, registrá como URI de redirección autorizada:

- en local, `https://localtest.me:5174/signin-google`;
- en producción, `https://<tu-dominio>/signin-google`.

## Rotación

- **Las claves de Data Protection rotan solas** y quedan en el anillo; la nueva recibe su control en el próximo arranque.
- **La clave de los códigos de recuperación de operadores** (`Authentication:PlatformRecovery:HashKey`) rota en dos despliegues con `Authentication:PlatformRecovery:PreviousKeys` (`Authentication__PlatformRecovery__PreviousKeys__0`), porque en cada despliegue conviven dos versiones y un código emitido por una copia tiene que verificar en la otra: primero la nueva entra en la lista, así todas la aceptan sin emitir con ella; en el despliegue siguiente pasa a `HashKey` y la saliente queda en la lista hasta que no queden códigos suyos. Los códigos se verifican además contra `Authentication:LoginCode:HashKey`, un respaldo transitorio que sigue en el código.
- **La clave de los códigos de ingreso** (`Authentication:LoginCode:HashKey`) también es la de las huellas HMAC de las direcciones IP y de los destinos que cuentan las cuotas y los topes diarios: tiene que ser la misma en todas las copias, y se cambia al empezar un día UTC para no vaciar los contadores a mitad del día. Ojo: no se valida al arrancar, así que si falta, la falla aparece al primer código.
- **Los certificados no se pueden rotar todavía.** Las listas `Previous` de `Authentication:Certificates:{Signing,Encryption}` y `DataProtection:Certificate`, para emitir con el nuevo y leer con los anteriores, son **plan** (tarea B4 de la [Etapa 10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-despliegue/plan.md)). Hasta entonces, cambiar un certificado invalida los tokens o deja ilegible lo protegido.

Las vidas de los tokens están en la [Referencia de configuración](/despliegue/referencia).

## Dónde está en el código

- Emisor, endpoints y certificados de OpenIddict: [`OpenIddictRegistration.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Identity/OpenIddict/OpenIddictRegistration.cs) y [`CertificateLoader.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Identity/OpenIddict/CertificateLoader.cs).
- Data Protection y Google: [`IdentityRegistration.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Identity/IdentityRegistration.cs).
- El cliente web: [`WebClientOptions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Configuration/Auth/WebClientOptions.cs).
- El origen público: [`PublicOrigin.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/RequestContext/PublicOrigin.cs).

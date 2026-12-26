---
title: "Secretos"
icon: "key-round"
description: "Qué claves hacen falta, dónde van y cómo se generan."
---

Un secreto es un valor que no puede quedar en el repo: contraseñas, claves de firma, certificados y tokens de proveedores. En local van en los **user-secrets** de .NET, fuera de la carpeta del proyecto. En producción van en **variables de entorno** que llena el gestor de secretos del host. No hay `appsettings.Production.json`, y ningún valor real pasa por un archivo commiteado ni por un chat.

## Dónde va cada valor

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#FFF7ED','primaryBorderColor':'#EA580C','primaryTextColor':'#7C2D12','lineColor':'#EA580C','edgeLabelBackground':'#FFF7ED','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["¿Es una clave o un dato de tu instalación?"] -->|"Sí"| B["User-secrets en tu PC, variables de entorno en producción"]
  A -->|"No"| C["¿Es un tope, un plazo o un cupo?"]
  C -->|"Sí"| D["Se carga en pantalla"]
  C -->|"No"| E["Es un ajuste técnico: appsettings.json, en el repo"]
```

**Por ejemplo:** la contraseña del correo es `Email:Smtp:Password` en los user-secrets de tu PC. En producción, la misma clave es la variable `Email__Smtp__Password`. Cuántos meses se guardan los ingresos, en cambio, se cambia [en pantalla](/despliegue/en-pantalla).

## La plantilla

[`docs/operations/secretos.plantilla.json`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/operations/secretos.plantilla.json) tiene la forma del JSON que se carga en local, con una descripción en lugar de cada valor. Hoy cubre:

- `Authentication:LoginCode:HashKey` y `Authentication:PlatformRecovery:HashKey`;
- `Authentication:Google:ClientId` y `ClientSecret`;
- `Email:Smtp:UserName`, `FromAddress` y `Password`;
- `Seed:PlatformOwner:Email`, obligatoria mientras no haya un operador;
- `DataProtection:Certificate:Base64`;
- `Assistant:Platform:ApiKey`;
- `WhatsApp:PhoneNumberId`, `AppId`, `EmbeddedSignupConfigId`, `AccessToken`, `AppSecret` y `VerifyToken`.

**Le falta**, comparada con lo que lee el código:

- las opcionales `Seed:PlatformOwner:FirstName`, `LastName` y `Phone`;
- `DataProtection:Certificate:Password`, si el PFX tiene contraseña;
- `Speech:OpenAI:ApiKey`, la de la transcripción de audios;
- todo lo que solo existe en producción: `ConnectionStrings:appdb`, `ConnectionStrings:cache`, `Authentication:Issuer`, `Authentication:Clients:Web:*` y los certificados de OpenIddict `Authentication:Certificates:Signing:*` y `Authentication:Certificates:Encryption:*`.

La lista completa, con cuáles son secretas y cuáles obligatorias en producción, está en la [Referencia de configuración](/despliegue/referencia).

## Qué tenés que hacer en local

1. **Copiá la plantilla fuera del repo** (por ejemplo a `%USERPROFILE%\secrets\ArquitecturaBaseMultitenant\secretos.json`), completá los valores y borrá las claves que no uses.
2. **Cargala en la Api:**

   ```powershell
   ./scripts/secretos/cargar-desde-archivo.ps1 -Archivo "$env:USERPROFILE\secrets\ArquitecturaBaseMultitenant\secretos.json"
   ```

   El script se niega a leer un archivo que esté dentro del repo, comprueba que sea JSON y lo pasa entero a `dotnet user-secrets set` de `src/ArquitecturaBaseMultitenant.Api`.

3. **O importalos de ArquitecturaBase**, si ya la tenés configurada en la misma máquina:

   ```powershell
   ./scripts/secretos/importar-desde-arquitecturabase.ps1
   ```

   Copia seis claves (`Authentication:Google:ClientSecret`, `Authentication:LoginCode:HashKey`, `Email:Smtp:Password` y `WhatsApp:AccessToken`, `AppSecret` y `VerifyToken`) sin mostrarlas, y genera `Authentication:PlatformRecovery:HashKey` si falta. Los datos de la instalación (`ClientId`, `UserName`, `FromAddress`, `PhoneNumberId`) y `Seed:PlatformOwner:Email` los cargás vos.

4. **Una clave suelta** se carga así:

   ```powershell
   dotnet user-secrets set "Seed:PlatformOwner:Email" "<tu-valor>" --project src/ArquitecturaBaseMultitenant.Api
   ```

   Para que el valor no quede en pantalla ni en el historial de la consola:

   ```powershell
   $s = Read-Host "Email:Smtp:Password" -AsSecureString
   dotnet user-secrets set "Email:Smtp:Password" (New-Object System.Net.NetworkCredential('', $s)).Password --project src/ArquitecturaBaseMultitenant.Api | Out-Null
   Remove-Variable s
   ```

5. **Verificá qué falta**, sin que se muestre ningún valor:

   ```powershell
   ./scripts/secretos/verificar.ps1
   ```

Las contraseñas de la base no van en la Api sino en los user-secrets del AppHost: ver [Levantar en local](/despliegue/levantar-en-local).

## Lo que `verificar.ps1` no ve

- Pide `Seed:PlatformOwner:DisplayName` como requerida, pero el código la trata como legado: solo la usa si no hay `FirstName` ni `LastName`. Tampoco mira esas dos.
- Marca como requeridas `Authentication:Google:ClientSecret` y las de WhatsApp, que el código pide solo si cargaste su pareja (`ClientId`, `PhoneNumberId`, la otra mitad del webhook).
- No revisa el issuer, las conexiones ni los certificados de OpenIddict. Con `-Ambiente Production` suma solo `DataProtection:Certificate:Base64`.
- Lee solo user-secrets: no sirve para revisar un host de producción.

## En producción

Cada clave va como variable de entorno, con `__` en lugar de los dos puntos: `Authentication:LoginCode:HashKey` pasa a ser `Authentication__LoginCode__HashKey`, y el primer elemento de `Authentication:Clients:Web:RedirectUris` es `Authentication__Clients__Web__RedirectUris__0`. Las cargá el gestor de secretos del host, nunca un archivo de la imagen. Los certificados viajan en base64 (`…:Base64`), porque en un contenedor no hay disco donde dejarlos.

El plan de despliegue suma después dos claves que hoy **no existen**: `Migrations:ConnectionString`, la cadena de `mt_owner` que recibe solo el migrador (B11), y las listas `Previous` de los certificados para rotarlos (B4). Ver [Despliegue en Azure](/despliegue/azure).

## Que no entren al repo

Los dos repos son públicos: una clave subida queda a la vista y hay que rotarla, porque borrar el commit no alcanza.

- **Los datos de la instalación tampoco van en un json versionado.** `Authentication:Google:ClientId`, `Email:Smtp:UserName`, `Email:Smtp:FromAddress`, `WhatsApp:PhoneNumberId`, `WhatsApp:AppId` y `WhatsApp:EmbeddedSignupConfigId` no son secretos, pero son de cada instalación: van en user-secrets o en variables de entorno. `StartupConfigurationTests` falla si aparecen en `appsettings.json` o `appsettings.Development.json`, igual que los secretos.
- **`.gitignore`** deja afuera `.env`, `.env.*` (salvo `.env.example`), `*.pem`, `*.key`, `*.pfx` y `client_secret_*.json`.
- **El CI busca claves con gitleaks** ([`secretos.yml`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.github/workflows/secretos.yml), uno en cada repo): en un PR revisa sus commits y en `main`, todo el historial. GitHub, además, frena al subir las claves de los proveedores que reconoce, pero no una contraseña de base ni una clave propia.
- **No hay hook previo al commit.** El freno es el CI, que actúa después de subir.

**Si gitleaks encuentra una clave real:** primero se rota. Después, para que `main` vuelva a verde, la huella del hallazgo (`Fingerprint:` en el log) va a `.gitleaksignore` con su motivo. Las excepciones de `.gitleaks.toml`, acotadas por regla, ruta y valor exacto, son solo para valores inventados que siguen en el código.

## Qué pasa si falta

Un secreto obligatorio que falta frena el arranque con un mensaje que nombra la clave y nunca el valor ([Qué frena el arranque](/despliegue/arranque)). Hay una excepción: `Authentication:LoginCode:HashKey` no se valida al arrancar, así que su falta aparece recién la primera vez que alguien pide un código.

**Perder un secreto también rompe cosas.** El certificado de Data Protection cifra el anillo de claves que protege tokens de Meta, claves de IA y factores de los operadores: si se pierde, todo eso queda ilegible. Cambiar `Authentication:LoginCode:HashKey` invalida los códigos ya emitidos y los contadores diarios por IP de WhatsApp.

## Dónde está en el código

- [`scripts/secretos/`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/secretos): los tres scripts.
- Los IDs de user-secrets están en los `.csproj` de la [Api](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/ArquitecturaBaseMultitenant.Api.csproj) y del [AppHost](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.AppHost/ArquitecturaBaseMultitenant.AppHost.csproj).

---
title: "Levantar en local"
---

En local todo lo levanta Aspire: un solo comando arranca PostgreSQL y Redis en contenedores, la Api y el front de Vite. La Api prepara la base sola la primera vez: crea los roles, la base con collation ICU `es-AR`, aplica las migraciones, instala Hangfire y siembra los datos de referencia y el operador inicial. Vos tenés que dejar listos los requisitos, cargar unos pocos secretos y las tres contraseñas de la base.

## Requisitos

- **.NET SDK 10.0.400** o un parche posterior de esa banda (lo fija [`global.json`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/global.json)).
- **Aspire CLI**, para correr `aspire run`. El AppHost usa `Aspire.AppHost.Sdk/13.6.5`.
- **Docker Desktop abierto.** PostgreSQL y Redis corren en contenedores persistentes, con los volúmenes `arquitecturabase-multitenant-pgdata` y `arquitecturabase-multitenant-redisdata`. PostgreSQL publica el puerto 5434.
- **Node con npm.** El CI usa Node 24. El front tiene que estar en la carpeta hermana `ArquitecturaBaseMutitenantFront`, al lado de este repo: el AppHost lo busca ahí y lo corre con npm.
- **El certificado de desarrollo de .NET confiable**, porque el front se sirve por HTTPS con ese certificado:

  ```powershell
  dotnet dev-certs https --trust
  ```

- **DNS público.** El dominio de desarrollo es `localtest.me`, un nombre público que resuelve a `127.0.0.1`, igual que cualquier `<slug>.localtest.me`. Así se prueban los subdominios de los sitios públicos sin tocar el archivo `hosts`.

## Qué tenés que hacer

1. **Cargá los secretos de la Api.** Los mínimos para arrancar en Development son `Authentication:LoginCode:HashKey`, `Authentication:PlatformRecovery:HashKey` y `Seed:PlatformOwner:Email`, más las credenciales de SMTP (`Email:Smtp:UserName`, `Email:Smtp:FromAddress` y `Email:Smtp:Password`), porque `appsettings.Development.json` trae `Email:Delivery=Smtp`. Cómo cargarlos está en [Secretos](/despliegue/secretos). Una clave de 32 bytes se genera así:

   ```powershell
   [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
   ```

   Si no querés mandar correos de verdad, cambiá el transporte a archivos: los correos quedan en `src/ArquitecturaBaseMultitenant.Api/.emails` y no hace falta SMTP.

   ```powershell
   dotnet user-secrets set "Email:Delivery" "PickupDirectory" --project src/ArquitecturaBaseMultitenant.Api
   ```

   Google, WhatsApp, la IA y el certificado de Data Protection son opcionales en Development.

2. **Cargá las contraseñas de la base en el AppHost.** Son tres parámetros secretos de Aspire, que no tienen valor por defecto:

   ```powershell
   dotnet user-secrets set "Parameters:postgres-password" "<tu-valor>" --project src/ArquitecturaBaseMultitenant.AppHost
   dotnet user-secrets set "Parameters:mt-owner-password" "<tu-valor>" --project src/ArquitecturaBaseMultitenant.AppHost
   dotnet user-secrets set "Parameters:mt-app-password" "<tu-valor>" --project src/ArquitecturaBaseMultitenant.AppHost
   ```

   `postgres-password` es la del superusuario del contenedor; `mt-owner-password`, la del dueño de la base, y `mt-app-password`, la del rol con el que corre la Api. La contraseña de Redis (`redis-password`) la genera Aspire la primera vez y la guarda en los mismos user-secrets.

3. **Opcional: el túnel para el webhook de Meta.** Con `DevTunnel:Enabled=true` (y, si ya tenés uno, `DevTunnel:TunnelId`) en los user-secrets del AppHost, Aspire expone la Api por un Dev Tunnel. Hace falta la sesión de `devtunnel user login`. El detalle está en [WhatsApp y Meta](/despliegue/whatsapp-y-meta).

4. **Levantá todo desde la raíz del repo:**

   ```powershell
   aspire run
   ```

   El panel de Aspire muestra el link del front, `https://localtest.me:5174`. Al terminar, apagalo con `aspire stop`.

5. **Entrá la primera vez como operador.** Abrí `https://localtest.me:5174/plataforma`: te lleva a ingresar. Pedí el código con el correo que pusiste en `Seed:PlatformOwner:Email` y, como es una cuenta de Plataforma, después te pide dar de alta un autenticador (TOTP) y guardar los ocho códigos de recuperación. Desde ahí creás organizaciones e invitás personas.

6. **Para el botón de Google**, registrá `https://localtest.me:5174/signin-google` como URI de redirección del cliente OAuth en la consola de Google. Sin `Authentication:Google:ClientId` el botón no aparece y el ingreso por código sigue andando.

## Qué pasa si falta

- **Sin Docker abierto**, PostgreSQL y Redis no arrancan y la Api queda esperándolos.
- **Sin los tres parámetros de la base**, Aspire no puede armar las cadenas de conexión. No está comprobado si el panel los pide o si el recurso queda sin arrancar: cargalos antes.
- **Sin un secreto obligatorio de la Api**, la Api no arranca y el log nombra la clave. La lista completa está en [Qué frena el arranque](/despliegue/arranque).
- **El certificado de .NET no cubre `localtest.me`.** En Windows, al levantar el front con Aspire en desarrollo, Vite busca `%LOCALAPPDATA%\ArquitecturaBaseMultitenant\https\localtest.me.pfx`. Usá un certificado de servidor de confianza para `localtest.me` y `*.localtest.me` (un nivel de subdominios). El PFX incluye la clave privada, con contraseña vacía. Guardalo fuera del repo, con acceso solo para tu usuario. Confiá únicamente en la parte pública del certificado local que generaste. Para renovarlo, reemplazá el PFX, actualizá la confianza y reiniciá Aspire. Sin ese archivo o en el recorrido aislado, se conserva el certificado de Aspire.
- **Si entrás por `localhost`** en lugar de `localtest.me`, el front muestra «Esta página no está disponible»: solo reconoce el host del issuer.

## Dónde está en el código

- [`AppHost.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.AppHost/AppHost.cs): los parámetros, los recursos, el issuer fijo `https://localtest.me:5174/` que reciben la Api (`Authentication__Issuer`) y el front (`VITE_AUTH_ISSUER`), el puerto 5174 del front y el túnel.
- [`Program.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Program.cs): en Development llama a `DatabaseBootstrapExtensions.BootstrapAsync` y después siembra.
- [`appsettings.Development.json`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/appsettings.Development.json): el issuer, las URI del cliente `web` y `Email:Delivery=Smtp`.
- El modo E2E aislado (`MT_E2E_ISOLATED=1`) usa otra base efímera en el puerto 5435 y contraseñas generadas: está en la guía [e2e-whatsapp](/guides/e2e-whatsapp).

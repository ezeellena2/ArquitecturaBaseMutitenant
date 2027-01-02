---
title: "Levantar en local"
sidebarTitle: "Levantar en tu máquina"
icon: "laptop"
description: "Qué instalar, qué claves cargar y cómo entrar la primera vez."
---

En local todo lo levanta Aspire: un solo comando arranca PostgreSQL, Redis y RabbitMQ en contenedores, la Api y el front de Vite. La Api prepara la base sola la primera vez: crea los roles, la base con collation ICU `es-AR`, aplica las migraciones, instala Hangfire y siembra los datos de referencia y el operador inicial. Vos tenés que dejar listos los requisitos, cargar unos pocos secretos y las tres contraseñas de la base.

## Qué pasa con `aspire run`

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#FFF7ED','primaryBorderColor':'#EA580C','primaryTextColor':'#7C2D12','lineColor':'#EA580C','edgeLabelBackground':'#FFF7ED','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Cargás los secretos, una sola vez"] --> B["Corrés aspire run"]
  B --> C["Arrancan PostgreSQL, Redis y RabbitMQ"]
  C --> D["Arranca la Api y prepara la base"]
  D --> E["Arranca el front"]
  E --> F["Abrís https://localtest.me:5174"]
```

**Por ejemplo:** la primera vez pedís el código para entrar como operador y no llega a ningún correo. Queda en un archivo de tu PC, y el paso 5 trae el comando que lo muestra.

## Requisitos

- **.NET SDK 10.0.400** o un parche posterior de esa banda (lo fija [`global.json`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/global.json)).
- **Aspire CLI 13.6 o posterior**, para correr `aspire run`: el AppHost usa `Aspire.AppHost.Sdk/13.6.5`. Se instala con `irm https://aspire.dev/install.ps1 | iex` y se comprueba con `aspire --version`.
- **PowerShell 7** (`pwsh`). Con el que trae Windows falla el comando que genera las claves.
- **Docker Desktop abierto.** PostgreSQL, Redis y RabbitMQ corren en contenedores persistentes, con los volúmenes `arquitecturabase-multitenant-pgdata`, `arquitecturabase-multitenant-redisdata` y `arquitecturabase-multitenant-rabbitdata`. Los tres hacen falta: sin RabbitMQ no sale ni el código para ingresar. PostgreSQL publica el puerto 5434.
- **Node con npm.** El CI usa Node 24.
- **Los dos repositorios, uno al lado del otro y con su nombre exacto** (`Mutitenant`, sin la «l»): el AppHost busca el front en la carpeta hermana y lo corre con npm.

  ```powershell
  git clone -c core.longpaths=true https://github.com/ezeellena2/ArquitecturaBaseMutitenant.git && pwsh ./ArquitecturaBaseMutitenant/scripts/hooks/instalar.ps1 -ClonarFront
  ```

  Este comando para PowerShell 7 descarga el back, ejecuta su instalador de confianza y descarga el front. En cada carpeta activa los controles de Git. Si ya tenés ambos repositorios, desde el back usá `pwsh scripts/hooks/instalar.ps1`. [Qué se activa y cómo comprobarlo](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/hooks/README.md#instalación).

- **El certificado de desarrollo de .NET**, porque todo se sirve por HTTPS. Cubre `localhost` y no `localtest.me`: la primera vez el navegador avisa. Podés seguir igual o [sacar el aviso](#sacar-el-aviso-del-certificado).

  ```powershell
  dotnet dev-certs https --trust
  ```

- **DNS público.** El dominio de desarrollo es `localtest.me`, un nombre público que resuelve a `127.0.0.1`, igual que cualquier `<slug>.localtest.me`. Así se prueban los subdominios de los sitios públicos sin tocar el archivo `hosts`.

## Qué tenés que hacer

Corré los comandos desde la raíz de este repo, en PowerShell 7.

1. **Cargá los secretos de la Api.** Son dos claves al azar, el correo de quien va a operar la plataforma y cómo salen los correos. Este bloque alcanza para arrancar, con los correos guardados en archivos en lugar de mandarlos:

   ```powershell
   $api = 'src/ArquitecturaBaseMultitenant.Api'
   function Nueva { [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)) }
   dotnet user-secrets set "Authentication:LoginCode:HashKey" (Nueva) --project $api | Out-Null
   dotnet user-secrets set "Authentication:PlatformRecovery:HashKey" (Nueva) --project $api | Out-Null
   dotnet user-secrets set "Seed:PlatformOwner:Email" "operador@example.test" --project $api
   dotnet user-secrets set "Email:Delivery" "PickupDirectory" --project $api
   ```

   Para mandar correos de verdad, dejá `Email:Delivery` como viene (`Smtp`) y cargá las tres credenciales de [Correo](/despliegue/correo). Google, WhatsApp, la IA y el certificado de Data Protection son opcionales en Development: [Secretos](/despliegue/secretos).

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

   **El código.** Con los correos en archivos, cada mensaje es un `.eml` en `src/ArquitecturaBaseMultitenant.Api/.emails`. Este comando muestra el código del más nuevo:

   ```powershell
   (Get-ChildItem src/ArquitecturaBaseMultitenant.Api/.emails | Sort-Object LastWriteTime | Select-Object -Last 1 | Select-String '^\d{6}$' | Select-Object -First 1).Line
   ```

6. **Para ver la aplicación como empresa,** abrí `https://localtest.me:5174/registro/empresa` y registrate con otro correo, aunque sea inventado. Quedás como Dueño de una organización nueva. Las cuentas para probar permisos y aislamiento están en [Recorridos de QA](/manual/pruebas/index).

7. **Para el botón de Google**, registrá `https://localtest.me:5174/signin-google` como URI de redirección del cliente OAuth en la consola de Google. Sin `Authentication:Google:ClientId` el botón no aparece y el ingreso por código sigue andando.

## Qué pasa si falta

- **Sin Docker abierto**, PostgreSQL, Redis y RabbitMQ no arrancan y la Api queda esperándolos.
- **Sin los tres parámetros de la base**, Aspire no puede armar las cadenas de conexión: cargalos antes.
- **Sin un secreto obligatorio de la Api**, la Api no arranca y el log nombra la clave. La lista completa está en [Qué frena el arranque](/despliegue/arranque).
- **Si entrás por `localhost`** en lugar de `localtest.me`, el front muestra «Esta página no está disponible»: solo reconoce el host del issuer.

## Sacar el aviso del certificado

En Windows, el front usa `%LOCALAPPDATA%\ArquitecturaBaseMultitenant\https\localtest.me.pfx` si existe. Creá ese certificado para `localtest.me` y un nivel de subdominios, en PowerShell 7 y una sola vez:

```powershell
$dir = "$env:LOCALAPPDATA\ArquitecturaBaseMultitenant\https"
New-Item -ItemType Directory -Force $dir | Out-Null
$clave = [Security.Cryptography.RSA]::Create(2048)
$pedido = [Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=localtest.me', $clave,
    [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
$nombres = [Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
$nombres.AddDnsName('localtest.me'); $nombres.AddDnsName('*.localtest.me')
$pedido.CertificateExtensions.Add($nombres.Build())
$cert = $pedido.CreateSelfSigned([DateTimeOffset]::Now.AddDays(-1), [DateTimeOffset]::Now.AddYears(1))
[IO.File]::WriteAllBytes("$dir\localtest.me.pfx", $cert.Export('Pfx', ''))
[IO.File]::WriteAllBytes("$dir\localtest.me.cer", $cert.Export('Cert'))
Import-Certificate -FilePath "$dir\localtest.me.cer" -CertStoreLocation Cert:\CurrentUser\Root
```

El último renglón le dice a Windows que confíe en la parte pública, y Windows te pide confirmarlo. El `.pfx` tiene la clave privada, sin contraseña: no lo saques de esa carpeta. Reiniciá Aspire. Vence al año: repetí los pasos.

## Dónde está en el código

- [`AppHost.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.AppHost/AppHost.cs): los parámetros, los recursos, el issuer fijo `https://localtest.me:5174/` que reciben la Api (`Authentication__Issuer`) y el front (`VITE_AUTH_ISSUER`), el puerto 5174 del front y el túnel.
- [`Program.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Program.cs): en Development llama a `DatabaseBootstrapExtensions.BootstrapAsync` y después siembra.
- [`appsettings.Development.json`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/appsettings.Development.json): el issuer, las URI del cliente `web` y `Email:Delivery=Smtp`.
- El modo E2E aislado (`MT_E2E_ISOLATED=1`) usa otra base efímera en el puerto 5435 y contraseñas generadas: está en la guía [Probar WhatsApp sin Meta](/guides/e2e-whatsapp).

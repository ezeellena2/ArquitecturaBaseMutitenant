---
title: "El front"
icon: "app-window"
description: "Cómo se compila y quién lo sirve."
---

El front es una aplicación React compilada con Vite, en el repositorio hermano `ArquitecturaBaseMutitenantFront`. En desarrollo lo sirve el servidor de Vite, que le pasa a la Api las rutas del backend. En producción no hay servidor de Vite: la Api sirve el build desde su carpeta `wwwroot`, en el mismo origen de cada host. Así no hay CORS ni dominios aparte para la API.

## Qué tenés que hacer

### En local

`aspire run` levanta el front solo, desde la carpeta hermana `../ArquitecturaBaseMutitenantFront`, con `npm`, en `https://localtest.me:5174`. El AppHost le pasa `VITE_AUTH_ISSUER=https://localtest.me:5174/`, el puerto y la dirección de la Api. Lo único que necesitás es tener los dos repositorios uno al lado del otro y Node instalado; el CI del front usa Node 24 ([Levantar en local](/despliegue/levantar-en-local)).

Para trabajar solo en el front, dejá Aspire andando para la Api, frená el recurso `front` en su panel, que usa el mismo puerto, y corré en la carpeta del front:

```powershell
$env:MT_E2E_ISOLATED = '0'
npm run dev
```

Sin esa variable, o sin el [certificado de `localtest.me`](/despliegue/levantar-en-local#sacar-el-aviso-del-certificado), Vite sirve por HTTP y no se puede ingresar.

El servidor de desarrollo lee estas variables de Node (no llegan al navegador):

| Variable | Para qué | Si falta |
|---|---|---|
| `services__api__https__0` | la dirección de la Api, que inyecta Aspire | se usa `API_HTTPS` |
| `API_HTTPS` | la dirección de la Api, si lo levantás a mano | `https://localhost:7280` |
| `PORT` | el puerto; si está ocupado, no arranca | `5174` |
| `MT_E2E_ISOLATED` | con `0`, que pone Aspire, sirve HTTPS con el certificado de `localtest.me`. Con `1`, apaga la recarga en caliente para el recorrido | HTTP y recarga prendida |

El servidor escucha en `127.0.0.1` y acepta los hosts `.localtest.me`, así funcionan también los subdominios de las organizaciones.

### El proxy de desarrollo

Vite manda a la Api `/api`, `/account`, `/connect`, `/signin-google`, `/.well-known`, `/webhooks`, `/mcp`, `/health`, `/alive` y `/ops`, y en modo desarrollo también `/swagger` y `/openapi`. Conserva el `Host` original, acepta el certificado de desarrollo y pasa WebSockets. La lista es la misma que la de la Api y se cambian juntas ([Dominios y proxies](/despliegue/dominios-y-proxies#los-prefijos-del-backend)).

### La variable del navegador

El front lee una sola variable propia: **`VITE_AUTH_ISSUER`**, el dominio principal. Vite la escribe dentro del build **al compilar**, así que cambiarla después no tiene efecto: hay que volver a compilar. Tiene que ser **idéntica** a `Authentication:Issuer` de la Api ([Identidad y certificados](/despliegue/identidad-y-certificados)). Fuera de eso, el front usa `import.meta.env.DEV` para cargar datos de ejemplo del asistente solo en desarrollo.

Con ese valor, el cliente OIDC `web` se arma así: entra y sale navegando al dominio principal, y vuelve a `<origen>/auth/callback`; renueva en silencio con `<origen>/silent-renew.html`; pide tokens, datos del usuario y revocaciones a su propio origen. El alta embebida de WhatsApp no usa variables del front: recibe sus datos de la Api.

### El build de producción

```powershell
$env:VITE_AUTH_ISSUER = "https://<tu-dominio>/"
npm run build
```

`npm run build` corre `tsc -b` y `vite build`, y después compila la [vista de acciones para otros programas](/features/mcp#revisar-y-confirmar-en-una-vista) en `dist/mcp-views/accion.html`, un solo archivo. Deja en `dist/` dos páginas de entrada, `index.html` y `silent-renew.html`, con sus archivos. Ese contenido va a la carpeta `wwwroot` de la Api. Con `wwwroot/index.html` presente, la Api:

- sirve los archivos que existen;
- devuelve `index.html` en cada navegación del navegador que no es de la Api, con `Cache-Control: no-cache`, para que después de un despliegue no se pidan archivos viejos;
- da 404 a un archivo que no existe y a una ruta de los prefijos del backend, nunca el `index.html`.

## Qué pasa si falta

- **Sin `VITE_AUTH_ISSUER` al compilar**, el build queda con `https://localtest.me:5174/` adentro: en producción el ingreso apunta a la máquina de quien lo abre y no funciona. Nada lo frena.
- **Si el emisor del front y el de la Api no coinciden**, el ingreso falla.
- **Sin `wwwroot/mcp-views/accion.html`**, la dirección `/mcp/vistas` contesta en texto, con el enlace a la aplicación, y queda un aviso en los registros.
- **Sin `wwwroot/index.html`**, la Api no sirve el front: en desarrollo es lo esperado, porque lo sirve Vite.
- **Si se agrega un prefijo del backend solo en la Api**, en desarrollo esas rutas las contesta Vite con el front.

## Lo planeado

No existe hoy el paso que compila el front con el emisor de producción y lo copia a `wwwroot`. Es **plan** de la [Etapa 10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-despliegue/plan.md): la tubería de despliegue compila el front con los dos repositorios en commits fijos y lo mete en la imagen de la Api (tareas B4 y F3), con la compresión y la caché de un año para `/assets` (tarea B4). Ver [Despliegue en Azure](/despliegue/azure).

## Dónde está en el código

- El emisor del front: [`src/auth/issuer.ts`](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/auth/issuer.ts).
- El cliente OIDC: [`src/auth/authConfig.ts`](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/auth/authConfig.ts).
- El servidor de desarrollo, el proxy y las entradas del build: [`vite.config.ts`](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/vite.config.ts).
- Los comandos: [`package.json`](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/package.json).
- Cómo lo levanta Aspire: [`AppHost.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.AppHost/AppHost.cs).
- Cómo lo sirve la Api: [`SpaExtensions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Hosting/SpaExtensions.cs) y [`Program.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Program.cs).

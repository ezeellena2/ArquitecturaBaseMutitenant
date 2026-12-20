# Etapa 10 · Borde y bots (plan, parte)

_Fecha de origen · 2026-10-16_

**Estado:** pendiente · es parte del [plan de la E10](../10-despliegue/plan.md), que la nombra en sus tareas B8, B9, B10 y F7 y en la I1. Quien programe cualquiera de esas tareas lee los dos archivos. Pedido del usuario del 2026-12-12: barreras contra bots, scraping y ataques antes de subir el proyecto, explícitas y detalladas.

## 1. Qué hay y qué se suma

**Ya está y no cambia:** las cuotas compartidas entre copias ([cuotas](../../../rules/cuotas.md), los perfiles `loginCode` y `loginVerify` en las rutas de ingreso), el bloqueo de la cuenta por fallos, el vencimiento de los códigos, los topes de correo ([ADR 0063](../../../decisions/0063-topes-de-correo-de-la-plataforma.md)), el TOTP de los operadores, la CSP, HSTS y las cookies seguras ([api-http](../../../rules/api-http.md)), y el aislamiento por RLS. El ingreso es por código o Google, sin contraseñas: no hay *credential stuffing*.

**Se suman tres capas:**

| Capa | Qué frena | Dónde |
|---|---|---|
| Cloudflare como proxy delante de la Api | DDoS, ataques conocidos (WAF), bots de IA y escáneres, antes de gastar CPU de la Api | §2, B8, [Despliegue](../../../despliegue/azure.md#el-borde-cloudflare) |
| Turnstile (captcha) en los pedidos de código | Un bot que pide códigos en masa: bombardea casillas ajenas y gasta el cupo de correos y de WhatsApp | §3, B9, F7 |
| Métricas y alertas de seguridad | Enterarse de un ataque mientras pasa | §4, B10 |

**Queda afuera de la E10** (en el [backlog](../../../backlog.md)): passkeys, segundo factor para dueños de empresas y aviso de ingreso desde un dispositivo nuevo. **Tampoco se bloquean países:** cambiaría quién puede usar el producto, y lo decide el usuario si hace falta más adelante.

## 2. Cloudflare como proxy (B8)

### 2.1 Decisiones

- **Cambia P5 del runbook:** de «solo DNS» a **proxy prendido** (nube naranja) para el dominio y `*`. El plan gratis alcanza. Universal SSL cubre el dominio y el primer nivel de subdominios, que es donde viven las organizaciones (`<slug>.dominio`).
- **Certificado del origen:** **Cloudflare Origin CA** (hasta 15 años), en modo SSL **Full (strict)**. Reemplaza al comodín de Let's Encrypt y saca la renovación cada 90 días que pedía B7 (3), porque Container Apps no renueva un certificado subido. Solo Cloudflare confía en él, cosa que no importa con el origen cerrado (abajo). Si un día se saca Cloudflare, vuelve el de Let's Encrypt.
- **Sin «Bot Fight Mode».** En el plan gratis no admite excepciones y desafiaría el webhook de Meta (`/webhooks/whatsapp`) y a los clientes de `POST /mcp`, que no son navegadores. En su lugar: el WAF administrado gratis y «Block AI bots» (frena a los robots de IA que copian contenido).
- **Sin desafíos del borde** («Managed Challenge», «JS Challenge») en `/api`, `/connect`, `/signin-google`, `/webhooks` ni `/mcp`: un desafío devuelve HTML a un pedido de la SPA o de un cliente MCP y lo rompe. El captcha va en la app (§3).
- **Una regla de límite en el borde** (el plan gratis trae una): `POST` a `/api/auth/*`, más de 30 pedidos en 10 segundos por IP, bloquea 10 segundos. Es un respaldo grueso, para que una ráfaga no llegue a la Api; los límites finos siguen siendo las cuotas de la app.
- **Caché:** la de siempre, por extensión de archivo, con el `Host` en la clave. Ninguna regla «Cache Everything»: `/api/public-site/logo` y el HTML cambian según el subdominio.

### 2.2 El origen cerrado

Sin esto, un atacante le pega directo a la dirección de Azure (`<app>.<región>.azurecontainerapps.io` o la IP del ingress) y se saltea todo el borde.
- La restricción de IP del ingress de Container Apps en modo **Allow**, con los rangos IPv4 de `https://www.cloudflare.com/ips-v4`. Las reglas son todas del mismo tipo (no se mezclan Allow y Deny) y en CIDR. El ingress de ACA es IPv4.
- `scripts/deploy` las carga en cada despliegue (`az containerapp ingress access-restriction set`) desde una copia versionada de la lista, `scripts/deploy/cloudflare-ips-v4.txt`, y **falla** si la lista publicada hoy no coincide con la copia, para que alguien la actualice a conciencia. No se descarga y se aplica sin mirar.
- El webhook de Meta y Google llegan por el dominio, o sea por Cloudflare: el cierre no los afecta.

### 2.3 La IP real del cliente (el cambio de código de B8)

**El problema.** Hoy la Api confía en el ingress sin lista y toma solo la dirección de la derecha de `X-Forwarded-For` (`ForwardLimit = 1`, decisión técnica del 2026-11-29, porque las IP internas de Envoy cambian). Con Cloudflare delante, el encabezado llega así:

```
X-Forwarded-For: <lo que mande el cliente, si manda algo>, <IP del navegador>, <IP de Cloudflare>
                   (no confiable)                           (la agrega Cloudflare)  (la agrega Envoy)
```

La dirección de la derecha pasa a ser **una IP de Cloudflare**. Todas las personas que entran por el mismo nodo de Cloudflare compartirían las cuotas por IP (`ip`, `publicIp`, `loginCode`, `loginVerify`…): un bot agotaría el ingreso de todos.

**El arreglo.** Una pieza nueva, `Api/Hosting/EdgeClientAddressMiddleware.cs`, que corre justo después de `UseForwardedHeaders`:
1. `UseForwardedHeaders` sigue como hoy y deja en `RemoteIpAddress` la dirección de la derecha (la que agregó Envoy) y en `X-Forwarded-For` lo que queda a la izquierda.
2. Si esa dirección **está en los rangos de Cloudflare** (`ForwardedHeaders:EdgeNetworks`, la misma lista de §2.2), el middleware toma la **última** dirección que queda en `X-Forwarded-For` (la que agregó Cloudflare) como `RemoteIpAddress`, y saca esa entrada del encabezado.
3. Si **no está** en esos rangos (alguien que se coló sin pasar por Cloudflare), no toca nada: la cuota cuenta la IP de quien se conectó, y un `X-Forwarded-For` inventado no sirve para nada.
4. Sin `EdgeNetworks` configurado (desarrollo, tests, una instalación sin Cloudflare), no hace nada.

Así es correcto aunque el origen no estuviera cerrado, y no depende de saber el rango de Envoy. Se descartó leer `CF-Connecting-IP`: cualquiera que llegue directo al origen lo puede inventar, y con este diseño no hace falta.

`EdgeNetworks` se valida al arrancar (`ValidateOnStart`): CIDR válidos, como `KnownNetworks`. `IRequestInfo` y las cuotas no cambian: leen `RemoteIpAddress` como hoy.

### 2.4 Archivos, copiá de y tests

| Archivo | Trabajo |
|---|---|
| `Api/Hosting/EdgeClientAddressMiddleware.cs` (nuevo) | §2.3 |
| `Api/Hosting/ForwardedHeadersExtensions.cs` | lee y valida `ForwardedHeaders:EdgeNetworks`; registra el middleware |
| `Api/Program.cs` | el middleware después de `UseForwardedHeaders` |
| `scripts/deploy/` y `cloudflare-ips-v4.txt` (nuevo) | §2.2 |
| `docs/despliegue/azure.md` | la sección «El borde Cloudflare» ya escrita; P5 actualizado |
| `docs/architecture/backend.md` §17 | el párrafo de forwarded headers suma el borde |

**Copiá de:** `ForwardedHeadersExtensions.cs` para leer y validar redes.

**Tests** (`Api.Tests/Hosting/EdgeClientAddressTests.cs`, nuevo):
- detrás de Cloudflare, la IP de la cuota es la del navegador;
- un `X-Forwarded-For` falso del cliente (a la izquierda) no cambia la IP;
- un pedido que no viene de Cloudflare cuenta su propia IP, aunque mande `X-Forwarded-For`;
- sin `EdgeNetworks`, la conducta de hoy;
- un CIDR inválido no arranca;
- dos personas detrás del mismo nodo de Cloudflare no comparten la cuota (integración con `DistributedRateLimitTests` o su base).

## 3. Turnstile en los pedidos de código (B9 y F7)

### 3.1 Decisiones

- **Qué es:** el captcha de Cloudflare. En modo «managed» casi nunca muestra nada; a veces, una casilla para tildar. Es gratis y no usa el panel del proxy: funciona aunque Cloudflare no estuviera delante.
- **Dónde:** las cinco acciones que hoy llevan `[RateLimit(RateLimitProfile.LoginCode)]`. Cuatro **mandan** un código y una **dice si una cuenta existe**, que un bot usaría para averiguar qué correos o teléfonos están registrados:
  - `POST /api/auth/login-code` (ingreso, por correo o WhatsApp), desde `LoginPage` con `EmailCodeForm`;
  - `POST /api/auth/signup` (alta de persona), desde `SignupPage`;
  - `POST /api/auth/business-signup/code` (alta de empresa), desde `BusinessSignupPage`;
  - `POST /api/account-recovery/code` (código de recuperación), desde `RecoverAccountPage`;
  - `POST /api/account-recovery/preview` (no manda código: responde 204 si la cuenta anterior existe), desde `RecoverAccountPage`.
- **Dónde no:** verificar el código (ya tiene `loginVerify` y el bloqueo por fallos), Google, las invitaciones (llevan un token propio), el webhook y `/mcp`.
- **Reglas del back:**
  - sin token, o con uno inválido, vencido o ya usado → **400 `Security.HumanCheck.Failed`**, ProblemDetails con `code` y `traceId`, antes de tocar el negocio;
  - el token dura 300 s y sirve **una sola vez**;
  - si `siteverify` no responde en **3 s** o da error de red → **deja pasar**, lo registra como advertencia (sin el token) y suma la métrica de §4. Las cuotas siguen frenando. Así, una caída de Cloudflare no corta el ingreso de nadie;
  - se manda `remoteip` con la IP de §2.3 y un `idempotency_key` propio por intento, para poder reintentar `siteverify` sin quemar el token;
  - **con `[Idempotent]`:** la repetición de un pedido ya hecho (misma clave de idempotencia) devuelve la respuesta guardada **sin** volver a validar el token, que ya se usó. El filtro de Turnstile corre después de la búsqueda de idempotencia y antes del negocio. Lleva su test.
- **El orden con las cuotas:** primero la cuota (un bot sin token igual gasta su cuota y se frena), después Turnstile. Así no se llama a `siteverify` para cada pedido de un bot ya frenado.

### 3.2 Contrato (va en K1)

- `GET /api/auth/methods` suma `humanCheckSiteKey`: texto, o `null` con Turnstile apagado. La clave del sitio es pública.
- Las cinco acciones de §3.1 aceptan el encabezado `X-Human-Check` con el token. Esto cambia cinco rutas existentes: es la excepción a «K1 no modifica rutas existentes» del plan, solo agregando un encabezado y un error, sin cambiar los cuerpos.
- Error nuevo: 400 `Security.HumanCheck.Failed`, con textos es y en en `Resources` («No pudimos comprobar que sos una persona. Probá de nuevo.»).

### 3.3 Configuración

| Clave | Dónde | Valor |
|---|---|---|
| `Security:Turnstile:Enabled` | `appsettings` | `false` en Development; `true` en Production |
| `Security:Turnstile:SiteKey` | `appsettings` por ambiente | la del widget de producción |
| `Security:Turnstile:SecretKey` | gestor de secretos (`Security__Turnstile__SecretKey`), nunca en el repo | la del widget |
| `Security:Turnstile:TimeoutMilliseconds` | `appsettings` | 3000 |

Con `Enabled = true`, `SiteKey` y `SecretKey` son obligatorias (`ValidateOnStart`: la Api no arranca y nombra la clave que falta, como las demás de [configuracion](../../../despliegue/README.md)). Testing, el E2E y el recorrido usan las **claves de prueba públicas de Cloudflare** (una que siempre pasa y otra que siempre falla, de su documentación de pruebas), que no son secretos.

**CSP:** con `Enabled`, una fuente nueva de `IContentSecurityPolicySource` suma `https://challenges.cloudflare.com` en `script-src` y `frame-src`. Apagado, la CSP queda como hoy.

### 3.4 Back (B9): archivos, copiá de y tests

| Archivo | Trabajo |
|---|---|
| `Application/Interfaces/Integrations/Security/IHumanVerification.cs` (nuevo) | `VerifyAsync(token, remoteIp, ct)` → válido, inválido o no disponible |
| `Infrastructure/Security/TurnstileHumanVerification.cs` y sus opciones (nuevos) | `HttpClient` tipado contra `siteverify`, con el tiempo de §3.3 y logs `[LoggerMessage]` sin el token |
| `Api/HumanCheck/HumanCheckAttribute.cs` y `HumanCheckFilter.cs` (carpeta nueva, como `Api/RateLimiting/`) | el atributo es metadato; el filtro es un `IAsyncResourceFilter` registrado con un orden **posterior** al de `IdempotencyFilter`, para que una repetición idempotente devuelva lo guardado sin validar; lee `X-Human-Check` y aplica §3.1. Las cuotas ya corrieron antes, en `RateLimitMiddleware` |
| las cinco acciones de §3.1 | suman `[HumanCheck]` |
| `Api/HumanCheck/TurnstileContentSecurityPolicySource.cs` (nuevo) | la CSP de §3.3 |
| `LoginMethodsService` y su respuesta | `humanCheckSiteKey` |
| `Domain/Settings/HumanCheckErrors.cs` (nuevo, junto a `RateLimitErrors.cs`) y `Resources/*.resx` + `.en.resx` | `Security.HumanCheck.Failed` |

**Copiá de:** `Api/RateLimiting/RateLimitAttribute.cs` para el atributo de metadato; `Api/Idempotency/IdempotencyFilter.cs` para el filtro de recurso y su orden; `Domain/Settings/RateLimitErrors.cs` para los errores; `Api/Modules/WhatsApp/Hosting/MetaContentSecurityPolicySource.cs` para la CSP; un adaptador HTTP existente de `Infrastructure/` para el cliente tipado.

**Tests** (`HumanCheckTests`, nuevos; el adaptador con un `HttpMessageHandler` falso):
- sin token, inválido, vencido y ya usado → 400 con el código;
- válido → pasa;
- `siteverify` que tarda más de 3 s o falla la red → pasa, loguea sin el token y suma la métrica;
- apagado → no pide nada y `humanCheckSiteKey` es `null`;
- la repetición idempotente devuelve lo guardado sin validar otra vez;
- un pedido sin cuota da 429 sin llamar a `siteverify`;
- la CSP suma el origen solo con `Enabled`;
- prendido sin `SecretKey` → no arranca.

### 3.5 Front (F7): archivos, copiá de y tests

- **Una pieza compartida** en `src/areas/public/auth/components/HumanCheck.tsx` (widget) y `useHumanCheck.ts` (hook que da el token y lo reinicia), usada por los **cuatro** formularios que llaman a las rutas de §3.1. Si `GET /api/auth/methods` trae `humanCheckSiteKey`, muestra el widget en modo «managed» junto al botón y el cliente manda el token en `X-Human-Check`:
  - `EmailCodeForm.tsx` en `LoginPage.tsx` (ingreso);
  - `SignupPage.tsx` (alta de persona);
  - `BusinessSignupPage.tsx` (alta de empresa);
  - `RecoverAccountPage.tsx` (la comprobación de la cuenta anterior y el pedido de código: un token para cada pedido);
  - el reenvío de código de `AuthCodeStep.tsx`, si llama a una de esas rutas;
  - los clientes `src/areas/public/auth/api/{signup,businessSignup,recovery}.ts` y el del ingreso suman el encabezado.
  - Un token nuevo por pedido, también al reenviar el código: el widget se reinicia después de cada envío.
  - Con `Security.HumanCheck.Failed`, reinicia el widget y muestra el texto del error.
  - Mientras el widget no dio el token, el botón queda en espera con su texto de siempre.
  - Sin clave, el formulario queda como hoy.
- Una librería mantenida para el widget (por ejemplo `@marsidev/react-turnstile`), con su versión fija, antes que cargar el script a mano.
- Textos es/en del widget y del error en `src/locales`.

**Copiá de:** el formulario actual y `src/modules/whatsapp/numbers/signup/embeddedSignup.ts` para un script de terceros.

**Tests** (`HumanCheck.test.tsx` y uno por pantalla en `EmailCodeForm.test.tsx`, `SignupPage.test.tsx`, `BusinessSignupPage.test.tsx` y `RecoverAccountPage.test.tsx`): con y sin clave; el token va en el encabezado de cada ruta; reenviar pide uno nuevo; el error reinicia el widget; teclado y axe; ancho móvil.

## 4. Métricas y alertas (B10)

- **Métricas nuevas** (OpenTelemetry, el mismo `Meter` que `CacheMetrics`):
  - `arquitecturabasemt.rate_limit.rejections`, con la etiqueta del perfil (sin IP ni identidad);
  - `arquitecturabasemt.security.human_check`, con el resultado (`passed`, `failed`, `unavailable`).
- **Alertas** (en el proveedor de telemetría que se cotiza con P1; el [Despliegue](../../../despliegue/azure.md#el-borde-cloudflare) anota cuáles se crean):
  - rechazos de `loginCode` o `loginVerify` muy por encima de lo normal;
  - `human_check` con `unavailable` sostenido (Turnstile caído: estamos sin captcha);
  - picos de 5xx y `/health` en Degraded (ya pedido en el plan).
- **Cloudflare:** el usuario prende en su panel las notificaciones de ataque que ofrezca el plan gratis; si no hay, el panel de eventos de seguridad se mira en la checklist semanal.

**Archivos:** `Infrastructure/Security/SecurityMetrics.cs` (nuevo, copiá de `Infrastructure/Caching/CacheMetrics.cs`), con su propio `Meter` (`ArquitecturaBaseMultitenant.Security`) **sumado con `AddMeter` en `ServiceDefaults/Extensions.cs`**, o no se exporta; el middleware de cuotas y el filtro de §3 la usan. **Tests:** las métricas se suman con su etiqueta, sin IP ni identidad.

## 5. Antes del primer despliegue (I1 y lanzamiento)

**En la I1, sobre el entorno real aislado:**
- el origen responde 403 desde fuera de Cloudflare, también en `*.azurecontainerapps.io`;
- la IP que cuenta la cuota es la del navegador, con un `X-Forwarded-For` falso incluido (se mira en un log de diagnóstico de la I1, sin guardar la IP completa);
- el webhook de Meta, el ingreso con Google y `POST /mcp` pasan por Cloudflare sin desafío;
- Turnstile frena un pedido de código sin token y deja pasar el del navegador;
- la regla de límite del borde bloquea una ráfaga a `/api/auth/*` y no molesta un ingreso normal;
- **una pasada de OWASP ZAP en modo base** (solo mira, no ataca) contra el entorno aislado, nunca contra producción. Lo que bloquee va a los arreglos; lo demás, al backlog.

**Al lanzar** (checklist del runbook): el operador actualiza la **política de privacidad** desde Plataforma (es un documento editable, no código) para nombrar a Cloudflare como proveedor: ve el tráfico y Turnstile recibe datos del navegador.

## 6. Fuentes

- [Universal SSL](https://developers.cloudflare.com/ssl/edge-certificates/universal-ssl/) · [encabezados que manda Cloudflare](https://developers.cloudflare.com/fundamentals/reference/http-headers/) · [rangos de IP](https://www.cloudflare.com/ips-v4)
- [Turnstile: validación en el servidor](https://developers.cloudflare.com/turnstile/get-started/server-side-validation/) · [Turnstile y la CSP](https://developers.cloudflare.com/turnstile/reference/content-security-policy/)
- [Restricciones de IP en Container Apps](https://learn.microsoft.com/azure/container-apps/ip-restrictions) · [certificados propios en Container Apps](https://learn.microsoft.com/azure/container-apps/custom-domains-certificates)

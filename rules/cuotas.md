---
title: "Límites de uso"
icon: "hourglass"
---

<Info>
**Regla:** las rutas de `/api` cuentan en las **cuotas generales compartidas** que les corresponden. El perfil específico se suma en `/api` y también puede aplicarse fuera, por ejemplo en `/mcp`. Los perfiles de `RateLimitProfile` se configuran en Plataforma con versión y motivo. Un rechazo devuelve 429 con `retryAfter` y `Retry-After`. El código por defecto es `Security.RateLimit.Exceeded` y una ruta puede conservar el suyo.
</Info>

**Qué pasa con un pedido a `/api` según los límites:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega el pedido"] --> B["Se cuentan la IP, la persona y el límite de la ruta"]
  B -->|"Alguno está lleno"| R["Responde 429 y dice cuánto esperar"]
  B -->|"Hay lugar"| C["Se comprueba la organización y la membresía"]
  C -->|"No tiene organización"| E
  C -->|"Tiene organización"| D["¿Queda lugar en el cupo de la organización?"]
  D -->|"No"| R
  D -->|"Sí"| E["El pedido sigue"]
```

## Cómo se hace
1. **Perfiles generales.** `RateLimitMiddleware` corre después de autenticar, en dos tramos: la IP y la identidad firmada antes de resolver la organización o el sitio público, y la organización después de validar la membresía, así un ex-miembro no gasta la cuota de su ex-organización. Cuenta:
   - la IP real (`ip`, o `publicIp` en una ruta `[PublicSite]`);
   - la identidad firmada (`identity`), si hay sesión;
   - la organización del claim (`tenant`), nunca la del subdominio.
2. **Perfil de una ruta.** Usá `[RateLimit(RateLimitProfile.LoginCode)]` en la acción o en el controller si todas sus acciones lo comparten. Ingreso, invitaciones y webhook cuentan por IP, el Asistente por persona e `integrationCall` (`POST /mcp`) por credencial de integración. En `/api` sin sesión cuenta la IP y se omite la cuota de persona.
3. **Un módulo** declara los perfiles en sus rutas, y se van con ellas. El `GET` del webhook de WhatsApp, que compara el token de verificación, cuenta en `loginVerify`.
4. **Un error propio:** una ruta que conserva su código implementa `IRateLimitRejection` en su metadata, como el webhook de un módulo.
5. **La admisión:** `IRateLimitService.AdmitAsync` lee las cuotas guardadas desde la caché compartida y `RedisWindowQuotaCounter` suma de forma atómica, solo si hay lugar en todas las claves del lote.

### Cómo cuenta
- Las ventanas son fijas, en UTC, y la clave es `<prefijo>{rl}:<perfil>:<ventana>:<inicio>:<partición>`.
- `IPrivacyKeyHasher` agrupa una IPv6 por su /64 antes de hashearla (`IpAddressKey`); nunca se guarda la IP completa.
- **Sin Redis:** cuenta en `platform."RateLimitCounters"`, con la unidad de trabajo del servicio de cuotas, antes del negocio y sin anidar su transacción. Al volver Redis, cada perfil siembra su contador con lo que contó PostgreSQL durante el corte.
- **Cuotas de arranque:** `RateLimiting:<Perfil>:PermitLimit` y `WindowSeconds`, con `ValidateOnStart`; el seed las guarda solo al crear la configuración, y los valores iniciales son `PlatformRateLimits.Initial`.
- Los avisos en vivo (`/api/live-notices` y `/api/platform/live-notices`) cuentan la apertura y cada reconexión.
- Quedan afuera los archivos estáticos, los probes (`/health`, `/alive`) y `/connect`; su límite en la capa de red queda para la E10.

### Otras cuotas, aparte de los perfiles
| Qué | Dónde cuenta | Detalle |
|---|---|---|
| Uso de la IA: cupo diario por persona y organización, y tope mensual | las cuotas del Asistente, antes de llamar al proveedor | [ADR 0064](/decisions/0064-reglas-de-toda-la-ia) |
| Respuestas y ofertas por WhatsApp, lecturas y relecturas de documentos | `IWindowQuotaCounter`, en `tenant."WindowQuotaCounters"` | [Formularios](/features/formularios), [WhatsApp](/features/whatsapp) |
| Correos: global de la plataforma, invitaciones y códigos | `MessageQuotaGuard`, en `identity.MessageQuotaBuckets` (`Email:Quotas:*`) | [ADR 0063](/decisions/0063-topes-de-correo-de-la-plataforma) |
| Consultas a Meta de Formularios | `Forms:MetaCalls:PerOrganizationPerMinute`, en la base | [Formularios](/features/formularios) |

- `IWindowQuotaCounter` admite todos los cubos o rechaza el lote en la unidad de trabajo que guarda el pedido; si el pedido vence antes de llegar al proveedor, devuelve la reserva en una sola transacción. Las ventanas civiles salen de `WindowQuotaWindowResolver`, con la zona vigente al reservar.
- **En `IWindowQuotaCounter`, cambiar la zona de la organización no habilita más pedidos que el cupo:** cada reserva suma a su cubo lo gastado por el mismo sujeto en los otros días civiles que todavía no terminaron, con un turno por sujeto para dos copias que vean zonas distintas. El cubo se identifica por la fecha: si la zona nueva está más atrás, lo gastado con la fecha adelantada cuenta también cuando esa fecha empieza ahí. `WindowQuotaCounterIntegrationTests` prueba los dos sentidos. Después de un cambio de zona, una relectura sin cupo puede esperar hasta el fin del día nuevo aunque el lugar se libere antes. El cupo diario de IA no usa este contador, pero cumple la misma regla con sus propias filas (`AssistantQuotaDayResolver.Tally`, probado en `AssistantFinanceTests`).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Contar pedidos con `UseRateLimiter`, `[EnableRateLimiting]` o un limitador por proceso | cada réplica admitiría su propio cupo | el [arnés](/guides/reglas-del-cambio) reconoce los atajos y avisa si se retira un perfil. `BannedSymbols.txt` prohíbe los dos primeros |
| Un perfil fuera de `RateLimitProfile` | el contrato y la pantalla de Plataforma son cerrados | `PlatformRateLimitsTests` |
| Partir por algo que elige el cliente (un header, el subdominio) o guardar la IP completa | se esquiva o expone datos | `DistributedRateLimitTests` |
| Un tope de correo por proceso, o uno por organización sin el global | el cupo es de la cuenta que manda | `EmailQuotaEndpointsTests` prueba dos organizaciones en dos instancias de la API con el mismo almacenamiento y la misma [clave para las huellas](/despliegue/identidad-y-certificados) |
| Llamar al proveedor antes de admitir la cuota de la ruta | se gasta sin permiso | `AssistantRateLimitTests` verifica el 429 sin otra llamada al validar la clave del proveedor |

| Excepción | Dónde | Motivo |
|---|---|---|
| Límite local de concurrencia | `UploadQueue` en las subidas del Asistente, Formularios y WhatsApp | protege la memoria de cada copia mientras procesa archivos. La cuota HTTP sigue compartida |

## Copiá de
- `Api/RateLimiting/RateLimitAttribute.cs` para declarar el perfil de una ruta.
- `Api/RateLimiting/IRateLimitRejection.cs` para que una ruta conserve su error.

## Lo verifica
- `DistributedRateLimitTests`: las cuotas se comparten entre copias, con y sin Redis, y el 429 trae `Retry-After`.
- `SecurityOptionsTests`: las cuotas de arranque se validan al iniciar.
- `PlatformRateLimitsTests`: los perfiles y sus valores iniciales.
- `WindowQuotaCounterTests` y `WindowQuotaCounterIntegrationTests`: la admisión por lote y la limpieza de los cubos.

## Detalle
[backend.md §17](/architecture/backend-operacion#17-logging-openapi-health-rate-limiting-caché) · [ADR 0052](/decisions/0052-cache-compartida-redis) · [ADR 0063](/decisions/0063-topes-de-correo-de-la-plataforma)

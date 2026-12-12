# Cuotas: límites de pedidos compartidos entre réplicas

**Regla:** toda petición a `/api` y toda ruta que declare un perfil cuentan en las **cuotas compartidas** antes de llegar al negocio. Los trece perfiles son cerrados: las cuotas viven en la configuración de Plataforma, que las edita un operador con versión y motivo. Un rechazo es 429 `Security.RateLimit.Exceeded` con `retryAfter` y `Retry-After`.

## Cómo se hace
1. **Perfiles generales.** `RateLimitMiddleware` corre después de autenticar (desde `KAN-470`, E18, en dos tramos: IP e identidad firmada antes de resolver organización o sitio público, y `tenant` después de validar la membresía para que un ex-miembro no gaste la cuota de su ex-organización):
   - la IP real (`ip`, o `publicIp` en una ruta `[PublicSite]`);
   - la identidad firmada (`identity`), si hay sesión;
   - la organización del claim (`tenant`), nunca la del subdominio.

Los dos `GET` de avisos en vivo (`/api/live-notices` y `/api/platform/live-notices`) cuentan la apertura y cada reconexión en esos perfiles. Persona y Empresa cuentan IP, identidad y organización validada. Plataforma cuenta IP e identidad de la sesión de operador.
2. **Perfil de una ruta.** Va en la acción, con `[RateLimit(RateLimitProfile.LoginCode)]`. Las rutas de ingreso, invitaciones y webhook cuentan por IP; las del Asistente, por persona. Un pedido sin sesión no cuenta en una cuota de persona: lo cuenta la IP y el acceso lo rechaza con 401. Un módulo declara los perfiles en sus rutas y se van con ellas:
   - `integrationCall` en `POST /mcp` (KAN-341): se parte por la credencial autenticada y cuenta junto con `tenant` e `ip` antes de entrar al transporte;
   - `assistantQuickQuery` en `quick`;
   - `assistantConversation` al crear una conversación y en cada turno;
   - `assistantNewKey`, con un filtro del módulo, solo cuando llega una clave nueva;
   - `whatsAppWebhook` en el POST del webhook. El GET, que compara el token de verificación, cuenta en `loginVerify`, como verificar el segundo factor y reautenticarse en Plataforma.
3. **Un error propio.** Una ruta que conserva su código implementa `IRateLimitRejection` en su metadata, como el webhook de un módulo.
4. **La admisión.** `IRateLimitService.AdmitAsync` lee las cuotas guardadas desde la caché compartida (reutilizando la lectura de generaciones del pedido y la variante sin logs de `OperationLog` en el camino caliente, `KAN-470`, E18). Mientras no hay configuración, usa las de arranque. `RedisWindowQuotaCounter` hace la admisión atómica de las cuotas HTTP y del ritmo por segundo de las difusiones de WhatsApp. Suma únicamente si hay lugar en todas las claves del lote.
   - Las ventanas son fijas UTC.
   - La clave es `<prefijo>{rl}:<perfil>:<ventana>:<inicio>:<partición>`.
   - `IPrivacyKeyHasher` agrupa una IPv6 por su /64 antes de hashearla (`IpAddressKey`, N20). Cada uso conserva su dominio y el formato de las claves vigentes de HTTP, correo y códigos de WhatsApp. `ForWindowQuotaSubject` genera la clave opaca de los cubos de negocio por organización y tipo de sujeto, sin guardar la identidad en texto.
5. **Sin Redis.** Cuenta en `platform."RateLimitCounters"`, con la unidad de trabajo del servicio de cuotas, antes del negocio y sin anidar su transacción.
   - Al caer Redis, el contador sigue desde lo último que la instancia vio en Redis.
   - Al volver Redis, los perfiles afectados siembran su contador con lo que contó PostgreSQL mientras duren las ventanas del corte.
6. **Cuotas de arranque.** Son `RateLimiting:<Perfil>:PermitLimit` y `WindowSeconds`, con `ValidateOnStart`. El seed las guarda solo al crear la configuración. Los tests arrancan con el tope (`TestRateLimits`) y fijan las suyas en una base y un ambiente de Redis propios.
- Quedan afuera los assets, los probes (`/health`, `/alive`) y `/connect` (la autorización OIDC). El límite de esas rutas en la capa de red queda para la E10.
- Las cuotas de negocio del Asistente (ADR 0048, 0049 y 0051) siguen aparte. Las compartidas frenan antes de llamar al proveedor. Las de IA ([ADR 0064](../decisions/0064-reglas-de-toda-la-ia.md), programadas en el Inicio; el canal y los documentos, con la E23 y la E25) cortan a la medianoche de la zona de la organización, y fuera de una, a la de la zona del perfil (271): el cupo diario de cada persona en cada organización, también las relecturas, y las lecturas de documentos por persona o contacto y por organización (`Forms:DocumentReadsPerOrganizationPerDay`, decisión 217 de formularios). El tope mensual va por el mes de la organización. Lo que venció sin llegar al proveedor devuelve lo reservado, y sin cupo no se lee ni se guarda el archivo de una subida. Las subidas toman un lugar por persona, y la cola de cada copia la reparte entre organizaciones.
- Para los cupos de respuesta y oferta por WhatsApp (E23) y de lectura y relectura de documentos (E25), usá `IWindowQuotaCounter` y `tenant."WindowQuotaCounters"`. PostgreSQL admite todos los cubos o rechaza el lote en la unidad de trabajo que guarda el pedido. El pedido conserva las claves opacas y la cantidad reservada. Si vence antes del intento de proveedor, el dueño bloquea el pedido, cambia su estado una sola vez y devuelve la reserva en esa misma transacción. Para las ventanas civiles usá `WindowQuotaWindowResolver` con la zona vigente al reservar.
- Los topes diarios de correo también son cuotas de negocio y van aparte, sin sumar un perfil a los trece ([ADR 0063](../decisions/0063-topes-de-correo-de-la-plataforma.md)): uno global de la plataforma por debajo del cupo de la cuenta, con una reserva para invitaciones y aviso al 80 %; uno de invitaciones por persona y otro por organización; uno de códigos por dirección y otro por cuenta para Mi cuenta. Cuentan en 24 horas móviles por horas, en `identity.MessageQuotaBuckets` (`MessageQuotaGuard`, que los cuenta con un lock por contador, después de los demás locks del caso), y sus valores van en `Email:Quotas:*`. Una IPv6 cuenta por su /64 en todas las cuotas por dirección (`IpAddressKey`).
- El tope de consultas a Meta de Formularios (la vista oficial y «Consultar publicación») también es una cuota de negocio y va aparte, sin sumar un perfil a los trece: `Forms:MetaCalls:PerOrganizationPerMinute`, por organización, contado en la base y compartido entre copias (E14).

## Prohibido
- `UseRateLimiter`, `[EnableRateLimiting]` o un limitador por proceso, que no se comparten entre réplicas. Las excepciones son los lugares de la copia de las subidas: las del asistente (`AssistantUploadLimiter`, ADR 0064 §4), los archivos del chat de WhatsApp (`WhatsAppChatUploadLimiter`, E18) y la carga y la corrección de una respuesta de Formularios desde la web (`FormEntryUploadLimiter`, E20 y E21). No cuentan pedidos: cuidan la memoria de esa copia. El lugar de cada persona sí se comparte, en Redis.
- Un perfil fuera de los trece del contrato.
- Partir por algo que elige el cliente (un header o el subdominio), o guardar la IP completa.
- Un tope de correo por proceso, o uno por organización sin el global: el cupo es de la cuenta que manda, no de cada organización (ADR 0063).
- Llamar al proveedor antes de admitir la cuota de la ruta.

## Copiá de
- `Api/RateLimiting/RateLimitAttribute.cs` para declarar el perfil de una ruta (E9).
- `Api/RateLimiting/IRateLimitRejection.cs` para que una ruta conserve su error (E9).

## Lo verifica
- `DistributedRateLimitTests` (E9), `BannedSymbols.txt` (E18)
- `SecurityOptionsTests` (E9)
- `PlatformRateLimitsTests` (E9)
- `WindowQuotaCounterTests` (E23) y `WindowQuotaCounterIntegrationTests` (E23) cubren la admisión y la limpieza de KAN-461.

## Detalle
Valores iniciales: `PlatformRateLimits.Initial` · topes de correo: [ADR 0063](../decisions/0063-topes-de-correo-de-la-plataforma.md) · [ADR 0052](../decisions/0052-cache-compartida-redis.md) · [backend.md §17](../architecture/backend.md#17-logging-openapi-health-rate-limiting-caché)

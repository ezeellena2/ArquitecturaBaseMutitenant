# Salud, telemetría y /ops

La Api expone dos rutas de salud para el orquestador, manda trazas y métricas por OpenTelemetry si le das un destino, escribe logs estructurados y trae un tablero de solo lectura de los trabajos programados. Todo esto existe hoy y funciona igual en todos los ambientes.

## `/alive` y `/health`

| Ruta | Para qué | Qué mira | Responde |
|---|---|---|---|
| `/alive` | liveness y startup: ¿el proceso sigue en pie? | solo el chequeo `self`, que no toca nada externo | 200 mientras el proceso viva |
| `/health` | readiness: ¿la copia puede recibir tráfico? | todos los chequeos (abajo) | 200 con `Healthy` o `Degraded`; **503 solo con `Unhealthy`** |

`/health` responde una sola palabra en texto plano, sin el detalle de cada chequeo, y con encabezados que impiden cachearla. Cada copia guarda su resultado 2 segundos, y una actualización nunca tarda más de 5: un chequeo colgado saca a la copia del tráfico en lugar de dejar esperando al orquestador. Ninguna de las dos rutas aparece en las trazas.

Los chequeos de `/health`:

| Chequeo | Qué mira | Si falla |
|---|---|---|
| `database` | un `SELECT 1` a PostgreSQL, con 2 segundos de tope | `Unhealthy` |
| `cache` | Redis | `Degraded`: la copia sigue con PostgreSQL ([Redis y caché](redis-y-cache.md)) |
| `email` | si el servidor SMTP rechazó las credenciales | `Degraded` hasta el próximo envío que sale ([Correo](correo.md)) |
| `whatsapp` | si el módulo está configurado | siempre sano; solo informa |
| `ai-keyring` | si el anillo de Data Protection de esta copia coincide con el de las demás | `Unhealthy` ([IA](ia.md)) |
| `dead-letters` | si la cola de mensajes muertos recibió fallas recientes | `Degraded` |

## Qué tenés que hacer

1. **En el orquestador**, apuntá la prueba de vida y la de arranque a `/alive`, y la de disponibilidad a `/health`. Un `Degraded` responde 200 a propósito: alertá por ese estado o por las métricas, no por el código HTTP.
2. **Para la telemetría**, definí `OTEL_EXPORTER_OTLP_ENDPOINT` con la dirección de tu colector OTLP. En local no hace falta: `aspire run` la inyecta y las trazas, métricas y logs se ven en el panel de Aspire. Sin esa variable no se exporta nada, y no hay otro exportador.
3. **Para los logs**, fuera de Development y Testing la consola escribe una línea JSON por log, con hora UTC y los scopes: el `traceId` del pedido y los ids de la persona y de la organización. El `traceId` es el código que ve una persona en un error, y con él se busca en los logs. Los niveles se ajustan con `Logging:LogLevel:*` (los de `appsettings.json` ya bajan el ruido de ASP.NET Core, Hangfire y Wolverine). Los logs nunca llevan correos, teléfonos, códigos ni enlaces completos ([logs](../rules/logs.md)).

### Qué se mide

- **Métricas:** ASP.NET Core, los clientes HTTP, el runtime de .NET, la caché (`ArquitecturaBaseMultitenant.Cache`), la cola de salida por canal (`ArquitecturaBaseMultitenant.Messaging`), las integraciones (`ArquitecturaBaseMultitenant.Integrations`) y Wolverine (`Wolverine:ArquitecturaBaseMultitenant`, sin el id de la organización).
- **Trazas:** los pedidos, las llamadas HTTP salientes, los comandos SQL y los mensajes de Wolverine.

## El tablero `/ops/hangfire`

Es el tablero de Hangfire, en inglés y de solo lectura: copias vivas, trabajos recurrentes con su cron en UTC, corridas y fallas.

Para entrar:

1. Ingresá a `/plataforma` con una cuenta de operador que tenga el permiso `platform.audit.read`.
2. Abrí `https://<dominio principal>/ops/hangfire` (en local, `https://localtest.me:5174/ops/hangfire`).

Responde solo en el host exacto del dominio principal. Desde un subdominio, desde otro host, sin el permiso o en cualquier otra ruta de `/ops`, da 404; sin sesión de Plataforma, redirige a `/plataforma`. El permiso se revisa en cada pedido.

Los mensajes de Wolverine no están en este tablero: viven en el esquema `messaging` y se miran por la telemetría y por la cola de muertos, `messaging.wolverine_dead_letters`, que vence a los 14 días (`Queues:DeadLetterRetentionDays`).

## Qué pasa si falta

- **Sin `OTEL_EXPORTER_OTLP_ENDPOINT`**, la Api funciona igual y solo quedan los logs de la consola.
- **Sin `Authentication:Issuer`**, el tablero responde 404 en todos lados, porque no tiene host con qué comparar.
- **Una copia en `Unhealthy`** sale del tráfico hasta que el chequeo vuelva; si es por `ai-keyring`, hasta reiniciarla con el certificado correcto.

## Lo planeado

En la [Etapa 10](../plans/2026-10-16-etapa-10-despliegue.md) son **plan**: el despliegue que corta si faltan las tres pruebas del orquestador (tarea B4), las métricas y alertas de seguridad (tarea B10), y cotizar el destino de las trazas con la infraestructura.

## Dónde está en el código

- `/alive`, `/health`, OpenTelemetry y los logs en JSON: [`Extensions.cs`](../../src/ArquitecturaBaseMultitenant.ServiceDefaults/Extensions.cs) de ServiceDefaults.
- Los chequeos: [`PostgresHealthCheck.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/PostgresHealthCheck.cs), [`CachingRegistration.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Caching/CachingRegistration.cs), [`EmailHealthCheck.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/EmailHealthCheck.cs), [`AiKeyRingHealthCheck.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AiKeyRingHealthCheck.cs) y [`DeadLetterHealthCheck.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/DeadLetterHealthCheck.cs).
- El tablero: [`OpsDashboardExtensions.cs`](../../src/ArquitecturaBaseMultitenant.Api/Hosting/OpsDashboardExtensions.cs) y [`OpsDashboardGate.cs`](../../src/ArquitecturaBaseMultitenant.Api/Authentication/OpsDashboardGate.cs).
- La decisión de colas y trabajos: [ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md).

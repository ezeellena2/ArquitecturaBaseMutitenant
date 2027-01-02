---
title: "Salud, telemetría y /ops"
sidebarTitle: "Salud y registros"
icon: "heart-pulse"
description: "Las rutas de salud, las métricas y el tablero de trabajos."
---

La Api expone dos rutas de salud para el orquestador, manda trazas y métricas por OpenTelemetry si le das un destino, escribe logs estructurados y trae un tablero de solo lectura de los trabajos programados. Todo esto existe hoy y funciona igual en todos los ambientes.

## Cómo se sabe si una copia está bien

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#FFF7ED','primaryBorderColor':'#EA580C','primaryTextColor':'#7C2D12','lineColor':'#EA580C','edgeLabelBackground':'#FFF7ED','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["El orquestador le pregunta a cada copia"] --> B["/alive: ¿sigue en pie?"]
  A --> C["/health: ¿puede atender?"]
  B -->|"No"| D["La reinicia"]
  C -->|"No"| E["Deja de mandarle pedidos hasta que se recupere"]
```

**Por ejemplo:** si se cae Redis, `/health` responde `Degraded` con 200 y la copia sigue atendiendo con PostgreSQL. Si no llega a la base, responde 503 y esa copia deja de recibir pedidos.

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
| `rabbitmq` | Con `FileDispatch:Enabled`, observa las suscripciones activas o, si la copia solo publica, su canal de envío. | `Degraded` hasta que se conecte o recupere la conexión. Una copia que solo publica conecta al recibir trabajo. [Operación y reintentos](/despliegue/base-de-datos#calendario-y-modos-del-apphost) |
| `cache` | Redis | `Degraded`: la copia sigue con PostgreSQL ([Redis y caché](/despliegue/redis-y-cache)) |
| `email` | si el servidor SMTP rechazó las credenciales | `Degraded` hasta el próximo envío que sale ([Correo](/despliegue/correo)) |
| `whatsapp` | si el módulo está configurado | siempre sano; solo informa |
| `ai-keyring` | si el anillo de Data Protection de esta copia coincide con el de las demás | `Unhealthy` ([IA](/despliegue/ia)) |

Una respuesta sana de `/health` no acredita la entrega de mensajes. Revisá las colas `failed.*` del broker, los eventos en cuarentena y los efectos pendientes de revisión en PostgreSQL.

## Qué tenés que hacer

1. **En el orquestador**, apuntá la prueba de vida y la de arranque a `/alive`, y la de disponibilidad a `/health`. Un `Degraded` responde 200 a propósito: alertá por ese estado o por las métricas, no por el código HTTP.
2. **Para la telemetría**, definí `OTEL_EXPORTER_OTLP_ENDPOINT` con la dirección de tu colector OTLP. En local no hace falta: `aspire run` la inyecta y las trazas, métricas y logs se ven en el panel de Aspire. Sin esa variable no se exporta nada, y no hay otro exportador.
3. **Para los logs**, fuera de Development y Testing la consola escribe una línea JSON por log, con hora UTC y los scopes: el `traceId` del pedido y los ids de la persona y de la organización. El `traceId` es el código que ve una persona en un error, y con él se busca en los logs. Los niveles se ajustan con `Logging:LogLevel:*` (los de `appsettings.json` ya bajan el ruido de ASP.NET Core y Hangfire). En desarrollo, `Logging:Debug:LogLevel:Default` queda en `Warning`: el proveedor Debug manda cada línea a la ventana Salida de Visual Studio y, con el depurador conectado, frena todo el proceso (lo controla `BuildConfigurationTests`). Los logs nunca llevan correos, teléfonos, códigos ni enlaces completos ([Registros](/rules/logs)).

### Qué se mide

- **Métricas** de ASP.NET Core, los clientes HTTP, el runtime de .NET, la caché (`ArquitecturaBaseMultitenant.Cache`), las integraciones (`ArquitecturaBaseMultitenant.Integrations`), la salida por canal y el despacho de mensajes (`ArquitecturaBaseMultitenant.Messaging`). Los contadores `arquitecturabasemt.dispatch.*` omiten el origen, la organización y el ID del evento.
- **Trazas** de pedidos, llamadas HTTP salientes, comandos SQL y consumo de mensajes (`ArquitecturaBaseMultitenant.Dispatch`).

## El tablero de Hangfire

Empezá por [Trabajos de Plataforma](/manual/plataforma/trabajos). Horarios conserva las corridas de los últimos 90 días. Si hay mensajes demorados, revisá **Qué está trabado** y su detalle técnico en la copia consultada.

En `/ops/hangfire` podés consultar las copias vivas, los trabajos recurrentes con su cron en UTC, las corridas y las fallas. El tablero está en inglés y es de solo lectura.

Para entrar:

1. Ingresá a `/plataforma` con una cuenta de operador que tenga el permiso `platform.audit.read`.
2. Abrí `https://<dominio principal>/ops/hangfire` (en local, `https://localtest.me:5174/ops/hangfire`).

Responde solo en el host exacto del dominio principal. Desde un subdominio, desde otro host, sin el permiso o en cualquier otra ruta de `/ops`, da 404; sin sesión de Plataforma, redirige a `/plataforma`. El permiso se revisa en cada pedido.

Qué mirar:

- **Servers:** una fila por copia viva. Una copia que dejó de latir sale sola a los `ScheduledJobs:ServerTimeoutSeconds`.
- **Recurring jobs:** cada trabajo programado registrado, con su cron y su última corrida.
- **Failed:** una corrida fallida no se reintenta; la vez siguiente vuelve a correr, y la fallida vence sola a los `ScheduledJobs:FailedRetentionDays`. El detalle muestra solo el tipo de la falla; el error completo se busca en los logs.
- **Deleted** en una corrida programada quiere decir que la vez anterior seguía corriendo en alguna copia y esta se salteó, no que falló.

Para los mensajes de RabbitMQ usá la telemetría del transporte y el [inventario de publicaciones y efectos](/despliegue/base-de-datos#pérdida-de-las-colas-con-publicaciones-confirmadas). Si se agotan los intentos, conciliá el resultado de negocio y cualquier aceptación del proveedor antes de decidir una recuperación. Nunca reenvíes un resultado incierto para vaciar una cola.

## El apagado

El host espera hasta 30 segundos al apagarse (`HostOptions:ShutdownTimeout`); si el despliegue fija la clave raíz de .NET `shutdownTimeoutSeconds`, manda esa. La cola de salida compara su entrega más lenta contra ese valor al arrancar ([Correo](/despliegue/correo#la-cola-de-salida)). El orquestador tiene que dar más gracia que eso antes de matar el proceso.

## Al recuperar el servicio

- Se investiga por `traceId` y por identificadores técnicos.
- No se apagan la autenticación ni RLS, ni se cambian a mano en SQL los estados de una cuenta u organización o un `tenant_id`.
- No se resuelve un efecto duplicado repitiéndolo a mano: la cola de salida, las exportaciones y la baja trabajan con reservas que vencen y se reintentan solas.
- Sin Redis, las copias siguen con PostgreSQL ([Redis y caché](/despliegue/redis-y-cache)).

## Qué pasa si falta

- **Sin `OTEL_EXPORTER_OTLP_ENDPOINT`**, la Api funciona igual y solo quedan los logs de la consola.
- **Sin `Authentication:Issuer`**, el tablero responde 404 en todos lados, porque no tiene host con qué comparar.
- **Una copia en `Unhealthy`** sale del tráfico hasta que el chequeo vuelva; si es por `ai-keyring`, hasta reiniciarla con el certificado correcto.

## Lo planeado

En la [Etapa 10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-despliegue/plan.md) son **plan**: el despliegue que corta si faltan las tres pruebas del orquestador (tarea B4), las métricas y alertas de seguridad (tarea B10), y cotizar el destino de las trazas con la infraestructura.

## Dónde está en el código

- `/alive`, `/health`, OpenTelemetry y los logs en JSON: [`Extensions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.ServiceDefaults/Extensions.cs) de ServiceDefaults.
- Los chequeos: [`PostgresHealthCheck.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/PostgresHealthCheck.cs), [`CachingRegistration.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Caching/CachingRegistration.cs), [`EmailHealthCheck.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/EmailHealthCheck.cs) y [`AiKeyRingHealthCheck.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AiKeyRingHealthCheck.cs).
- El tablero: [`OpsDashboardExtensions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Hosting/OpsDashboardExtensions.cs) y [`OpsDashboardGate.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Authentication/OpsDashboardGate.cs).
- La decisión de transporte en [ADR 0083](/decisions/0083-transporte-rabbitmq) y los trabajos programados en [ADR 0076](/decisions/0076-mensajeria-y-trabajos-programados).

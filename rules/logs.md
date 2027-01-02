---
title: "Logs"
sidebarTitle: "Registros"
icon: "scroll-text"
---

<Info>
**Regla:** los eventos propios se definen con `[LoggerMessage]`. Cada método del contrato de un servicio de Application pasa por `OperationLog`, directamente o a través de un método privado del mismo servicio. Nunca se registra un secreto ni un dato personal completo.
</Info>

## Cómo se hace
1. **En un servicio,** una línea por método: `OperationLog.RunAsync(logger, timeProvider, "UpdateRole", async () => { … })`, con `TimeProvider` inyectado.
2. **`RunAsync`** registra a nivel informativo el inicio y, en caso de éxito, la duración. Un `Result` fallido registra el código de error. La cancelación se propaga sin registrarse como error. Las demás excepciones pasan por `ExceptionLog` y se relanzan.
3. **Elegí la variante por contrato y frecuencia.** Para valores sin `Result` usá `RunValueAsync`, que omite el valor devuelto. En operaciones frecuentes por pedido o trama, `RunQuietAsync` y `RunQuietValueAsync` omiten inicio y éxito, conservando el registro de fallos y excepciones saneadas.
4. **Un log propio:** `[LoggerMessage(Level = …, Message = "…")] private static partial void LogX(ILogger logger, …);` en una clase `partial`. El mensaje va en inglés, con parámetros estructurados (`{RoleId}`), nunca concatenado.
5. **Correos y teléfonos.** Si hace falta incluirlos, usá `PersonalDataMask` (`Application/Common/Text`). Deja visibles hasta dos caracteres del correo y el dominio, o hasta cuatro dígitos finales del teléfono.

### Rastrear un error
- `RequestLogScopeMiddleware` (`Api/RequestContext/`) abre en cada pedido con sesión un scope con el `UserId` y, si el acceso tiene organización, el `TenantId`. Salen del acceso ya validado, nunca del host.
- Fuera de Development y Testing, la consola escribe una línea JSON por log con sus scopes (`ServiceDefaults/Extensions.cs`). Así, el `traceId` que ve la persona lleva a la cuenta y a la organización.
- `TenantTelemetryMiddleware` suma al span `tenant.id` y `tenant.kind`. Plataforma, un pedido anónimo y el sitio público quedan sin organización.
- Si el pedido tiene una traza W3C, `DispatchMessageQueue` guarda solo `$traceparent` en el mensaje serializado. RabbitMQ recibe una referencia al evento. `DispatchReceiver` usa esa traza al iniciar la actividad del consumidor. Los lotes de borrado de archivos se generan en la base sin ese campo. Un trabajo de Hangfire no tiene pedido de origen que seguir.
- El exportador OTLP se enciende con `OTEL_EXPORTER_OTLP_ENDPOINT`. La alerta de 5xx queda para la E10.

### Excepciones y métricas
- HTTP, `OperationLog`, el ejecutor de mensajes (`QueuedMessageRunner`) y el despachador de trabajos (`ScheduledJobDispatcher`) usan `ExceptionLog.Write`: el tipo y el stack de cada excepción interna, nunca su `Message`, su `Data` ni su `ToString()`.
- En los trabajos y consumidores de fondo, la cancelación se propaga y cualquier otro fallo se registra saneado y se relanza ([Trabajos de fondo](/rules/trabajos-de-fondo)).
- Una métrica no lleva como etiqueta la organización, la empresa, un número, un cuerpo ni un id de mensaje. El detalle de cada organización va a su pantalla y a los logs, con el id del objeto.
- OpenIddict escribe parámetros y claims personales en sus trazas internas: su categoría queda en `Warning` (`OpenIddictRegistration.cs`).
## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| `logger.LogInformation(...)` y extensiones directas similares | evitan la definición estructurada del evento y pueden asignar memoria aunque el nivel esté apagado | [arnés de reglas](/guides/reglas-del-cambio) y `CA1848` |
| Un método del contrato fuera de `OperationLog` | se pierde el registro común de fallos | el arnés avisa al retirar la llamada. `OperationLogTests` comprueba también la delegación |
| Registrar el pedido entero, códigos de acceso, tokens, enlaces de ingreso, contraseñas, correos o teléfonos completos | son secretos o datos personales. El código de error de negocio sí sirve para diagnosticar | el arnés avisa por argumentos reconocibles. `SensitiveToStringLoggingTests` verifica el `ToString` de los pedidos sensibles. El resto requiere revisión |
| Entregar una excepción al proveedor de logs o registrar su mensaje | el mensaje puede traer datos personales o de la base | `OperationLogTests` (unitario), `QueuedMessageRunnerTests` |
| Una métrica etiquetada por organización, por empresa o por un dato de un mensaje | multiplica las series y expone datos | `MetricTagsTests` |
| Activar `Include Error Detail` | una falla puede exponer los valores de la fila | el arnés frena activaciones explícitas en `appsettings*.json` y C# sin imprimir la cadena. Revisá también la configuración externa |
| Un bucle periódico propio con catches parciales | puede detener el host | `BackgroundExecutionArchitectureTests` |
## Copiá de
- `Application/Common/Logging/OperationLog.cs`
## Lo verifica
- `CA1848`: un `logger.LogX` directo rompe el build.
- `OperationLogTests`: todo método de un `I*Service` de Application corre en `OperationLog` (lee el IL), y una excepción se relanza sin registrar su mensaje.
- `SensitiveToStringLoggingTests`: los pedidos con datos sensibles ocultan sus valores en `ToString`.
- `RequestLogScopeTests`: el scope de cada pedido lleva solo el id de la persona y el de la organización.
- `MetricTagsTests`: ninguna métrica se etiqueta con la organización, la empresa, un teléfono, un correo ni un contenido.
- `QueuedMessageRunnerTests`: un mensaje que falla deja su error saneado.
- `RequestTraceToConsumerTests`: el consumidor de un mensaje que encoló un pedido corre en la traza del pedido, y uno encolado fuera de un pedido, en otra.
## Detalle
[backend.md §17](/architecture/backend-operacion#17-logging-openapi-health-rate-limiting-caché)

# Logs

**Regla:** se loguea solo con `[LoggerMessage]`. Cada método público de un servicio va envuelto en `OperationLog.RunAsync` (o `RunValueAsync`, si su contrato devuelve un valor sin `Result`). Nunca se registra un secreto ni un dato personal completo.

## Cómo se hace
1. **En un servicio,** una línea por método: `OperationLog.RunAsync(logger, timeProvider, "UpdateRole", async () => { … })`, con `TimeProvider` inyectado.
2. **`OperationLog` registra** el inicio, la duración al terminar y el código de error si falla. La cancelación se propaga sin registrarse como error, y una excepción se registra con `ExceptionLog` y se relanza.
3. **Un contrato que devuelve un valor sin `Result`,** como `IPermissionService`, usa `OperationLog.RunValueAsync`: registra lo mismo sin volcar el valor. Un método público que delega en uno privado del mismo servicio cuenta si el privado corre en `OperationLog`.
4. **Un log propio:** `[LoggerMessage(Level = …, Message = "…")] private static partial void LogX(ILogger logger, …);` en una clase `partial`. El mensaje va en inglés, con parámetros estructurados (`{RoleId}`), nunca concatenado.
5. **Correos y teléfonos,** siempre con `PersonalDataMask` (`Application/Common/Text`): el correo con dos letras y el dominio (`lu•••@gmail.com`) y el teléfono con sus últimos cuatro dígitos (`•••• 6789`), igual que en las pantallas y la auditoría.

### Rastrear un error
- `RequestLogScopeMiddleware` (`Api/RequestContext/`) abre en cada pedido con sesión un scope con el `UserId` y, si el acceso tiene organización, el `TenantId`. Salen del acceso ya validado, nunca del host.
- Fuera de Development y Testing, la consola escribe una línea JSON por log con sus scopes (`ServiceDefaults/Extensions.cs`). Así, el `traceId` que ve la persona lleva a la cuenta y a la organización.
- `TenantTelemetryMiddleware` suma al span `tenant.id` y `tenant.kind`. Plataforma, un pedido anónimo y el sitio público quedan sin organización.
- Un mensaje que encola un pedido (`IMessageQueue`) lleva la traza en su sobre de Wolverine: su consumidor corre con el mismo `TraceId` que el pedido, así un error de fondo se sigue hasta quien lo pidió. Un trabajo de Hangfire no tiene pedido de origen que seguir.
- El exportador OTLP se enciende con `OTEL_EXPORTER_OTLP_ENDPOINT`. La alerta de 5xx queda para la E10.

### Excepciones y métricas
- HTTP, `OperationLog`, el ejecutor de mensajes (`QueuedMessageRunner`) y el despachador de trabajos (`ScheduledJobDispatcher`) usan `ExceptionLog.Write`: el tipo y el stack de cada excepción interna, nunca su `Message`, su `Data` ni su `ToString()`.
- En los trabajos y consumidores de fondo, la cancelación se propaga y cualquier otro fallo se registra saneado y se relanza ([trabajos-de-fondo](trabajos-de-fondo.md)).
- Una métrica no lleva como etiqueta la organización, la empresa, un número, un cuerpo ni un id de mensaje. El detalle de cada organización va a su pantalla y a los logs, con el id del objeto.
- OpenIddict escribe parámetros y claims personales en sus trazas internas: su categoría queda en `Warning` (`OpenIddictRegistration.cs`).
## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| `logger.LogInformation(...)` directo | arma el mensaje aunque el nivel esté apagado y no tiene id de evento | `CA1848` (analizador) |
| Un método público de un servicio fuera de `OperationLog` | se pierde el inicio, la duración y el código de error | `OperationLogTests` |
| Loguear el pedido entero, códigos, tokens, enlaces de ingreso, contraseñas, correos o teléfonos completos | son secretos o datos personales | `SensitiveToStringLoggingTests` (el `ToString` de los pedidos); lo demás, la revisión |
| Entregar una excepción al proveedor de logs o registrar su mensaje | el mensaje puede traer datos personales o de la base | `OperationLogTests` (unitario), `QueuedMessageRunnerTests` |
| Una métrica etiquetada por organización, por empresa o por un dato de un mensaje | multiplica las series y expone datos | `MetricTagsTests` |
| `Include Error Detail` en la cadena de conexión | vuelca los valores de la fila en el error | la revisión (ningún test) |
| Un bucle periódico propio con catches parciales | puede detener el host | `BackgroundExecutionArchitectureTests` |
## Copiá de
- `Application/Common/Logging/OperationLog.cs`
## Lo verifica
- `CA1848` (E0): un `logger.LogX` directo rompe el build.
- `OperationLogTests` (E9): todo método de un `I*Service` de Application corre en `OperationLog` (lee el IL), y una excepción se relanza sin registrar su mensaje.
- `SensitiveToStringLoggingTests` (E1): los pedidos con datos sensibles ocultan sus valores en `ToString`.
- `RequestLogScopeTests` (E12): el scope de cada pedido lleva solo el id de la persona y el de la organización.
- `MetricTagsTests` (E12): ninguna métrica se etiqueta con la organización, la empresa, un teléfono, un correo ni un contenido.
- `QueuedMessageRunnerTests` (E17): un mensaje que falla deja su error saneado.
- `RequestTraceToConsumerTests` (E18, KAN-690): el consumidor de un mensaje que encoló un pedido corre en la traza del pedido, y uno encolado fuera de un pedido, en otra.
## Detalle
[backend.md §17](../architecture/backend-operacion.md#17-logging-openapi-health-rate-limiting-caché)

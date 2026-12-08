# Logs

**Regla:** se loguea solo con `[LoggerMessage]`. Cada método público de un servicio va envuelto en `OperationLog.RunAsync` (o `RunValueAsync`, si su contrato devuelve un valor sin `Result`). Nunca se registra un secreto ni un dato personal completo.

## Cómo se hace
- **En un servicio:** `OperationLog.RunAsync(logger, timeProvider, "UpdateRole", async () => { … })`. Registra el inicio, la duración al terminar y el código de error si falla. La cancelación se propaga sin registrar el evento de error 103. Es una línea por método; `TimeProvider` se inyecta. Un contrato que devuelve un valor sin `Result`, como `IPermissionService`, usa `OperationLog.RunValueAsync`: registra lo mismo sin volcar el valor. Un método público que delega en uno privado del mismo servicio cuenta si el privado corre en `OperationLog`.
- **Un log propio:** `[LoggerMessage(Level = …, Message = "…")] private static partial void LogX(ILogger logger, …);` en una clase `partial`.
- Mensajes en inglés, con parámetros estructurados (`{RoleId}`), no concatenados.
- Correos y teléfonos, siempre con `PersonalDataMask` (`Application/Common/Text`): el correo con dos letras y el dominio (`lu•••@gmail.com`), y el teléfono con sus últimos cuatro dígitos (`•••• 6789`). Es el mismo formato de las pantallas, los avisos y la auditoría.
- **Un 500 se puede rastrear** (N10): `RequestLogScopeMiddleware` (`Api/RequestContext/`, después de `TenantResolutionMiddleware`) abre en cada pedido con sesión un scope con `UserId` y, si el acceso tiene organización, `TenantId`, solo los ids y del acceso ya validado, nunca del Host; fuera de Development y Testing la consola escribe una línea JSON por log con sus scopes (`ServiceDefaults/Extensions.cs`), así el traceId que ve la persona lleva a la cuenta y a la organización. El span lleva además `tenant.id` y `tenant.kind` (`TenantTelemetryMiddleware`, E9); Plataforma, un pedido anónimo y el sitio público quedan sin organización. El id nunca es una dimensión de una métrica. El exportador OTLP y la alerta de 5xx van con la E10.
- **Una métrica no lleva la organización ni la empresa** como etiqueta, tampoco un número, un cuerpo o un id de mensaje (traspaso 15: ArquitecturaBase etiqueta por empresa la cola de ARCA y pide métricas de WhatsApp por organización; acá no). El detalle de cada organización o empresa va a su pantalla («Números», «Para resolver», la conexión de ARCA) y a los logs, con el id del objeto: el comprobante, el envío o la conexión.
- **Excepciones inesperadas:** HTTP, `OperationLog`, el ejecutor de mensajes (`QueuedMessageRunner`) y el despachador de trabajos recurrentes (`ScheduledJobDispatcher`) usan `ExceptionLog.Write`: tipo y stack de cada excepción interna, nunca `Message`, `Data`, `ToString()` ni el objeto Exception. Los identificadores técnicos van en un scope. En los trabajos y consumidores de fondo, la cancelación del host o de la sesión del lock se propaga y cualquier otro fallo se registra con `ExceptionLog` y se relanza saneado ([trabajos-de-fondo](trabajos-de-fondo.md)).
- OpenIddict emite parámetros OIDC y claims personales en sus trazas internas. Su categoría se limita a `Warning` mediante `LoggerFilterOptions` después de cargar la configuración; una captura de pruebas en `Trace` sigue observando los logs de la aplicación sin exponer esos valores.

## Prohibido
- `logger.LogInformation(...)` directo.
- Loguear el request entero, códigos, tokens, enlaces de ingreso, contraseñas, emails o teléfonos completos.
- Una métrica etiquetada por organización, por empresa o por un dato de un mensaje.
- `Include Error Detail` en la cadena de conexión.
- Entregar una excepción al proveedor de logs o registrar su mensaje; copiar bucles periódicos con catches parciales que puedan detener el host.

## Copiá de
- `Application/Common/Logging/OperationLog.cs` (E1)

## Lo verifica
- `CA1848` (E0), `SensitiveToStringLoggingTests` (E1), `ControllerInputContractTests` (E1), `BackgroundExecutionArchitectureTests` (KAN-428), `QueuedMessageRunnerTests` y `ScheduledJobClusterTests` (E17: fallas saneadas en trabajos y consumidores), `OperationLogTests` (E9: todo método de un `I*Service` de Application corre en `OperationLog`; lee el IL), `TenantTelemetryTests` (E9), `RequestLogScopeTests` y `MetricTagsTests` (E12: el scope con los ids y las métricas sin etiquetas de organización, empresa, teléfono, correo ni contenido)

## Detalle
[backend.md §17](../architecture/backend.md#17-logging-openapi-health-rate-limiting-caché)

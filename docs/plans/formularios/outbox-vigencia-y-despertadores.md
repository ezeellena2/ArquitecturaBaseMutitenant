# Costuras transversales previas a la E18 · Parte 2: outbox, vigencia, despertadores y cola de muertos (spec)

**Estado:** cerrado · verificada el 2026-12-09. Parte 2 de las costuras previas a la E18. `KAN-471`, `KAN-472`, `KAN-427` y `KAN-428`. [ADR 0066](../../decisions/0066-lo-que-no-se-sabe-si-salio.md) y [ADR 0076](../../decisions/0076-mensajeria-y-trabajos-programados.md).

## Qué leer ✓

1. **Lo anterior:** la [Parte 1](patrones-transversales-pre-e18.md) (`KAN-440` ya dejó Difusiones y Flows con disparos agendados a 5 y 15 min, y `F1` dejó traducido `Outbox.Delivery.Expired`) y la migración `KAN-398` (`OutboxDrain`, `DrainGate` y `WhatsAppDeliveryObserver`).
2. **Decisiones:** enmiendas del 2026-12-08 a [0066](../../decisions/0066-lo-que-no-se-sabe-si-salio.md), [0076](../../decisions/0076-mensajeria-y-trabajos-programados.md) y [0077](../../decisions/0077-patrones-transversales-pre-e18.md) en el [índice](../../decisions/README.md).
3. **Fichas:** [trabajos-de-fondo](../../rules/trabajos-de-fondo.md), [guardado](../../rules/guardado.md), [modulos](../../rules/modulos.md), [modulos-habilitados](../../rules/modulos-habilitados.md), [configuracion](../../operations/configuracion.md) y [tests](../../rules/tests.md).
4. **Código para copiar:** `Infrastructure/Messaging/OutboxDispatchStore.cs`, `Infrastructure/Messaging/OutboxDrain.cs`, `Application/Services/Messaging/OutboxDispatchService.cs`, `Application/Modules/WhatsApp/Services/WhatsAppDeliveryObserver.cs`, `Infrastructure/Messaging/Email/EmailLoginCodeChannel.cs` y `Infrastructure/Persistence/PostgresHealthCheck.cs`.
5. **Referencia de producto:** decisión 1 del usuario del 2026-12-08 (ningún envío sale tarde; vigencias por categoría y estado `Failed` visible). La edición visual de `KAN-475` está en [Configuración de Plataforma](../../features/plataforma.md#vigencia-máxima-de-la-cola-de-salida).

## Qué se construye

1. **Vencimiento en bloque fuera del reclamo y `RecordExpiredAsync` en transacción aparte (`KAN-471`):**
   - Antes de reclamar en `OutboxDispatchStore`, una operación en bloque (`UPDATE ... RETURNING`, acotada por lote y repetida mientras haya vencidos) pasa las filas en `Pending`/`Failed` sin lease activo y con `DiscardAfterUtc <= nowUtc` a **`OutboxStatus.Failed`**, `LastErrorCode = "Outbox.Delivery.Expired"` y `NextAttemptAtUtc = null`. Así una ráfaga de cientos de códigos vencidos tras una caída de SMTP nunca consume las 25 vueltas de `ClaimNextAsync` ni frena la cola detrás de `FindNextDueAtUtcAsync`.
   - `IOutboxDeliveryObserver` suma `RecordExpiredAsync(Guid messageId, DateTime expiredAtUtc, CancellationToken ct)` corrido en su **propia transacción** fuera de la del reclamo (un error del observador no revierte un reclamo válido, y no toca las marcas de falta de pago ni de reconexión de `RecordRejectedAsync`). `WhatsAppDeliveryObserver` consolida ahí `PlatformWhatsAppChatMessages`, chats de organización, ítems de difusión e invitaciones.
2. **Vigencia `DiscardAfterUtc` obligatoria en los 13 canales (`KAN-471`):**
   - `OutboxMessage.Enqueue` y `IOutbox` exigen `DiscardAfterUtc` no nulo, contado desde **`NotBeforeUtc ?? CreatedAtUtc`** (para no vencer antes de salir lo que el usuario o el pacer programaron para más tarde).
   - Plazos propios: códigos de correo y WhatsApp (`10 min` / `LifetimeMinutes`), invitaciones (`invitation.ExpiresAtUtc`), Flows (`session.ExpiresAtUtc`) y respuestas/plantillas acotadas al cierre de ventana de 24 h de Meta si vence antes.
   - Para el resto, `IOutboxValidityPolicy` provee los cinco valores aprobados por el usuario: respuestas automáticas de bot **`15 min`**, chat y plantillas **`24 h`**, difusiones **`24 h`** (desde `NotBeforeUtc ?? CreatedAtUtc`), avisos de cuenta y alertas **`24 h`**, y avisos legales obligatorios de baja o cierre **`72 h`**.
   - `OutboxValidityArchitectureTests` verifica que ningún emisor de `src/` pase `DiscardAfterUtc` nulo.
3. **Cierre de despertadores, red única cada 15 min y fin de `* * * * *` (`KAN-472`, `KAN-427`):**
   - Se cierran los cuatro huecos que dependían del rescate por minuto: (a) bootstrap de un paso al arrancar el host (registrado en `BackgroundExecutionArchitectureTests`), (b) reintento diferido cuando `AreKeyRingsReadyAsync` da `false` en `OutboxDrain`, (c) mensaje de guardia agendado en Wolverine con `delay = LeaseDuration` al reclamar lease de turno del Asistente o publicación de Formularios, y (d) puerto neutral `IModuleActivationObserver` disparado en la UoW de `PlatformFeatureWriter` al habilitar un módulo en `TenantFeatures` (despertando publicaciones/envíos pendientes, `KAN-427`), más disparo agendado para `WhatsAppWaitingNoticeJob` (pasando su respaldo a `15 min`).
   - Se retiran los cinco `*RescueJob` de `* * * * *` (`OutboxRescueJob`, `AssistantTurnRescueJob`, `FormPublicationRescueJob`, `AccountRecoveryNoticeJob`, `WhatsAppInboundRescueJob`), reemplazados por una sola red de seguridad cada **15 minutos**, y se activa `ScheduledJobFrequencyArchitectureTests` prohibiendo cualquier `IScheduledJob` con frecuencia de cada minuto.
4. **Monitoreo de `wolverine_dead_letters` sin competir con `Health = 1` (`KAN-472`, `KAN-428`):**
   - Un muestreador liviano lee cada `60 s` la cantidad de filas ingresadas a `messaging.wolverine_dead_letters` en la ventana reciente usando una conexión fuera del pool `Health = 1` (`DatabaseConnections.Messaging` o `Jobs`), y el health check de `/health` (excluido de `/alive`) lee solo el último valor en memoria para reportar `Degraded` sin bloquear el `SELECT 1` ni degradar 14 días por un muerto histórico.

## Pantallas ✓

Sin pantallas ni tableros nuevos (`Outbox.Delivery.Expired` ya quedó traducido en la Parte 1; la edición visual de las 5 vigencias en Configuración de Plataforma es `KAN-475`).

## Contrato ✓

Sin cambios en rutas ni esquemas de `openapi.json`.

## Datos ✓

El vencimiento opera sobre `platform."OutboxMessages"`. La salud usa `messaging.wolverine_dead_letters` y su nuevo índice parcial de `failed_at`, creado concurrentemente por `20261209131212_DeadLetterHealthIndex`. `mt_app` tiene permiso de lectura desde `20261207185900_MessagingSchema`.

## Pasos ✓

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| B1 | Vencimiento en bloque fuera del reclamo, estado `Failed` y `RecordExpiredAsync` (`KAN-471`) | `D/Messaging/OutboxMessage.cs`, `I/Messaging/{OutboxDispatchStore,OutboxDrain}.cs`, `A/Interfaces/Integrations/Messaging/IOutboxDeliveryObserver.cs`, `A/Services/Messaging/OutboxDispatchService.cs`, `A/Modules/WhatsApp/Services/WhatsAppDeliveryObserver.cs` | `OutboxDispatchStore.cs`, `WhatsAppDeliveryObserver.cs` | 100 vencidos + 1 válido salen en una pasada sin frenarse; `PlatformWhatsAppChatMessages` queda `Failed` con `Outbox.Delivery.Expired` y sin marcar falta de pago |
| B2 | `DiscardAfterUtc` obligatorio en los 13 emisores + `IOutboxValidityPolicy` + guarda (`KAN-471`) | `A/Interfaces/Integrations/Messaging/IOutboxValidityPolicy.cs`, los 13 canales emisores (`WhatsAppLoginCodeChannel`, invitaciones, Flows, bot, chat, plantillas, difusiones con `NotBeforeUtc`, avisos y legales) y `OutboxValidityArchitectureTests.cs` | `EmailLoginCodeChannel.cs` | test de cada categoría (incluida difusión programada a futuro) y `OutboxValidityArchitectureTests` con negativo |
| B3 | Despertadores completos, red única de 15 min y `ScheduledJobFrequencyArchitectureTests` (`KAN-472`, `KAN-427`) | bootstrap de arranque, `OutboxDrain.cs` (espera de anillo), guardia a `LeaseDuration` en turnos/publicaciones, `IModuleActivationObserver` en `PlatformFeatureWriter`, ajuste de `WhatsAppWaitingNoticeJob`, retiro de los 5 `*RescueJob` a red de 15 min, `BackgroundExecutionArchitectureTests.cs` y `ScheduledJobFrequencyArchitectureTests.cs` | `ScheduledJobCatalogSync.cs`, `QueuedMessageRunner.cs` | publicación creada con `forms` apagado sale al habilitarlo; `OutboxDrain` reintenta al quedar listo el anillo; 0 jobs con `* * * * *` |
| B4 | Salud de `wolverine_dead_letters` fuera de `Health = 1` (`KAN-472`, `KAN-428`) | muestreador de ventana reciente + `DeadLetterHealthCheck.cs` en `/health` (fuera de `/alive`) | `RedisHealthCheck.cs`, `PostgresHealthCheck.cs` | dead-letter reciente → `/health` `200 Degraded` y `/alive` `200 Healthy`; dead-letter viejo fuera de ventana → `Healthy`; `ConnectionBudgetTests` en verde |

## Acciones del asistente ✓

Ninguna.

## Qué verificar al arrancar ✓

Confirmar que `KAN-440` (`B7` de la Parte 1) ya dejó `WhatsAppBroadcastJob` y `WhatsAppFlowDeprecationJob` fuera de `* * * * *`, y que `F1` de la Parte 1 ya dejó la traducción es/en de `Outbox.Delivery.Expired`.

## Cierre del código

| Paso | Resultado |
| --- | --- |
| K0, B1 y B2 | Las 13 vías tienen vencimiento. El drenaje consolida los envíos vencidos fuera del reclamo y sigue entregando los vigentes. |
| B3 | Arranque, anillo de claves, cambio de módulo, lease y espera de WhatsApp tienen despertador. Los cinco rescates pasan a una red cada 15 min. |
| B4 | `/health` lee una muestra de 60 s. Las fallas históricas quedan fuera de la ventana y el muestreo usa Messaging. |
| Pruebas | Build sin advertencias. Suites completas de back y front, con repetición dirigida de sus fallos y las pruebas nuevas. |

El código listo habilita la [Parte 3 (Rendimiento y SSE)](rendimiento-y-avisos-sse.md).

## Verificación operativa

Corte inicial del back `61dc6801` y del front `2204aec1`, con los ajustes de verificación en `main`.

| Paso | Resultado |
| --- | --- |
| Contrato | El OpenAPI conserva el mismo blob durante la Parte 2. Pasó la traducción de la falla por vigencia en español e inglés. |
| Drenaje con dependencias reales | Los vencidos quedaron fallidos y el vigente salió en el mismo pase. Se verificaron la señal de falta de pago, el despertar al habilitar Formularios y el reintento con el anillo de claves. |
| Operación | El tablero autentica al operador y muestra la red cada quince minutos. Una falla reciente de Wolverine degrada `/health` con HTTP 200 y conserva `/alive` saludable. |

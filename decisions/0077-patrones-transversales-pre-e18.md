---
title: "ADR 0077 · Costuras transversales previas a la E18: turnos sin sondeo, barridos con descubrimiento, idempotencia durable común y clientes HTTP externos"
sidebarTitle: "Costuras transversales previas a la E18: turnos sin sondeo, barridos con descubrimiento, idempotencia durable común y clientes HTTP externos"
---

<Info>
**Estado:** enmendada · **Programada:** parcial (E10) · **Aceptada:** 2026-12-08
</Info>

## Contexto

- La revisión de patrones repetidos del 2026-12-08 buscó en el código del back y del front otros mecanismos con la misma forma que llevó a los 23 `PeriodicWorker`: problemas transversales resueltos bien en aislamiento pero copiados con variantes caseras de etapa en etapa y sin un test de arquitectura que frenara la copia siguiente.
- La migración `KAN-398` elimina el sondeo en reposo de los 23 workers y agrega consulta previa a los tres trabajos por minuto de WhatsApp, pero deja abiertos dos focos de consultas innecesarias a PostgreSQL:
  1. mientras una persona espera la respuesta del Asistente, `AssistantStreamResult` sondea PostgreSQL cada `100 ms` (6 lecturas y 2 líneas de `OperationLog` por vuelta) y `AssistantTurnRunner.MonitorAsync` despierta cada `200 ms` (~7 lecturas y 2 `OperationLog`), sumando unas 95 consultas SQL por segundo por pestaña activa (`KAN-455`);
  2. cinco trabajos recurrentes de 15 minutos, 1 hora y 1 día siguen recorriendo `platform.Tenants` alcance por alcance sin preguntar antes quién tiene filas vencidas; `AssistantRetentionJob` recorre cada 15 minutos todas las organizaciones y también todos los espacios `Personal` B2C registrados (`KAN-456`).
- En paralelo, las etapas E18 a E25 estaban por multiplicar otras tres variantes caseras:
  - **Idempotencia durable (`DurableReference`, `KAN-457`):** tras `PlatformFactorOperations` y `AssistantDurableOperations`, los planes de E18 (`WhatsAppChatFiles`), E20/E21/E25 (`FormRecords.SourceKey`) y E25 (`AssistantAudios`) sumaban tres adaptadores y libretas más, agregando columnas HTTP (`IdempotencyKey`, `OwnerUserId`, `BodyHash`) a tablas de negocio.
  - **Clientes HTTP externos (`KAN-458`):** siete clientes salientes (Meta, Anthropic y Cloudflare DNS) tienen cuatro configuraciones distintas porque `ServiceDefaults` prende globalmente loggers HTTP, redirecciones y un `CircuitBreaker` compartido entre todas las organizaciones; `CloudflareDnsTxtLookup` no atrapa `Polly.ExecutionRejectedException` y responde 500 ante un vencimiento de plazo de Polly.
  - **Reglas del arnés sin guarda automática (`KAN-459`):** cinco reglas de `docs/rules/` carecían de test o `BannedSymbols`, y dos ya se habían roto (`crypto.randomUUID()` por intento en `PlatformAssistantRetentionPart.tsx` y respuestas `501` residuales en rutas ya conectadas del chat de WhatsApp).

## Decisión

### 1. Turno activo del Asistente despertado por señal, con respaldo espaciado (`KAN-455`)

- `AssistantStreamResult` y `AssistantTurnRunner.MonitorAsync` dejan de sondear PostgreSQL cada `100 ms` y `200 ms`.
- Nace `IAssistantTurnNotifier`, en `Application/Modules/Assistant/Interfaces/Integrations/`, implementado en Infrastructure con dos vías complementarias sin estado de negocio:
  1. notificación inmediata en memoria para los lectores/ejecutores de la misma copia;
  2. publicación liviana por Redis Pub/Sub (`mt:assistant:turn:{turnId}`, llevando únicamente la señal técnica `"u"` o `"s"` (también acepta `"frame"` y `"stop"`), nunca texto, prompts ni datos personales) para despertar otra copia.
- **Enmienda del 16/12/2026.** Retiramos los dos sondeos cada 2 s. El lector se despierta por señal o reconexión y reautoriza antes de emitir tramas. Hay una única lectura al plazo del turno más el cierre. Solo si falta la suscripción remota, el latido HTTP de un lector activo también comprueba el turno ([ADR 0058](/decisions/0058-sin-redis-la-copia-sigue-en-el-trafico)). El monitor controla Detener por señal y revalida al renovar la reserva del turno.
- Las lecturas internas de espera que no devuelven tramas nuevas ni cambio terminal no emiten `OperationLog` de nivel `Information`.

### 2. Descubrimiento previo obligatorio en todo trabajo recurrente multi-organización (`KAN-456`)

- Ningún `IScheduledJob` (cualquiera sea su frecuencia: 1 minuto, 15 minutos, 1 hora o 1 día) recorre `platform.Tenants` a ciegas con `TenantJobRunner.RunBusinessesAsync` o `RunActiveBusinessesAsync`.
- Todo trabajo recurrente que actúa por organización o espacio personal descubre primero, en una sola consulta sin exponer datos del alcance (función SQL `SECURITY DEFINER` mínima que solo retorna `uuid[]` de los `TenantId` con filas vencidas, como `platform.purge_outbox_messages` y la red de seguridad de la [0075 §7](/decisions/0075-archivos-en-el-nucleo)), los alcances que efectivamente tienen trabajo pendiente y pasa esa lista a `TenantJobRunner.RunAsync(tenantIds, ...)`.
- Con cero alcances vencidos, la corrida hace una sola consulta y abre cero scopes y cero transacciones por organización. Un test en `ArchitectureTests` prohíbe llamadas directas a `RunBusinessesAsync` o `RunActiveBusinessesAsync` desde `IScheduledJob`.

### 3. Una sola pieza de idempotencia durable en el núcleo, con extensión por caso (`KAN-457`)

Siguiendo el mismo diseño de **motor común + estrategia/contribuidor por uso** de `StoredFiles` ([ADR 0075](/decisions/0075-archivos-en-el-nucleo)):

- El núcleo es dueño del registro transaccional de `IdempotencyMode.DurableReference` en dos tablas simétricas:
  - `tenant."DurableIdempotencyBindings"` (`ITenantOwned`, filtro EF `"Tenant"`, `FORCE RLS` y trigger `prevent_tenant_change`), para los accesos `business` y `consumer` (cuyo `TenantId` es el de la organización o el del espacio personal);
  - `platform."PlatformDurableIdempotencyBindings"`, para operaciones de Plataforma o sin `TenantId`.
- Columnas del vínculo: `Id`, `TenantId` (en `tenant`), `OwnerUserId`, `Key` (`uuid`), `Kind` (`varchar(80)`), `Route` (`varchar(300)`), `BodyHash` (`varchar(64)`), `TargetId` (`uuid`) y `CreatedAtUtc`, con índice único por `(TenantId, OwnerUserId, Key)` y `(OwnerUserId, Key)` respectivamente, más purga de retención técnica cuando el recurso objetivo ya no existe o venció su ventana.
- **Cómo se escribe:** el servicio dueño crea o actualiza su entidad de negocio y llama a `IDurableIdempotencyWriter.Bind(kind, targetId)` dentro de **su misma `IUnitOfWork`**. Si la transacción revierte, no queda vínculo.
- **Cómo se extiende cada caso:** cada módulo o área declara únicamente un `IDurableIdempotencyContributor` (`Kind` y `ReplayAsync(targetId, ct)`). El motor común del núcleo busca el vínculo por `(OwnerUserId, Key)`, compara `Route` y `BodyHash` (`422 Request.IdempotencyKeyReused` si cambió el pedido; `409 General.InProgress` si la reserva en vuelo sigue abierta en `IdempotencyStore`) y delega en el contribuidor registrado para ese `Kind` únicamente revalidar el permiso/pertenencia actual sobre `targetId` y proyectar la respuesta (`StatusCode`, `Location?` y cuerpo).
- Las dos implementaciones históricas (`PlatformFactorOperations` y `AssistantDurableOperations`) quedan en lista cerrada sin romperse; todo uso nuevo desde la E18 (`whatsapp:chat-file`, `forms:entry`, `forms:correction`, `forms:document`, `assistant:audio`) usa esta pieza sin agregar `IdempotencyKey` ni `BodyHash` en tablas de negocio, vigilado por `ArchitectureTests`.

### 4. Un solo registro para clientes HTTP hacia proveedores externos (`KAN-458`)

- Todo `HttpClient` que sale hacia un proveedor externo se registra mediante `ExternalHttpClientExtensions`, en `Infrastructure/Http/`, con perfiles explícitos (`ProviderApi`, `ExternalMediaNoRedirect`, `PublicLookup`):
  - quita siempre los loggers HTTP por defecto (`RemoveAllLoggers()`) para que ninguna URL con query sensible o encabezado quede trazada;
  - fija siempre `SocketsHttpHandler` con `AllowAutoRedirect = false` y `PooledConnectionLifetime` acotado;
  - desactiva el `CircuitBreaker` por proceso cuando el cliente atiende pedidos de múltiples organizaciones (evitando que una organización mal configurada abra el circuito de las demás);
  - provee `ExternalHttpFailureClassifier`, que traduce de forma uniforme `HttpRequestException`, timeouts de socket/cancelación interna y `Polly.ExecutionRejectedException` (`TimeoutRejectedException` y `BrokenCircuitException`), eliminando el 500 de `CloudflareDnsTxtLookup`.
- `ServiceDefaults` deja de inyectar un `StandardResilienceHandler` con `CircuitBreaker` global sobre clientes externos, y `ArchitectureTests` prohíbe invocar `AddHttpClient` en `src/` fuera de `Infrastructure/Http/`.

### 5. Guardas automáticas del arnés y costuras programadas para etapas siguientes (`KAN-459`, `KAN-460`, `KAN-461`, `KAN-462`)

- **En esta misma etapa previa a la E18 (`KAN-459`):** entran las cinco guardas faltantes (`PeriodicTimer`/`Timer` y `UseRateLimiter`/`[EnableRateLimiting]` en `BannedSymbols.txt`; `PhonePropertyTests`, `CustomWorkTableTests` y `ClosedStageNo501ContractTests` en `ArchitectureTests`; `datos-y-api-guard.test.ts` en el front), corrigiendo `PlatformAssistantRetentionPart.tsx` y los `501` residuales del chat de WhatsApp.
- **En la E18 B11 (`KAN-460`):** la extracción a `Api/Uploads/` unifica la reserva liviana (`IExclusiveSlots` + `ConcurrencyLimiter` por copia) con la lectura segura de cuerpo de `FormCatalogFileSlotAttribute` (`EnableBuffering()`, `DeadlineBody`, `MinDataRate` y `413`), reusada luego en E20, E21 y E25.
- **Antes de la E23 (`KAN-461`):** unificar `IPrivacyKeyHasher` y una primitiva común de contadores por ventana/día civil para no seguir sumando tablas de contadores por módulo (`WhatsAppAssistantCounters` en E23 y `FormDocumentCounters` en E25).
- **En la E10 B6 (`KAN-462`):** cerrar la tolerancia entre dos versiones desplegadas en `SharedCache` (`JsonException` → lectura directa), `FormDraft.FromJson` (`format` leído antes de deserializar enums), conversores string-enum en tablas append-only globales (`SecurityEvents`) y el interruptor único `BackgroundExecution:Enabled` para restauración.

## Alternativas descartadas

- **Dejar el sondeo de 100/200 ms del Asistente porque `KAN-398` ya sacó el reposo:** en reposo da cero, pero con decenas de personas usando el Asistente a la vez multiplica ~95 consultas SQL/s por persona contra un pool de 10 conexiones por copia.
- **Seguir copiando `AssistantDurableAdapter` en E18, E20 y E25:** mezcla columnas técnicas HTTP dentro de entidades de dominio (`WhatsAppChatFiles`, `FormRecords`, `AssistantAudios`) y quintuplica la lógica de replay y validación de hash.
- **Confiar en revisiones manuales sin tests de arquitectura:** fue exactamente el motivo por el que nacieron los 23 `PeriodicWorker` y por el que ya se colaron `crypto.randomUUID()` en un guardado del front y `501` residuales en rutas activas.

## Consecuencias

- La E18 arranca con el molde HTTP externo listo para `IWhatsAppMediaClient` (B4), la pieza común de idempotencia durable lista para `POST conversations/{id}/attachments` (B11, sin columnas `IdempotencyKey`/`BodyHash` en `WhatsAppChatFiles`), las guardas de arquitectura activas y el Asistente y las retenciones sin sondeos ni barridos masivos.
- Las etapas E20, E21 y E25 reusan `IDurableIdempotencyContributor` y la barrera común de `Api/Uploads/` en lugar de crear adaptadores de almacenamiento ni limitadores nuevos.

## Enmiendas

**2026-12-08.** Se amplía para sanear antes de la E18 todo el bloque técnico sin pantallas nuevas: suma los ajustes de caché y cuotas de la [0052](/decisions/0052-cache-compartida-redis), los disparos puntuales de difusiones y Flows, la vigencia y los despertadores del outbox con su red de seguridad cada 15 minutos ([0076](/decisions/0076-mensajeria-y-trabajos-programados)) y los avisos en vivo que retiran los sondeos del front ([0078](/decisions/0078-avisos-en-vivo-por-sse)). La tolerancia entre versiones de la §5, con el interruptor `BackgroundExecution:Enabled`, queda para la E10.

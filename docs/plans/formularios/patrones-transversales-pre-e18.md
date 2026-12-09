# Costuras transversales previas a la E18 (spec)

**Estado:** **Verificada el 2026-12-09**. Parte 1 de las costuras previas a la E18. [ADR 0077](../../decisions/0077-patrones-transversales-pre-e18.md), `KAN-455` a `KAN-459`, `KAN-440` y `KAN-470`. La siguen la [Parte 2](outbox-vigencia-y-despertadores.md) y la [Parte 3](rendimiento-y-avisos-sse.md).

## Qué leer ✓

1. **Lo anterior:**
   - la base de mensajería y trabajos programados ([ADR 0076](../../decisions/0076-mensajeria-y-trabajos-programados.md)) y el plan de migración de los 23 workers ([cierre en la ADR 0076](../../decisions/0076-mensajeria-y-trabajos-programados.md#el-código-listo-de-la-migración-kan-398), especialmente B8, B9, B14 y B18);
   - la pieza de archivos del núcleo ([ADR 0075](../../decisions/0075-archivos-en-el-nucleo.md)), modelo del patrón motor común + contribuidor por uso (`IFileUseContributor`) y de la función `SECURITY DEFINER` que devuelve solo `TenantId` con vencimientos;
   - las [costuras de módulos](costuras-de-modulos.md), modelo de etapa transversal sin pantallas nuevas.
2. **Decisiones:**
   - la [ADR 0077](../../decisions/0077-patrones-transversales-pre-e18.md), que manda;
   - la [0058](../../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md) (sin Redis la copia sigue funcionando con PostgreSQL), la [0060](../../decisions/0060-dos-versiones-conviven.md) (convivencia de versiones, con la excepción documentada mientras la E10 siga pendiente, decisión 123), la [0064](../../decisions/0064-reglas-de-toda-la-ia.md) (turnos, privacidad y fallas de proveedores de IA) y la 0026 del [índice](../../decisions/README.md) (idempotencia).
3. **Fichas:**

| Ficha | Por qué |
| --- | --- |
| [trabajos-de-fondo](../../rules/trabajos-de-fondo.md) | descubrimiento previo obligatorio en `IScheduledJob`, sin timers ni tablas `*Work` caseras |
| [idempotencia](../../rules/idempotencia.md) | suma la pieza común de `DurableReference` (`DurableIdempotencyBindings` + `IDurableIdempotencyContributor`) |
| [guardado](../../rules/guardado.md) | el vínculo durable se escribe dentro de la misma `IUnitOfWork` del servicio dueño |
| [multitenancy](../../rules/multitenancy.md) y [persistencia-ef](../../rules/persistencia-ef.md) | `DurableIdempotencyBinding` (`ITenantOwned`, `FORCE RLS`) y su par en `platform`, más las funciones `SECURITY DEFINER` que solo retornan `uuid` |
| [logs](../../rules/logs.md) | clientes HTTP externos sin loggers crudos y espera del stream sin inundar `OperationLog` |
| [telefonos](../../rules/telefonos.md) y [cuotas](../../rules/cuotas.md) | guardas `PhonePropertyTests` y símbolos prohibidos de limitadores por proceso |
| [contrato-http](../../rules/contrato-http.md) | retiro de `501` residuales en etapas cerradas y guarda `ClosedStageNo501ContractTests` |
| [datos-y-api](../../../../ArquitecturaBaseMutitenantFront/docs/rules/datos-y-api.md) | guarda estática del front y reutilización de `Idempotency-Key` en `PlatformAssistantRetentionPart.tsx` |
| [tests](../../rules/tests.md) | cada test de arquitectura nuevo lleva su control negativo |

4. **Código para copiar:**
   - descubrimiento previo entre organizaciones: `Infrastructure/Modules/WhatsApp/Persistence/Readers/WhatsAppChannelReader.cs` (`KAN-398` B14) y `Infrastructure/Messaging/OutboxRetentionRepository.cs`;
   - motor común + contribuidor por uso: `Application/Services/Features/ModuleLimitResolver.cs` + `IModuleLimitContributor`;
   - transporte HTTP externo aislado: `Infrastructure/Modules/Assistant/AssistantModule.cs` (`AnthropicChatClientBuilder.TransportName`) y `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs` (`ConfigureMetaResilience`);
   - guarda de propiedades de dominio: `tests/ArquitecturaBaseMultitenant.ArchitectureTests/EmailPropertyTests.cs`;
   - guarda estática del front: `../ArquitecturaBaseMutitenantFront/src/test/format-usage.test.ts`.
5. **Referencia de producto:** ninguna externa; no cambia lo que ve ni lo que puede hacer una persona.

## Qué se construye

Cinco ajustes internos para que el bloque E18–E25 crezca sobre piezas únicas y vigiladas automáticamente:

1. **Stream y monitor del Asistente por señal (`KAN-455`):** cuando el ejecutor del turno persiste tramas nuevas o cierra el turno, y cuando una persona pide `Detener`, `IAssistantTurnNotifier` despierta al lector SSE y al monitor del turno (en memoria dentro de la misma copia y por Redis Pub/Sub entre copias, sin enviar contenido del chat por el canal). El sondeo a PostgreSQL queda solo como respaldo cada `2 s` (que sostiene el flujo completo si Redis cae, 0058), conservando todas las comprobaciones de autorización y privacidad antes de emitir cada lote y sin escribir `OperationLog` `Information` en vueltas vacías.
2. **Cinco recurrentes con consulta previa de vencimientos (`KAN-456`):** `AssistantRetentionJob` (cada 15 min), `InvitationExpiryJob` (cada hora), `WhatsAppFlowSessionCleanupJob` (cada hora), `InvitationRetentionJob` (diario) y el tramo por organización de `WhatsAppMessageRetentionJob` (diario) consultan primero qué `TenantId` tienen filas vencidas (mediante funciones `SECURITY DEFINER` que devuelven únicamente `uuid`, sin exponer filas) y entran con `TenantJobRunner.RunAsync` solo a esos alcances.
3. **Motor único de idempotencia durable con estrategia por caso (`KAN-457`):** el núcleo provee `DurableIdempotencyBinding` (`tenant`, con `FORCE RLS`) y `PlatformDurableIdempotencyBinding` (`platform`), escritos en la misma `IUnitOfWork` del caso de uso con `IDurableIdempotencyWriter`, más `IDurableIdempotencyContributor` para que cada caso específico solo revalide permisos sobre `TargetId` y proyecte la respuesta.
4. **Registro único de clientes HTTP externos (`KAN-458`):** `ExternalHttpClientExtensions` en `Infrastructure/Http/` centraliza los siete `HttpClient` externos (Meta, Anthropic y Cloudflare DNS) con `RemoveAllLoggers()`, `AllowAutoRedirect = false`, sin `CircuitBreaker` compartido entre organizaciones y con `ExternalHttpFailureClassifier` (atrapando `Polly.ExecutionRejectedException` para que `CloudflareDnsTxtLookup` devuelva `TenantDomainErrors.DnsUnavailable` en lugar de 500).
5. **Cinco alarmas automáticas del arnés y limpieza de dos desvíos (`KAN-459`):** entradas en `BannedSymbols.txt` (`PeriodicTimer`, `Timer`, `EnableRateLimitingAttribute`, `UseRateLimiter`), `PhonePropertyTests`, `CustomWorkTableTests`, `ExternalHttpClientRegistrationTests`, guarda de `TenantJobRunner` en `IScheduledJob` y `ClosedStageNo501ContractTests` en el back (quitando el `501` residual de las dos rutas de formularios del chat de WhatsApp, en coordinación con `KAN-450`), más `datos-y-api-guard.test.ts` en el front (corrigiendo la clave de idempotencia de `PlatformAssistantRetentionPart.tsx`).

## Pantallas ✓

Sin pantallas ni tableros nuevos. `PlatformAssistantRetentionPart.tsx` conserva exactamente su diseño y textos actuales; solo mantiene la misma `Idempotency-Key` mientras dura un intento de guardado hasta que termina o cambia el valor.

## Contrato ✓

- **Rutas nuevas:** ninguna.
- **Rutas que limpian documentación obsoleta (`KAN-459`, coordinado con `KAN-450`):** `GET` y `POST /api/organization/whatsapp/{customers|internal}/conversations/{id}/forms` (`OrganizationWhatsAppConversationsControllerBase` y `WhatsAppAttentionContractContributor.Forms`) dejan de publicar `501 General.Contract.NotImplemented`, porque ya están conectadas desde la E14. El front regenera `src/shared/api/generated/schema.d.ts` con `npm run contracts`.
- **Errores:** ninguno nuevo. `POST /api/organization/domains/{id}/verify` (y rutas que usan `IDnsTxtLookup`) pasan a responder consistentemente `503 Tenancy.Domain.DnsUnavailable` también cuando Polly corta por `TimeoutRejectedException` o `BrokenCircuitException`, como ya declaraba su contrato.
- **Idempotencia y concurrencia:** sin cambios en encabezados ni códigos HTTP (`400`, `409`, `422` e `Idempotent-Replayed: true` siguen idénticos); cambia la costura interna para los usos nuevos de `DurableReference`.

## Datos ✓

Una migración aditiva `<fecha>_DurableIdempotencyAndRetentionDiscovery.cs` (con la excepción de la 0060 anotada, decisión 123, y `Down` que se niega si hay vínculos guardados):

1. **`tenant."DurableIdempotencyBindings"`** (`ITenantOwned`, filtro EF `"Tenant"`, `EnableTenantRls` con `FORCE ROW LEVEL SECURITY` y trigger `prevent_tenant_change`, sin auditoría de negocio por ser registro técnico de transporte) y **`platform."PlatformDurableIdempotencyBindings"`** (global de Plataforma):
   - Columnas: `Id` (`uuid` PK), `TenantId` (`uuid`, solo en `tenant`), `OwnerUserId` (`uuid`), `Key` (`uuid`), `Kind` (`varchar(80)`), `Route` (`varchar(300)`), `BodyHash` (`varchar(64)`), `TargetId` (`uuid`), `CreatedAtUtc` (`timestamptz`).
   - Índices: único `(TenantId, OwnerUserId, Key)` en `tenant` y `(OwnerUserId, Key)` en `platform`; índice por `(TenantId, Kind, TargetId)` / `(Kind, TargetId)` y por `CreatedAtUtc` para la limpieza de `IdempotencyCleanupJob`.
   - Datos personales: `OwnerUserId` es `Guid` técnico; ante la baja definitiva de la cuenta, el participante del núcleo purga sus vínculos técnicos igual que `platform.IdempotencyKeys`, inscrito en `PersonalDataPurgeTests`.
2. **Funciones `SECURITY DEFINER` de descubrimiento de vencimientos (`KAN-456`):** funciones de lectura mínima creadas por `mt_owner` con `EXECUTE` otorgado a `mt_app` (siguiendo el modelo exacto de `platform.purge_outbox_messages` y `tenant.count_form_work_leases`, con `search_path` fijo) que devuelven únicamente `SETOF uuid` (`DISTINCT "TenantId"`) donde existen filas vencidas para `AssistantRetentionJob`, `InvitationExpiryJob`, `WhatsAppFlowSessionCleanupJob`, `InvitationRetentionJob` y `WhatsAppMessageRetentionJob`, más índices parciales/de apoyo si el `EXPLAIN` de alguna tabla no cubre la columna de vencimiento.

## Pasos ✓

### Back

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| K1 | Limpiar `501` residuales en conversaciones de WhatsApp y regenerar `openapi.json` | `P/Modules/WhatsApp/Controllers/OrganizationWhatsAppConversationsControllerBase.cs`, `P/Modules/WhatsApp/WhatsAppAttentionContractContributor.Forms.cs`, `docs/contracts/openapi.json` | `KAN-450` / `RolesController.cs` | `OpenApiTests`, `RouteIsolationMatrixTests` |
| B1 | Clientes HTTP externos unificados y fix 500 de Polly en DNS (`KAN-458`) | `I/Http/ExternalHttpClientExtensions.cs`, `I/Http/ExternalHttpFailureClassifier.cs`; migra `ServiceDefaults/Extensions.cs`, `I/DependencyInjection.cs`, `I/Identity/CloudflareDnsTxtLookup.cs`, `I/Modules/WhatsApp/WhatsAppInfrastructureModule.cs` y `I/Modules/Assistant/AssistantModule.cs` | `AssistantModule.cs:58-66` y `WhatsAppInfrastructureModule.cs:107-129` | `CloudflareDnsTxtLookupTests` (con `TimeoutRejectedException` y `BrokenCircuitException` → `DnsUnavailable`), `ExternalHttpClientRegistrationTests` |
| B2 | Stream y monitor del turno activo del Asistente por señal con respaldo de `2 s` (`KAN-455`) | `A/Modules/Assistant/Interfaces/Integrations/IAssistantTurnNotifier.cs`, `I/Modules/Assistant/RedisAssistantTurnNotifier.cs`; actualiza `P/Modules/Assistant/AssistantStreamResult.cs`, `A/Modules/Assistant/Services/AssistantTurnService.cs`, `AssistantTurnBuilder.cs` y `I/Modules/Assistant/AssistantTurnRunner.cs` | `ResilientDistributedCache.cs` (patrón Redis con fallback 0058) | `AssistantTurnStreamSignalingTests` (entrega <200 ms, `Detener` inmediato, caída drástica de consultas SQL durante espera de 3 s y funcionamiento íntegro sin Redis) |
| B3 | Descubrimiento previo de `TenantId` con vencimientos en los cinco trabajos recurrentes (`KAN-456`) | migración de funciones `SECURITY DEFINER` de descubrimiento; actualiza `AssistantRetentionRepository.cs` / `AssistantRetentionJob.cs`, `InvitationRepository.cs` / `InvitationExpiryJob.cs` / `InvitationRetentionJob.cs`, `WhatsAppFlowSessionRepository.cs` / `WhatsAppFlowSessionCleanupJob.cs` y `WhatsAppMessageRetentionJob.cs` | `WhatsAppChannelReader.cs` (`KAN-398` B14) y `OutboxRetentionRepository.cs` | test de integración con 50 organizaciones y cuentas personales B2C sin vencimientos = 0 entradas a `TenantJobRunner`; con 1 vencida = entra solo a esa |
| B4 | Motor común de idempotencia durable + `IDurableIdempotencyContributor` (`KAN-457`) | `D/Idempotency/DurableIdempotencyBinding*.cs`, `A/Interfaces/Integrations/Idempotency/IDurableIdempotencyWriter.cs` e `IDurableIdempotencyContributor.cs`, `A/Services/Idempotency/DurableIdempotencyService.cs`, configuraciones EF y migración, integración en `P/Idempotency/IdempotencyFilter.cs`, limpieza en `IdempotencyCleanupJob` y baja de cuenta | `ModuleLimitResolver.cs`, `IdempotencyFilter.cs`, `StoredFile` ([0075](../../decisions/0075-archivos-en-el-nucleo.md)) | batería completa con un contribuidor de prueba + RLS cruzado (`404`/aislamiento), rollback sin vínculo, replay `200`/`201`/`202`, `422` con otro cuerpo y permiso revocado |
| B5 | Las alarmas automáticas del arnés y fichas (`KAN-459`) | `BannedSymbols.txt`; en `ArchitectureTests/`: `PhonePropertyTests.cs`, `CustomWorkTableTests.cs`, `ScheduledJobDiscoveryArchitectureTests.cs`, `ClosedStageNo501ContractTests.cs` y `DurableIdempotencyArchitectureTests.cs`; actualiza `## Lo verifica` en `trabajos-de-fondo.md`, `idempotencia.md`, `telefonos.md`, `cuotas.md`, `contrato-http.md` y `estandares.md` | `EmailPropertyTests.cs`, `CacheArchitectureTests.cs` | cada guarda en verde + control negativo por guarda y `HarnessTests` |

### Front

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| F1 | Regenerar tipos del contrato, corregir clave idempotente en retención del Asistente y sumar alarma estática (`KAN-459`) | `src/shared/api/generated/schema.d.ts`, `src/modules/assistant/settings/PlatformAssistantRetentionPart.tsx`, `src/test/datos-y-api-guard.test.ts` y `docs/rules/datos-y-api.md` | `src/shared/api/useIdempotentMutation.ts`, `src/test/format-usage.test.ts` | `PlatformAssistantRetentionPart.test.tsx` (reintento reutiliza la misma `Idempotency-Key`), `datos-y-api-guard.test.ts` y `npm run contracts:check` |

## Acciones del asistente ✓

Ninguna: la etapa no agrega ni modifica pantallas de negocio que creen, editen o eliminen entidades ([ADR 0068](../../decisions/0068-acciones-del-asistente.md) y [ADR 0074](../../decisions/0074-ia-integral-reportes-y-mcp.md)).

## Qué verificar al arrancar ✓

| Marca | Qué hay que confirmar | Qué asume esta spec |
| --- | --- | --- |
| `KAN-398` cerrada | nombres finales de `AssistantTurnRunner`, `AssistantRetentionJob`, `InvitationExpiryJob`, `InvitationRetentionJob`, `WhatsAppFlowSessionCleanupJob`, `WhatsAppMessageRetentionJob`, `IdempotencyCleanupJob` y `BackgroundExecutionArchitectureTests` | B2, B3, B4 y B5 extienden esas clases ya migradas a Wolverine y Hangfire |
| `KAN-450` | si `KAN-450` ya entró en `main` y limpió los `501` de `BusinessFormsController` y `BusinessFormCatalogsController:144` | si `KAN-450` sigue pendiente al correr B5, `ClosedStageNo501ContractTests` limpia o coordina esas rutas junto con las de WhatsApp para que la guarda nazca con 0 excepciones en etapas cerradas |

## Decisiones tomadas

- El canal Redis de `IAssistantTurnNotifier` nunca transporta contenido de mensajes ni ids de personas: solo despierta la lectura sobre PostgreSQL, donde siguen corriendo autorización y privacidad (`ADR 0064`).
- `PlatformFactorOperations` y `AssistantDurableOperations` no se migran en esta etapa para no tocar flujos cerrados sin necesidad: quedan en lista cerrada en `DurableIdempotencyArchitectureTests`, y todo uso nuevo desde la E18 entra obligatorio por `DurableIdempotencyBindings` + `IDurableIdempotencyContributor`.
- La barrera única de subida multipart (`Api/Uploads/`, `KAN-460`) queda dentro de la B11 de la E18, la unificación de contadores por ventana (`KAN-461`) antes de la E23, y la tolerancia de dos versiones en caché/JSON/enums (`KAN-462`) en la B6 de la E10.

## Fuera de esta etapa

- `KAN-460` (extracción de `Api/Uploads/` en E18 B11), `KAN-461` (unificación de tablas de contadores antes de E23) y `KAN-462` (deserialización tolerante entre dos versiones e interruptor único de restore en E10 B6).
- Migrar los adjuntos actuales del Asistente a `StoredFiles` (`KAN-453`, después de la E18).

## Cómo se cierra ✓

Revisión en paralelo del conductor (`etapa.js`), con las suites completas de los dos repos, `MigrationSqlTests`, `RuntimeRoleTableGrantsTests` (permisos `EXECUTE` de `mt_app` sobre las funciones de descubrimiento y `FORCE RLS` sobre `tenant."DurableIdempotencyBindings"`), `HarnessTests` y `contracts:check`. Al cerrar, `docs/architecture/backend.md` y `docs/features/asistente.md` reflejan la señal del stream y la pieza durable común, y se retira el plan ejecutable.

## Requisitos previos

- `KAN-398` (migración de los 23 trabajos de fondo a Wolverine y Hangfire) con el código listo en `main`.

## Verificación operativa

Corte inicial del back `61dc6801` y del front `2204aec1`, con los ajustes de verificación en `main`.

| Paso | Resultado |
| --- | --- |
| Contrato y guardas | Build del back sin advertencias, contrato del front con 332 ejemplos y guardas dirigidas en verde. |
| Asistente y trabajos de fondo | Señal entre réplicas en menos de 200 ms, respaldo sin Redis y descubrimiento de vencidos en los cinco trabajos. |
| Idempotencia, cuotas y Redis | Idempotencia durable y RLS, cuotas por tramo, caché y respaldo en PostgreSQL, tolerancia a JSON corrupto y pérdida de lease. |
| Proveedores y agenda | Fallos HTTP con proveedores de prueba, difusión entre 30 y 35 s con el intervalo operativo de 5 s, y retiro de Flows por Wolverine con Meta simulado. |

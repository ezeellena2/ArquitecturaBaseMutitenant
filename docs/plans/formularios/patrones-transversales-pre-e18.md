# Costuras transversales previas a la E18 · Parte 1: núcleo, cuotas y Redis (spec)

**Estado:** cerrado · verificada el 2026-12-09. Parte 1 de las costuras previas a la E18. [ADR 0077](../../decisions/0077-patrones-transversales-pre-e18.md), `KAN-455` a `KAN-459`, `KAN-440` y `KAN-470`. La siguen la [Parte 2](outbox-vigencia-y-despertadores.md) y la [Parte 3](rendimiento-y-avisos-sse.md).

## Qué leer ✓

1. **Lo anterior:** la base de Wolverine y Hangfire ([ADR 0076](../../decisions/0076-mensajeria-y-trabajos-programados.md)), la migración `KAN-398` ([cierre en la ADR 0076](../../decisions/0076-mensajeria-y-trabajos-programados.md#el-código-listo-de-la-migración-kan-398)), la pieza de archivos ([ADR 0075](../../decisions/0075-archivos-en-el-nucleo.md)) y las [costuras de módulos](costuras-de-modulos.md).
2. **Decisiones:** [ADR 0077](../../decisions/0077-patrones-transversales-pre-e18.md) (con su enmienda en el [índice](../../decisions/README.md)), [0052](../../decisions/0052-cache-compartida-redis.md), [0058](../../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md), [0060](../../decisions/0060-dos-versiones-conviven.md) y [0064](../../decisions/0064-reglas-de-toda-la-ia.md).
3. **Fichas:**

| Ficha | Por qué |
| --- | --- |
| [trabajos-de-fondo](../../rules/trabajos-de-fondo.md) | descubrimiento previo obligatorio en `IScheduledJob` y disparos agendados en Wolverine (`KAN-456`, `KAN-440`) |
| [idempotencia](../../rules/idempotencia.md) y [guardado](../../rules/guardado.md) | pieza común `DurableIdempotencyBindings` + `IDurableIdempotencyContributor` escrita en la misma UoW (`KAN-457`) |
| [cache](../../rules/cache.md) y [cuotas](../../rules/cuotas.md) | cuota en dos tramos, lectura única de generaciones por pedido, `s:<slug>` existentes, `JsonException`, `OOM` y pérdida de slot (`KAN-470`) |
| [rendimiento](../../rules/rendimiento.md) y [logs](../../rules/logs.md) | variante sin logs de `OperationLog` en caminos calientes, clientes HTTP sin loggers crudos y guardas `NoSyncOverAsyncTests` / front |
| [multitenancy](../../rules/multitenancy.md), [persistencia-ef](../../rules/persistencia-ef.md), [telefonos](../../rules/telefonos.md) y [api-http](../../rules/api-http.md) | `FORCE RLS` en vínculos durables, funciones `SECURITY DEFINER`, `PhonePropertyTests` y retiro de `501` en etapas cerradas |
| [datos-y-api](../../../../ArquitecturaBaseMutitenantFront/docs/rules/datos-y-api.md) y [tests](../../rules/tests.md) | guarda estática del front, clave idempotente en retención y control negativo por test de arquitectura |

4. **Código para copiar:** `WhatsAppChannelReader.cs` y `OutboxRetentionRepository.cs` (descubrimiento previo), `ModuleLimitResolver.cs` (motor + contribuidor), `AssistantModule.cs:58-66` (transporte HTTP), `SharedCache.cs` y `RateLimitMiddleware.cs` (caché y cuotas), `EmailPropertyTests.cs` y `../ArquitecturaBaseMutitenantFront/src/test/format-usage.test.ts` (guardas).
5. **Referencia de producto:** ninguna externa; no cambia pantallas ni conducta visible.

## Qué se construye

1. **Clientes HTTP externos unificados (`KAN-458`):** `ExternalHttpClientExtensions` y `ExternalHttpFailureClassifier` en `Infrastructure/Http/` centralizan los siete `HttpClient` externos (Meta, Anthropic y Cloudflare DNS) sin loggers crudos, con `AllowAutoRedirect = false`, sin `CircuitBreaker` compartido en memoria entre organizaciones y clasificando `Polly.ExecutionRejectedException` (`DnsUnavailable` en vez de 500).
2. **Stream y monitor del Asistente por señal + camino caliente de `OperationLog` (`KAN-455`):** `IAssistantTurnNotifier` (memoria + Redis Pub/Sub sin PII, con respaldo de `2 s` sin Redis) elimina el sondeo de `100 ms`/`200 ms` a PostgreSQL, y `OperationLog` suma una variante liviana sin logs `Information` por vuelta para caminos calientes.
3. **Descubrimiento previo en los cinco recurrentes multi-tenant (`KAN-456`):** funciones `SECURITY DEFINER` que devuelven solo `SETOF uuid` (`DISTINCT "TenantId"`) con filas vencidas antes de `TenantJobRunner.RunAsync` en `AssistantRetentionJob`, `InvitationExpiryJob`, `WhatsAppFlowSessionCleanupJob`, `InvitationRetentionJob` y `WhatsAppMessageRetentionJob`.
4. **Motor común de idempotencia durable (`KAN-457`):** `DurableIdempotencyBinding` (`tenant`, `FORCE RLS`) y `PlatformDurableIdempotencyBinding` (`platform`) con `IDurableIdempotencyWriter` e `IDurableIdempotencyContributor`.
5. **Alarmas automáticas del arnés y techos congelados (`KAN-459`):** `BannedSymbols.txt`, `PhonePropertyTests`, `CustomWorkTableTests`, `ExternalHttpClientRegistrationTests`, `ScheduledJobDiscoveryArchitectureTests`, `DurableIdempotencyArchitectureTests`, `ClosedStageNo501ContractTests` y `NoSyncOverAsyncTests` (techo `<= 1` en `WhatsAppPlatformChannelState` hasta la Parte 3), más `datos-y-api-guard.test.ts` en el front (con techo `<= 7` en `refetchInterval` y `<= 1` en el bucle de `models.ts` hasta la Parte 3).
6. **Cuotas en dos tramos y endurecimiento de Redis (`KAN-470`):**
   - `RateLimitMiddleware` partido en dos tramos: antes de `TenantResolutionMiddleware` y `PublicSiteResolutionMiddleware` cobra `PublicIp`, `Ip`, `Identity` y perfiles de ruta por IP/identidad; después de `TenantResolutionMiddleware` cobra `Tenant` y perfiles por organización (así un ex-miembro recién echado no gasta la cuota de su ex-organización).
   - `RateLimitService.AdmitAsync` usa la variante sin logs de `OperationLog` y `SharedCache` reutiliza una lectura de `CacheTagVersions` por alcance de pedido HTTP (baja de 4 SQL a 1 sin caché L1 en memoria).
   - Se cachean en `SharedCache` `PlatformSettingsReader.FindBrandingAsync` (`p:branding`) y `PublicSiteReader.FindBySlugAsync` (`s:<slug>`, **solo cuando el subdominio existe**, nunca `null` para no llenar Redis con subdominios al azar), actualizando `CacheArchitectureTests`.
   - `SharedCache` / `ResilientDistributedCache` trata `JsonException` entre dos versiones como miss borrando la clave vieja (adelantado de `KAN-462`), `RedisHealthCheck` pasa a `Degraded` ante `OOM` (`noeviction`) y `IExclusiveSlots` expone señal/estado de pérdida cuando `RenewScript == 0`.
7. **Disparos puntuales de Difusiones y Flows (`KAN-440`):** al programar o reanudar una difusión se agenda en Wolverine `TriggerWhatsAppBroadcast(TenantId, BroadcastId)` a `ScheduledAtUtc`, y al publicar o retirar una versión de formulario se agenda `CheckWhatsAppFlowDeprecation(TenantId)` por puerto neutral; los barridos de Hangfire pasan a cada `5 min` y `15 min` como red de seguridad, preparando la prohibición de `* * * * *` en la Parte 2.

## Pantallas ✓

Sin pantallas ni tableros nuevos. `PlatformAssistantRetentionPart.tsx` conserva su interfaz y solo mantiene la misma `Idempotency-Key` en reintentos; los locales es/en suman el texto de `Outbox.Delivery.Expired` que consume la Parte 2.

## Contrato ✓

- **Rutas nuevas:** ninguna.
- **Limpieza de `501` obsoletos (`KAN-459`, coordinado con `KAN-450`):** `ListForms` y `SendForm` en `OrganizationWhatsAppConversationsControllerBase` y `WhatsAppAttentionContractContributor.Forms` dejan de declarar `501`. Se regeneran `docs/contracts/openapi.json` y `src/shared/api/generated/schema.d.ts`.

## Datos ✓

Migración aditiva `<fecha>_DurableIdempotencyAndRetentionDiscovery.cs`: tablas `tenant."DurableIdempotencyBindings"` (`FORCE RLS` y `prevent_tenant_change`) y `platform."PlatformDurableIdempotencyBindings"` (purgadas en baja de cuenta e `IdempotencyCleanupJob`), más las cinco funciones `SECURITY DEFINER` de descubrimiento de `TenantId` con `EXECUTE` para `mt_app` y `search_path` fijo.

## Pasos ✓

### Back

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| K1 | Quitar `501` residuales en rutas conectadas y regenerar `openapi.json` | `P/Modules/WhatsApp/Controllers/OrganizationWhatsAppConversationsControllerBase.cs`, `WhatsAppAttentionContractContributor.Forms.cs`, `docs/contracts/openapi.json` | `RolesController.cs` | `OpenApiTests`, `RouteIsolationMatrixTests` |
| B1 | Clientes HTTP externos unificados y fix 500 de Polly en DNS (`KAN-458`) | `I/Http/ExternalHttpClientExtensions.cs`, `ExternalHttpFailureClassifier.cs`, `ServiceDefaults/Extensions.cs`, `CloudflareDnsTxtLookup.cs`, `WhatsAppInfrastructureModule.cs`, `AssistantModule.cs` | `AssistantModule.cs:58-66` | `CloudflareDnsTxtLookupTests`, `ExternalHttpClientRegistrationTests` |
| B2 | Señal de turno activo del Asistente + variante sin logs de `OperationLog` (`KAN-455`) | `A/Common/Logging/OperationLog.cs`, `IAssistantTurnNotifier.cs`, `RedisAssistantTurnNotifier.cs`, `AssistantStreamResult.cs`, `AssistantTurnService.cs`, `AssistantTurnRunner.cs` | `ResilientDistributedCache.cs` | `AssistantTurnStreamSignalingTests` |
| B3 | Descubrimiento previo `SECURITY DEFINER` en los 5 recurrentes (`KAN-456`) | migración + `AssistantRetentionJob.cs`, `InvitationExpiryJob.cs`, `WhatsAppFlowSessionCleanupJob.cs`, `InvitationRetentionJob.cs`, `WhatsAppMessageRetentionJob.cs` | `WhatsAppChannelReader.cs` | test con 50 alcances vacíos = 0 entradas y 1 vencido = 1 entrada |
| B4 | Motor común `DurableIdempotencyBindings` + `IDurableIdempotencyContributor` (`KAN-457`) | `D/Idempotency/*`, `A/Interfaces/Integrations/Idempotency/*`, `DurableIdempotencyService.cs`, `P/Idempotency/IdempotencyFilter.cs`, configuraciones EF y migración | `ModuleLimitResolver.cs`, `IdempotencyFilter.cs` | `DurableIdempotencyTests`, `RlsTests`, `PersonalDataPurgeTests` |
| B5 | Guardas del arnés y techo congelado sync-over-async (`KAN-459`) | `BannedSymbols.txt`, 7 clases en `ArchitectureTests/` (incluyendo `NoSyncOverAsyncTests.cs` con techo `<= 1`) | `EmailPropertyTests.cs` | `ArchitectureTests` con controles negativos y `HarnessTests` |
| B6 | Cuotas en dos tramos, 1 lectura de generaciones por pedido y Redis resiliente (`KAN-470`) | `P/Program.cs`, `P/RateLimiting/RateLimitMiddleware.cs`, `A/Services/Platform/RateLimitService.cs`, `I/Caching/{SharedCache,ResilientDistributedCache,RedisExclusiveSlots,RedisHealthCheck}.cs`, `PublicSiteReader.cs`, `PlatformSettingsReader.cs`, `CacheArchitectureTests.cs` | `TenantStatusCache.cs`, `RateLimitMiddleware.cs` | `DistributedRateLimitTests` (2 tramos, ex-miembro, slug inexistente no cacheado), `DistributedCacheTests` (`JsonException`), `RedisExclusiveSlotsTests` (`RenewScript == 0`), `RedisHealthCheckTests` (`OOM`) |
| B7 | Disparos agendados de Difusiones y Flows en Wolverine (`KAN-440`) | puerto neutral + consumidores `TriggerWhatsAppBroadcast` y `CheckWhatsAppFlowDeprecation`, `WhatsAppBroadcastDispatchService.cs`, `WhatsAppFlowDeprecationService.cs`, `WhatsAppBroadcastJob.cs` (5 min), `WhatsAppFlowDeprecationJob.cs` (15 min) | `QueuedMessageDefinition.cs` | difusión a 30 s sale entre 30 y 35 s sin barrido, pausar/reanudar no duplica y `ModuleRemovalGuideTests` en verde |

### Front

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| F1 | Contratos, clave idempotente en retención, guardas estáticas y traducción `Outbox.Delivery.Expired` (`KAN-459`, `KAN-471`) | `src/shared/api/generated/schema.d.ts`, `PlatformAssistantRetentionPart.tsx`, `src/test/datos-y-api-guard.test.ts` (incluye techo `<= 7` de `refetchInterval` y `<= 1` de bucle `models.ts`), `src/locales/{es,en}/*.json` | `useIdempotentMutation.ts`, `format-usage.test.ts` | `PlatformAssistantRetentionPart.test.tsx`, `datos-y-api-guard.test.ts`, `npm run contracts:check` |

## Acciones del asistente ✓

Ninguna ([ADR 0068](../../decisions/0068-acciones-del-asistente.md) y [ADR 0074](../../decisions/0074-ia-integral-reportes-y-mcp.md)).

## Qué verificar al arrancar ✓

| Marca | Qué confirmar | Qué asume esta spec |
| --- | --- | --- |
| `KAN-398` en `main` | `ffb7f9c4` ya retiró `PeriodicWorker` y creó `BackgroundExecutionArchitectureTests` | B2, B3, B5 y B7 trabajan sobre los jobs y colas ya migrados |
| `KAN-450` | si quedan `501` en rutas conectadas de etapas cerradas | K1 los limpia para que `ClosedStageNo501ContractTests` nazca con 0 excepciones |

## Cómo se cierra ✓

Revisión en paralelo del conductor (`etapa.js`), suites enteras de ambos repos, `MigrationSqlTests`, `RuntimeRoleTableGrantsTests`, `ModuleRemovalGuideTests`, `HarnessTests` y `contracts:check`. Al cerrar habilita de inmediato la [Parte 2 (Outbox)](outbox-vigencia-y-despertadores.md).

## Verificación operativa

Corte inicial del back `61dc6801` y del front `2204aec1`, con los ajustes de verificación en `main`.

| Paso | Resultado |
| --- | --- |
| Contrato y guardas | Build del back sin advertencias, contrato del front con 332 ejemplos y guardas dirigidas en verde. |
| Asistente y trabajos de fondo | Señal entre réplicas en menos de 200 ms, respaldo sin Redis y descubrimiento de vencidos en los cinco trabajos. |
| Idempotencia, cuotas y Redis | Idempotencia durable y RLS, cuotas por tramo, caché y respaldo en PostgreSQL, tolerancia a JSON corrupto y pérdida de lease. |
| Proveedores y agenda | Fallos HTTP con proveedores de prueba, difusión entre 30 y 35 s con el intervalo operativo de 5 s, y retiro de Flows por Wolverine con Meta simulado. |

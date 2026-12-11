# Costuras transversales previas a la E18 · Parte 1: núcleo, cuotas y Redis (plan ejecutable)

**Estado:** **Verificada el 2026-12-09** · Spec: `docs/plans/formularios/patrones-transversales-pre-e18.md`. Decisiones: [ADR 0077](../decisions/0077-patrones-transversales-pre-e18.md), [ADR 0052](../decisions/0052-cache-compartida-redis.md) y [ADR 0058](../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md). En Jira: `KAN-455` a `KAN-459`, `KAN-440` y `KAN-470`. Es la **Parte 1 de 3** previas a la [E18](2026-11-08-etapa-18-fotos-y-documentos.md); le siguen [Parte 2 · Outbox](formularios/outbox-vigencia-y-despertadores.md) y [Parte 3 · Rendimiento y SSE](formularios/rendimiento-y-avisos-sse.md). Sin pantallas nuevas.

| Parte | Tareas | Estado |
| --- | --- | --- |
| Contrato | K0, K1 | Pendiente |
| Back | B1–B7 | Pendiente |
| Front | F1 | Pendiente |

## Forma de trabajo

**Modo rápido** ([etapa en paralelo](../guides/etapa-en-paralelo.md) y [ADR 0071](../decisions/0071-conductor-en-carriles.md)): primero `K0` y `K1`; después Back (`B1` a `B7`) y Front (`F1`) en paralelo; al final la revisión en paralelo, arreglos, última revisión y cierre del conductor (`etapa.js`). Clave de etapa: `2026-12-08-patrones-transversales-pre-e18` (`Tarea: 2026-12-08-patrones-transversales-pre-e18/<id>`).

- Todo en `main`, sin ramas, worktrees, stash, reset ni push (`git commit -- <rutas>`).
- TDD donde hay lógica: test dirigido rojo → verde + `dotnet build ArquitecturaBaseMultitenant.slnx` sin advertencias (en front: `npx tsc -b`, lint de lo tocado y `npm run contracts:check`).
- Con la app levantada, nadie edita `src/` del front.
- El núcleo nunca referencia `*.Modules.*` (`ModuleIsolationTests`), y cada guarda de `ArchitectureTests` lleva su control negativo.
- **Orden interno del Back:** `B1` y `B2` primero (`B2` deja lista la variante sin logs de `OperationLog` que reutiliza `B6`); `B3` y `B4` en el mismo carril de persistencia (comparten o encadenan la migración); `B6` (cuotas en dos tramos y Redis) y `B7` (`KAN-440` disparos agendados); `B5` (las guardas de `ArchitectureTests`) al final del back para encender las alarmas con todo limpio.

## Contrato

### K0 y K1 · Confirmar `HEAD` post-`KAN-398`, limpiar `501` residuales y regenerar `openapi.json`

1. **K0:** confirmar en `HEAD` (`7302d9ca` o posterior) que `PeriodicWorker` ya fue retirado (`ffb7f9c4`, `BackgroundExecutionArchitectureTests`) y revisar si queda algún `[ProducesProblem(501)]` en controllers de etapas en `HarnessStage.ClosedStages` (coordinado con `KAN-450`).
2. **K1:** quitar `[ProducesProblem(501)]` de `ListForms` y `SendForm` en `src/ArquitecturaBaseMultitenant.Api/Modules/WhatsApp/Controllers/OrganizationWhatsAppConversationsControllerBase.cs:29,49` y `ContractErrors.NotImplementedCode` en `WhatsAppAttentionContractContributor.Forms.cs:37` (y cualquier otro `501` residual en rutas ya conectadas de etapas cerradas). Regenerar `docs/contracts/openapi.json` y correr `OpenApiTests` y `RouteIsolationMatrixTests`.

**Texto para el chat del Contrato**

```text
Leé AGENTS.md, este plan (docs/plans/2026-12-08-patrones-transversales-pre-e18.md), la spec docs/plans/formularios/patrones-transversales-pre-e18.md y la ADR 0077. Hacé K0 y K1: verificá sobre HEAD los nombres que dejó KAN-398 y sacá los 501 residuales de rutas ya conectadas en etapas cerradas (OrganizationWhatsAppConversationsControllerBase, WhatsAppAttentionContractContributor.Forms y cualquier otra en HarnessStage.ClosedStages), regenerá docs/contracts/openapi.json, corré OpenApiTests, RouteIsolationMatrixTests y dotnet build sin advertencias, y commiteá con "Tarea: 2026-12-08-patrones-transversales-pre-e18/K1" -- <tus rutas>.
```

## Back

1. **B1 · Clientes HTTP externos unificados (`KAN-458`, R: efectos y aislamiento).**
   - Crear `Infrastructure/Http/ExternalHttpClientExtensions.cs` y `ExternalHttpFailureClassifier.cs`: `.RemoveAllLoggers()`, `AllowAutoRedirect = false`, `PooledConnectionLifetime = 2 min`, sin `CircuitBreaker` compartido en memoria entre organizaciones y clasificación de `Polly.ExecutionRejectedException` (`TimeoutRejectedException`, `BrokenCircuitException`).
   - Migrar `ServiceDefaults/Extensions.cs`, `CloudflareDnsTxtLookup.cs` (devolviendo `TenantDomainErrors.DnsUnavailable` en vez de 500), `WhatsAppInfrastructureModule.cs` (los 5 clientes) y `AssistantModule.cs`.
   - Tests: `CloudflareDnsTxtLookupTests` y perfiles de `ExternalHttpClientExtensions`.

2. **B2 · Señal del turno activo del Asistente y camino caliente de `OperationLog` (`KAN-455`, R: IA y aislamiento).**
   - Agregar en `Application/Common/Logging/OperationLog.cs` una variante sin logs `Information` para caminos calientes por pedido o frame (conservando medición/errores sin inundar logs; la reutiliza `B6`).
   - Crear `IAssistantTurnNotifier` y `RedisAssistantTurnNotifier` (señal local en memoria + Redis Pub/Sub `mt:assistant:turn:{turnId}` con payload fijo `"u"`/`"s"` sin PII, cayendo a `2 s` si Redis falla, `ADR 0058`).
   - Conectar `AssistantStreamResult.cs`, `AssistantTurnService.cs` y `AssistantTurnRunner.cs` manteniendo intactas autorización y privacidad sobre PostgreSQL antes de emitir tramas.
   - Tests: `AssistantTurnStreamSignalingTests` (<200 ms con señal, caída de consultas SQL y respaldo de `2 s` sin Redis).

3. **B3 · Descubrimiento previo `SECURITY DEFINER` en cinco recurrentes (`KAN-456`, R: datos y aislamiento).**
   - En migración bajo `mt_owner` con `EXECUTE` a `mt_app` y `search_path` fijo, crear funciones que devuelvan solo `SETOF uuid` (`DISTINCT "TenantId"`) con filas vencidas para `AssistantRetentionJob`, `InvitationExpiryJob`, `WhatsAppFlowSessionCleanupJob`, `InvitationRetentionJob` y `WhatsAppMessageRetentionJob`, sumando índices de apoyo donde falten.
   - Llamar `TenantJobRunner.RunAsync(tenantIds, ...)` solo sobre los alcances descubiertos.
   - Tests: integración con 50 alcances vacíos (0 entradas) y 1 con vencimiento (1 entrada), `RuntimeRoleTableGrantsTests` y `MigrationSqlTests`.

4. **B4 · Motor común de idempotencia durable (`KAN-457`, R: datos, permisos y aislamiento).**
   - Crear `DurableIdempotencyBinding` (`tenant`, `ITenantOwned`, `EnableTenantRls` con `FORCE RLS` y `prevent_tenant_change`) y `PlatformDurableIdempotencyBinding` (`platform`), más `IDurableIdempotencyWriter`, `IDurableIdempotencyContributor` y su conexión en `IdempotencyFilter`, limpieza en `IdempotencyCleanupJob` y purga en baja de cuenta (`PersonalDataPurgeTests`).
   - Tests: `DurableIdempotencyTests` (commit/rollback atómico, replay `200`/`201`/`202`, `422` por cuerpo distinto, `403`/`404` tras perder permiso y aislamiento RLS).

5. **B6 · Cuotas en dos tramos, lectura única de generaciones por pedido y endurecimiento de Redis (`KAN-470`, R: aislamiento, caché y cuotas).**
   - **Dos tramos en `Program.cs` y `RateLimitMiddleware.cs`:**
     - Tramo 1 (después de `UseOpsDashboard()`, **antes** de `TenantResolutionMiddleware` y `PublicSiteResolutionMiddleware`): cobrar `PublicIp`, `Ip`, `Identity` y perfiles `[RateLimit]` de ruta partidos por IP o identidad.
     - Tramo 2 (después de `TenantResolutionMiddleware`): cobrar `Tenant` y perfiles `[RateLimit]` partidos por organización únicamente para miembros válidos resueltos (evitando que un ex-miembro recién echado consuma la cuota de su ex-organización).
   - **Camino caliente y generaciones por pedido:** `RateLimitService.AdmitAsync` usa la variante sin logs de `OperationLog` de `B2`, y `SharedCache` agrupa/reutiliza dentro del alcance del pedido HTTP una lectura de `platform.CacheTagVersions` (bajando de 4 consultas SQL a 1 sin caché L1 de datos en memoria, respetando `cache.md`).
   - **Caché de sitio público y marca:** pasar `PlatformSettingsReader.FindBrandingAsync` (`p:branding`) y `PublicSiteReader.FindBySlugAsync` (`s:<slug>`) a `SharedCache`, **cacheando `s:<slug>` solo cuando el subdominio existe** (nunca guardar `null`, para que subdominios aleatorios no llenen Redis), actualizando `CacheKeys` y `CacheArchitectureTests`.
   - **Resiliencia de Redis:** en `SharedCache` / `ResilientDistributedCache`, tratar `JsonException` al deserializar como miss borrando la clave física y cayendo a lectura directa (adelantado de `KAN-462`); en `RedisHealthCheck`, reportar `Degraded` si se registraron rechazos `OOM` (`noeviction`) recientes; y en `IExclusiveSlots` / `RedisExclusiveSlots`, notificar pérdida de lease (token/propiedad `LeaseLost` + log `Warning` y freno de renovación) cuando `RenewScript` devuelve `0`.
   - Tests: `DistributedRateLimitTests` (tramo 1 corta antes de SQL de `PublicSiteReader`, ex-miembro no gasta `Tenant`, slug inexistente no escribe en Redis), `DistributedCacheTests` (`JsonException` cae a PostgreSQL sin 500), `RedisExclusiveSlotsTests` (`RenewScript == 0`) y `RedisHealthCheckTests` (`OOM` → `Degraded`).

6. **B7 · Disparos agendados de Difusiones y Flows en Wolverine (`KAN-440`, R: trabajos de fondo y módulos).**
   - Por puerto neutral en `Application`, agendar `TriggerWhatsAppBroadcast(TenantId, BroadcastId)` a `ScheduledAtUtc` al programar o reanudar en `WhatsAppBroadcastDispatchService`, y `CheckWhatsAppFlowDeprecation(TenantId)` al publicar o retirar una versión de formulario.
   - Pasar los barridos de respaldo en Hangfire a cada `5 min` (`WhatsAppBroadcastJob`) y cada `15 min` (`WhatsAppFlowDeprecationJob`), actualizando `quitar-whatsapp.md` / `ModuleRemovalGuideTests` si suma tipos registrados.
   - Tests: difusión programada a 30 s arranca entre 30 y 35 s sin barrido, pausar/reanudar es idempotente y `ModuleRemovalGuideTests` en verde.

7. **B5 · Alarmas del arnés y techo congelado sync-over-async (`KAN-459`, R: arquitectura).**
   - `BannedSymbols.txt`: `PeriodicTimer`, `System.Threading.Timer`, `EnableRateLimitingAttribute` y `UseRateLimiter`.
   - En `ArchitectureTests/`: `PhonePropertyTests.cs`, `CustomWorkTableTests.cs`, `ExternalHttpClientRegistrationTests.cs`, `ScheduledJobDiscoveryArchitectureTests.cs`, `DurableIdempotencyArchitectureTests.cs`, `ClosedStageNo501ContractTests.cs` y `NoSyncOverAsyncTests.cs` (prohibiendo `.Result`, `.Wait()` y `.GetAwaiter().GetResult()` en `src/` con `WhatsAppPlatformChannelState` como única excepción congelada `<= 1` hasta la Parte 3).
   - Actualizar `## Lo verifica` en `idempotencia.md`, `telefonos.md`, `contrato-http.md` y verificar `HarnessTests` en verde. *(Nota: `ScheduledJobFrequencyArchitectureTests` entra en la Parte 2 tras retirar los rescates de `* * * * *`).*

**Texto para el chat del Back**

```text
Leé AGENTS.md, este plan (docs/plans/2026-12-08-patrones-transversales-pre-e18.md), la spec docs/plans/formularios/patrones-transversales-pre-e18.md y la ADR 0077. Con K1 commiteado, programá en main sin ramas ni worktrees: B1 (ExternalHttpClientExtensions, KAN-458), B2 (IAssistantTurnNotifier + variante sin logs de OperationLog, KAN-455), B3 (funciones SECURITY DEFINER en los 5 recurrentes, KAN-456), B4 (DurableIdempotencyBindings + IDurableIdempotencyContributor, KAN-457), B6 (RateLimitMiddleware en dos tramos, 1 lectura de generaciones por pedido, s:<slug> solo existentes + p:branding, JsonException en SharedCache, OOM en RedisHealthCheck y pérdida RenewScript == 0 en IExclusiveSlots, KAN-470), B7 (disparos agendados TriggerWhatsAppBroadcast y CheckWhatsAppFlowDeprecation con crons a 5 y 15 min, KAN-440) y al final B5 (BannedSymbols + las 7 guardas de ArchitectureTests con controles negativos, KAN-459). Cada tarea termina con su test dirigido en verde, dotnet build ArquitecturaBaseMultitenant.slnx sin advertencias y su commit "Tarea: 2026-12-08-patrones-transversales-pre-e18/<id>" -- <tus rutas>.
```

## Front

1. **F1 · Contratos, clave idempotente en retención, guardas estáticas y clave `Outbox.Delivery.Expired` (`KAN-459`, preparación `KAN-471`).**
   - Correr `npm run contracts` en `../ArquitecturaBaseMutitenantFront`.
   - En `src/modules/assistant/settings/PlatformAssistantRetentionPart.tsx`, conservar la misma `Idempotency-Key` ante reintentos de red o 5xx hasta éxito, 4xx definitivo o cambio del valor.
   - Agregar en los archivos de traducción `es` y `en` el mensaje para `Outbox.Delivery.Expired` («Venció antes de poder enviarse.» / «Expired before it could be sent.») donde se mapean los códigos de falla de entrega.
   - Crear `src/test/datos-y-api-guard.test.ts` que falle ante: `fetch(` directo fuera de `src/shared/api/`, `localStorage`/`sessionStorage` fuera de `src/shared/lib/` o `src/shared/hooks/safeStorage.ts`, `crypto.randomUUID()` fuera de `src/shared/api/`, más de las **7** apariciones congeladas de `refetchInterval`, o bucles de descarga completa de páginas fuera de la única excepción congelada `src/modules/assistant/api/models.ts` *(ambos techos bajan a `0` en la Parte 3)*.
   - Tests: `npx vitest run src/modules/assistant/settings src/test/datos-y-api-guard.test.ts`, `npx tsc -b`, lint de lo tocado y `npm run contracts:check`.

**Texto para el chat del Front**

```text
Leé AGENTS.md del front, ../ArquitecturaBaseMutitenant/docs/plans/2026-12-08-patrones-transversales-pre-e18.md y docs/rules/datos-y-api.md. Con K1 commiteado en el back, hacé F1: corré npm run contracts, corregí PlatformAssistantRetentionPart.tsx para conservar la misma Idempotency-Key en reintentos, sumá la traducción es/en de Outbox.Delivery.Expired y creá src/test/datos-y-api-guard.test.ts (prohibiendo fetch directo, storage fuera del wrapper, crypto.randomUUID fuera de shared/api y congelando el techo de refetchInterval en los 7 archivos actuales y el bucle de páginas en models.ts). Verificá con vitest focal, npx tsc -b, lint tocado y npm run contracts:check, y commiteá con "Tarea: 2026-12-08-patrones-transversales-pre-e18/F1" -- <tus rutas>.
```

## Revisión, cierre y verificación

Los corre el conductor (`etapa.js`), comprobando especialmente los dos tramos de cuotas (ex-miembro sin gastar `Tenant` y slug aleatorio sin escribir Redis), las funciones `SECURITY DEFINER` (`RuntimeRoleTableGrantsTests`), `FORCE RLS` en `DurableIdempotencyBindings` y controles negativos de las 7 guardas. Al cerrar, habilita inmediatamente la [Parte 2](formularios/outbox-vigencia-y-despertadores.md).

## Cambios al contrato

## Para decidir

Nada: decisiones cerradas con el usuario el 2026-12-08.

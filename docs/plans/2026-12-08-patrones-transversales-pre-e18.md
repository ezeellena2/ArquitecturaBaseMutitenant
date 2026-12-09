# Costuras transversales previas a la E18 · plan ejecutable

**Estado:** **Verificada el 2026-12-09** · Spec: `docs/plans/formularios/patrones-transversales-pre-e18.md`. Decisión: [ADR 0077](../decisions/0077-patrones-transversales-pre-e18.md) (pedido del usuario del 2026-12-08: va apenas cierre la migración de los 23 workers `KAN-398` y antes de programar la [E18](2026-11-08-etapa-18-fotos-y-documentos.md)). En Jira: `KAN-455` a `KAN-459` (y deja listas las costuras que consumen `KAN-460` en la E18, `KAN-461` antes de la E23 y `KAN-462` en la E10). Sin pantallas nuevas.

| Parte | Tareas | Estado |
| --- | --- | --- |
| Contrato | K0, K1 | Pendiente |
| Back | B1–B5 | Pendiente |
| Front | F1 | Pendiente |

## Forma de trabajo

**Modo rápido** ([etapa en paralelo](../guides/etapa-en-paralelo.md) y [ADR 0071](../decisions/0071-conductor-en-carriles.md)): primero el contrato (`K0`, `K1`); después el back (`B1` a `B5`) y el front (`F1`) en paralelo; al final la revisión en paralelo, los arreglos, la última revisión y el cierre del conductor (`etapa.js`, modo `cerrar`). La clave de la etapa es `2026-12-08-patrones-transversales-pre-e18`: cada commit lleva `Tarea: 2026-12-08-patrones-transversales-pre-e18/<id>`.

**Reglas de cada chat:**
- todo en `main`, sin ramas, worktrees, stash, reset ni push, con commits propios (`git commit -- <rutas>`);
- TDD donde hay lógica: test dirigido en rojo → código → test dirigido en verde + build (`dotnet build ArquitecturaBaseMultitenant.slnx` sin advertencias en el back; `npx tsc -b` y lint de lo tocado en el front); las suites enteras corren una vez, en la revisión;
- con la app levantada, nadie edita el `src/` del front;
- el núcleo nunca referencia `*.Modules.*` (`ModuleIsolationTests`);
- cada test de arquitectura nuevo incluye su control negativo verificando que detecta una violación sintética (`docs/rules/tests.md`);
- el contrato no cambia fuera de `K1` sin anotarlo en «Cambios al contrato».

**Orden interno del Back:** `B1` (clientes HTTP) y `B2` (señal del turno activo del Asistente) no tocan el `ModelSnapshot` y pueden ir primero; `B3` y `B4` comparten la migración aditiva `<fecha>_DurableIdempotencyAndRetentionDiscovery.cs` (o dos migraciones encadenadas en el mismo carril de persistencia, verificando `ModelSnapshotTests` y `MigrationSqlTests`); `B5` (las guardas de `ArchitectureTests` y fichas) va última en el back para encender las alarmas con `B1`–`B4` ya limpios. `F1` corre en el front apenas `K1` está commiteado.

## Qué se verificó al arrancar

Contra el código del 2026-12-08 (`f5d32483` en back y `dbdcaf21` en front):

| Qué | Qué se encontró | Qué cambia |
| --- | --- | --- |
| Turno activo del Asistente (`KAN-455`) | `AssistantStreamResult.cs:37-70` sondea `IAssistantTurnService.ReadAsync` cada `100 ms` (6 lecturas SQL + 2 `OperationLog` por vuelta) y `MonitorAsync` (`AssistantTurnWorker.cs:333-358`, mudado a `AssistantTurnRunner` en `KAN-398` B9) sondea cada `200 ms` (~7 lecturas SQL + 2 `OperationLog`). `trabajos-de-fondo.md:20` prohibía tocar el SSE durante `KAN-398` | B2 introduce `IAssistantTurnNotifier` (memoria + Redis Pub/Sub con respaldo de `2 s` sin Redis) y B5 actualiza `trabajos-de-fondo.md:20` |
| Barridos recurrentes (`KAN-456`) | `KAN-398` B14 puso consulta previa solo en los 3 jobs por minuto de WhatsApp. `AssistantRetentionRepository.cs:14` lee todos los `platform.Tenants` (incluidos espacios `Personal` B2C) cada 15 min; `InvitationExpiry`, `WhatsAppFlowSessionCleanup`, `InvitationRetention` y la segunda mitad de `WhatsAppMessageRetention` recorren todas las organizaciones | B3 agrega funciones `SECURITY DEFINER` que devuelven solo `uuid` de alcances con filas vencidas y B5 prohíbe `RunBusinessesAsync` / `RunActiveBusinessesAsync` directo desde `IScheduledJob` |
| Idempotencia durable (`KAN-457`) | `PlatformFactorDurableAdapters` (`identity.PlatformFactorOperations`) y `AssistantDurableAdapter` (`AssistantDurableOperations` / `PlatformAssistantDurableOperations`) arman cada uno su tabla y su par `IIdempotentRequestVerifier` / `IIdempotentReplayResolver`; E18, E20 y E25 planeaban 3 copias más | B4 crea `DurableIdempotencyBindings` (en `tenant` con `FORCE RLS` y en `platform`) + `IDurableIdempotencyWriter` + `IDurableIdempotencyContributor`, dejando en lista cerrada las 2 tablas previas |
| Clientes HTTP externos (`KAN-458`) | `ServiceDefaults/Extensions.cs:38-44` instala `AddStandardResilienceHandler` global (con `CircuitBreaker` compartido entre organizaciones, auto-redirect y loggers HTTP). `CloudflareDnsTxtLookup.cs:25-48` no atrapa `Polly.ExecutionRejectedException` (500); `WhatsAppGraphClient` (`:112-114`) no fija `AllowAutoRedirect = false` | B1 centraliza todo en `Infrastructure/Http/ExternalHttpClientExtensions` y `ExternalHttpFailureClassifier`, y B5 prohíbe `AddHttpClient` afuera |
| Reglas sin alarma (`KAN-459`) | `PlatformAssistantRetentionPart.tsx:62` llama `crypto.randomUUID()` en cada `send:`; `OrganizationWhatsAppConversationsControllerBase.cs:29,49` y `WhatsAppAttentionContractContributor.Forms.cs:37` siguen publicando `501`; faltan guardas de teléfonos, timers, `UseRateLimiter` y tablas `*Work` | K1, B5 y F1 limpian ambos desvíos y prenden las 5 guardas |

## Contrato

### K0 · Confirmar el cierre de `KAN-398` y el estado de `KAN-450`

El chat del contrato confirma contra `HEAD` antes de tocar nada:
1. Que `KAN-398` ya está cerrada en `main` y los nombres finales son `AssistantTurnRunner`, `AssistantRetentionJob`, `InvitationExpiryJob`, `InvitationRetentionJob`, `WhatsAppFlowSessionCleanupJob`, `WhatsAppMessageRetentionJob`, `IdempotencyCleanupJob` y `BackgroundExecutionArchitectureTests`. Si alguno difiere, lo anota en «Cambios al contrato».
2. Si `KAN-450` ya quitó los `[ProducesProblem(501)]` de `BusinessFormsController` y `BusinessFormCatalogsController:144`. Si `KAN-450` todavía no entró, K1 se coordina o saca también los `501` de las rutas **ya conectadas** de etapas cerradas (sin tocar rutas de etapas abiertas que realmente respondan `Pending()`), para que `ClosedStageNo501ContractTests` (B5) quede en 0 desde el primer día.

### K1 · Limpiar `501` residuales en rutas conectadas y regenerar `openapi.json`

- Quitar `[ProducesProblem(501)]` de `ListForms` y `SendForm` en `src/ArquitecturaBaseMultitenant.Api/Modules/WhatsApp/Controllers/OrganizationWhatsAppConversationsControllerBase.cs:29,49` y `ContractErrors.NotImplementedCode` en `src/ArquitecturaBaseMultitenant.Api/Modules/WhatsApp/WhatsAppAttentionContractContributor.Forms.cs:37` (ambas rutas ya delegan en `IWhatsAppFormSendService` desde la E14).
- Regenerar `docs/contracts/openapi.json` y verificar `OpenApiTests` y `RouteIsolationMatrixTests`.
- No hay rutas, cuerpos ni permisos nuevos.

**Texto para el chat del Contrato**

```text
Leé AGENTS.md, este plan (docs/plans/2026-12-08-patrones-transversales-pre-e18.md), la spec docs/plans/formularios/patrones-transversales-pre-e18.md y la ADR 0077. Primero hacé K0: confirmá en HEAD que KAN-398 ya cerró con los nombres esperados de jobs/runner y revisá si KAN-450 ya limpió los 501 de rutas conectadas de Formularios; anotá cualquier diferencia en «Cambios al contrato». Después hacé K1: sacá el 501 residual de OrganizationWhatsAppConversationsControllerBase y WhatsAppAttentionContractContributor.Forms (y de cualquier otra ruta ya conectada de una etapa en HarnessStage.ClosedStages), regenerá docs/contracts/openapi.json, corré OpenApiTests y RouteIsolationMatrixTests más dotnet build sin advertencias, commiteá con "Tarea: 2026-12-08-patrones-transversales-pre-e18/K1" -- <tus rutas> y avisá para largar Back y Front.
```

## Back

1. **B1 · Registro único de clientes HTTP externos y clasificación de fallas (`KAN-458`, R: efectos y aislamiento).**
   - Crear `src/ArquitecturaBaseMultitenant.Infrastructure/Http/ExternalHttpClientExtensions.cs` y `ExternalHttpFailureClassifier.cs` con perfiles explícitos (`ProviderApi`, `ExternalAssetNoRedirect`, `PublicLookup`):
     - siempre `.RemoveAllLoggers()` y `SocketsHttpHandler` con `AllowAutoRedirect = false` y `PooledConnectionLifetime = TimeSpan.FromMinutes(2)`;
     - resiliencia explícita por perfil (`DisableForUnsafeHttpMethods()`, `AttemptTimeout` alineado al plazo del cliente y **sin `CircuitBreaker` compartido en memoria** cuando el cliente sirve a múltiples organizaciones);
     - `ExternalHttpFailureClassifier.IsTransientOrRejected(Exception, CancellationToken)` contemplando `HttpRequestException`, `TaskCanceledException` cuando el caller no canceló y `Polly.ExecutionRejectedException` (`TimeoutRejectedException` / `BrokenCircuitException`).
   - Migrar a esa pieza: `ServiceDefaults/Extensions.cs` (dejar `ConfigureHttpClientDefaults` sin `StandardResilienceHandler` global sobre clientes externos), `Infrastructure/DependencyInjection.cs` + `Identity/CloudflareDnsTxtLookup.cs` (devolviendo `TenantDomainErrors.DnsUnavailable` ante cualquier falla clasificada por `ExternalHttpFailureClassifier`), `Modules/WhatsApp/WhatsAppInfrastructureModule.cs` (los 5 clientes, dejando `WhatsAppGraphClient` también con `AllowAutoRedirect = false`) y `Modules/Assistant/AssistantModule.cs` (`AnthropicChatClientBuilder.TransportName`).
   - Copia: `AssistantModule.cs:58-66` y `WhatsAppInfrastructureModule.cs:107-129`.
   - Tests: `CloudflareDnsTxtLookupTests` (timeout de Polly y `BrokenCircuitException` devuelven `TenantDomainErrors.DnsUnavailable` en vez de excepción 500) y tests de los perfiles de `ExternalHttpClientExtensions` (`AllowAutoRedirect == false` y ausencia de loggers HTTP).

2. **B2 · Stream SSE y monitor del turno activo del Asistente despertados por señal (`KAN-455`, R: efectos: IA; aislamiento y privacidad).**
   - Crear `IAssistantTurnNotifier` en `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Interfaces/Integrations/IAssistantTurnNotifier.cs` (`NotifyUpdatedAsync(Guid turnId, CancellationToken ct)`, `NotifyStopRequestedAsync(Guid turnId, CancellationToken ct)`, `WaitForUpdateAsync(Guid turnId, TimeSpan fallbackTimeout, CancellationToken ct)` y `WaitForStopAsync(Guid turnId, TimeSpan fallbackTimeout, CancellationToken ct)`) e implementarlo en `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/RedisAssistantTurnNotifier.cs`:
     - señal inmediata en memoria para suscriptores de la misma copia (`TaskCompletionSource` / canal efímero indexado por `TurnId`, limpiado al salir del `using`);
     - publicación y suscripción liviana en Redis Pub/Sub (`mt:assistant:turn:{turnId}`, payload fijo `"u"` o `"s"`, jamás texto, títulos ni ids de personas), atrapando `RedisException` / `TimeoutException` en silencio para caer al `fallbackTimeout` ([ADR 0058](../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md)).
   - Disparar `NotifyUpdatedAsync` después del commit cuando el escritor del turno persiste tramas nuevas o completa/falla el turno, y `NotifyStopRequestedAsync` después del commit de `StopAsync`.
   - En `AssistantStreamResult.cs`, reemplazar `Task.Delay(options.StreamPollInterval, ...)` (`100 ms`) por `WaitForUpdateAsync(admission.TurnId, options.StreamFallbackPollInterval, ct)` (`2 s` por defecto). En `AssistantTurnRunner` (`MonitorAsync`), esperar con `WaitForStopAsync` hasta el próximo control/renovación de lease (`2 s` por defecto), manteniendo intacto `LeaseHeartbeatInterval` y todas las validaciones de `AuthorizeAsync`, `privacy.CheckAsync` y `RevalidateAsync` sobre PostgreSQL antes de emitir tramas o seguir ejecutando.
   - En `AssistantTurnService`, evitar emitir líneas `OperationLog` `Information` en lecturas internas de espera cuando `Frames.Count == 0 && !Terminal` (o separar la lectura silenciosa del stream conservando el log en errores y cierre).
   - Copia: `ResilientDistributedCache.cs` (manejo de fallas de Redis) y `AssistantStreamResult.cs`.
   - Tests: `AssistantTurnStreamSignalingTests` (un turno de 3 s entrega cada fragmento en <200 ms, `Stop` corta en <200 ms, las consultas SQL durante la espera bajan un orden de magnitud respecto del sondeo de 100 ms, y con Redis desconectado el turno completa y respeta `Stop` por el respaldo de `2 s`).

3. **B3 · Descubrimiento previo de alcances con vencimientos en los cinco trabajos recurrentes (`KAN-456`, R: datos y aislamiento).**
   - En una migración aditiva (compartida con B4 o dedicada), crear bajo `mt_owner` con `EXECUTE` a `mt_app` y `search_path` fijo las funciones `SECURITY DEFINER` mínimas que devuelven únicamente `SETOF uuid` (`DISTINCT "TenantId"`, sin ningún otro dato) para:
     1. `AssistantRetentionJob`: alcances en `tenant` con conversaciones no guardadas vencidas, adjuntos sin atar vencidos o filas en `AssistantFileCleanups` (en lugar de `db.Tenants.Select(row => row.Id)` en `AssistantRetentionRepository.cs:14`);
     2. `InvitationExpiryJob`: organizaciones activas con invitaciones pendientes vencidas sin `ExpiryRecordedAtUtc`;
     3. `WhatsAppFlowSessionCleanupJob`: organizaciones con sesiones de Flow con `ProtectedOffer` no nulo ya procesadas o vencidas;
     4. `InvitationRetentionJob`: organizaciones con invitaciones cerradas anteriores al corte de retención;
     5. `WhatsAppMessageRetentionJob`: organizaciones con datos por organización vencidos para el tramo que hoy llama a `runner.RunBusinessesAsync` (`:56`).
     Si alguna de esas cinco consultas no usa índice sobre la columna de vencimiento, sumar el índice parcial correspondiente en la migración.
   - Actualizar los cinco jobs para descubrir primero `tenantIds` y llamar `TenantJobRunner.RunAsync(tenantIds, ...)` (si la lista viene vacía, 0 scopes y 0 transacciones abiertas).
   - Copia: `WhatsAppChannelReader.cs` (`KAN-398` B14), `OutboxRetentionRepository.cs` y `20261207185900_MessagingSchema.cs` (grants a `mt_app`).
   - Tests: test de integración con 50 organizaciones y espacios personales B2C sin filas vencidas verificando que ninguno de los cinco jobs entra a `TenantJobRunner`, y con 1 alcance vencido verificando que entra solo a ese y purga/registra lo esperado; `RuntimeRoleTableGrantsTests` y `MigrationSqlTests` en verde.

4. **B4 · Motor común de idempotencia durable con extensión por caso (`KAN-457`, R: datos, permisos y aislamiento).**
   - En `Domain/Idempotency/`, crear `DurableIdempotencyBindingBase`, `DurableIdempotencyBinding` (`ITenantOwned`, esquema `tenant`) y `PlatformDurableIdempotencyBinding` (esquema `platform`), con configuraciones EF (`EnableTenantRls` + trigger `prevent_tenant_change` en `tenant`, clasificación global explícita en `platform`) y migración `<fecha>_DurableIdempotencyAndRetentionDiscovery.cs` (con `Down` que se niega si existen filas).
   - En `Application/Interfaces/Integrations/Idempotency/`, definir:
     - `IDurableIdempotencyWriter` (`Bind(string kind, Guid targetId)` dentro de la `IUnitOfWork` activa, tomando `OwnerUserId`, `Key`, `Route` y `BodyHash` del `IdempotentRequestContext` validado por `IdempotencyFilter`);
     - `IDurableIdempotencyContributor` (`string Kind { get; }` y `Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)`).
   - En `Application/Services/Idempotency/` y `Api/Idempotency/`, conectar el motor común con `IdempotencyFilter`: para toda ruta con `[Idempotent(Mode = IdempotencyMode.DurableReference)]` que declare `[IdempotencyDurableKind("<kind>")]` (o use el verificador común), el núcleo:
     1. antes de reservar en `IdempotencyStore`, busca el vínculo en `DurableIdempotencyBindings` / `PlatformDurableIdempotencyBindings` por `(OwnerUserId, Key)` en el alcance actual;
     2. si existe y `Route` o `BodyHash` difieren, devuelve `422 Request.IdempotencyKeyReused`;
     3. si existe y coinciden, delega en el `IDurableIdempotencyContributor` de ese `Kind` (que verifica permiso/pertenencia actual sobre `TargetId`, devolviendo `403`/`404` si ya no corresponde o el DTO con `Idempotent-Replayed: true`);
     4. si no existe, reserva en `IdempotencyStore`, ejecuta la acción (que llama `IDurableIdempotencyWriter.Bind(kind, targetId)` en su UoW) y publica la referencia al terminar.
   - Integrar la limpieza de vínculos huérfanos/vencidos según política y la purga por `OwnerUserId` en la baja definitiva de cuenta (`PersonalDataPurgeTests`).
   - Copia: `ModuleLimitResolver.cs` (registro de contribuidores sin acoplar el núcleo a módulos), `IdempotencyFilter.cs` y `DataClassificationTests`.
   - Tests: `DurableIdempotencyTests` (commit atómico con la UoW y rollback sin vínculo; replay `201`/`202` con `Idempotent-Replayed: true`; `422` al cambiar cuerpo o ruta; `409` en vuelo; revocación de permiso antes del replay → `403`/`404`; aislamiento RLS entre dos organizaciones y entre dos usuarios de la misma organización).

5. **B5 · Alarmas automáticas del arnés y actualización de fichas (`KAN-459`, R: arquitectura).**
   - `BannedSymbols.txt`: sumar `T:System.Threading.PeriodicTimer`, `T:System.Threading.Timer`, `T:Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute` y `M:Microsoft.AspNetCore.Builder.RateLimiterApplicationBuilderExtensions.UseRateLimiter`.
   - En `tests/ArquitecturaBaseMultitenant.ArchitectureTests/`:
     - `PhonePropertyTests.cs` (copia `EmailPropertyTests.cs`: ninguna propiedad de teléfono en entidades o modelos de `Domain`/`Application` va como `string` crudo fuera de lista cerrada de bordes/serialización);
     - `CustomWorkTableTests.cs` (ninguna entidad mapeada nueva fuera de la lista cerrada histórica declara propiedades `LeaseId`, `LeaseExpiresAtUtc`, `LeaseUntilUtc`, `NextAttemptAtUtc` o `AttemptCount`);
     - `ExternalHttpClientRegistrationTests.cs` (ninguna llamada a `AddHttpClient` en `src/` fuera de `Infrastructure/Http/ExternalHttpClientExtensions.cs`);
     - `ScheduledJobDiscoveryArchitectureTests.cs` (ningún `IScheduledJob` llama a `TenantJobRunner.RunBusinessesAsync` ni `RunActiveBusinessesAsync`);
     - `DurableIdempotencyArchitectureTests.cs` (ninguna entidad fuera del núcleo de idempotencia y la lista cerrada histórica `PlatformFactorOperation` / `AssistantDurableOperationBase` declara `BodyHash` o `IdempotencyKey`);
     - `ClosedStageNo501ContractTests.cs` (ningún controller perteneciente a etapas en `HarnessStage.ClosedStages` declara `[ProducesProblem(501)]`).
   - Actualizar las fichas `docs/rules/trabajos-de-fondo.md` (líneas 10, 20 y `## Lo verifica`), `docs/rules/idempotencia.md`, `docs/rules/telefonos.md`, `docs/rules/cuotas.md`, `docs/rules/contrato-http.md` y `docs/architecture/estandares.md` (pasando las costuras nuevas a definidas con sus tests).
   - Tests: toda la suite de `ArchitectureTests` (cada guarda con su control negativo) y `HarnessTests` en verde.

**Texto para el chat del Back**

```text
Leé AGENTS.md, este plan (docs/plans/2026-12-08-patrones-transversales-pre-e18.md), la spec docs/plans/formularios/patrones-transversales-pre-e18.md, la ADR 0077 y las fichas que cita la spec. Con K1 ya commiteado, programá B1 a B5 en orden en main, sin ramas ni worktrees: B1 (ExternalHttpClientExtensions + fix de Polly en CloudflareDnsTxtLookup, KAN-458), B2 (IAssistantTurnNotifier para sacar el sondeo de 100/200 ms del turno activo del Asistente con respaldo de 2 s sin Redis, KAN-455), B3 (funciones SECURITY DEFINER de descubrimiento previo en los 5 recurrentes multi-tenant, KAN-456), B4 (pieza común DurableIdempotencyBindings + IDurableIdempotencyWriter + IDurableIdempotencyContributor, KAN-457) y B5 (las 6 guardas de BannedSymbols/ArchitectureTests y actualización de fichas, KAN-459). Cada tarea termina con su test dirigido en verde, dotnet build ArquitecturaBaseMultitenant.slnx sin advertencias y su commit propio con "Tarea: 2026-12-08-patrones-transversales-pre-e18/<id>" -- <tus rutas>. No toques el front ni cambios ajenos en el working tree.
```

## Front

1. **F1 · Tipos del contrato, clave idempotente en retención de Plataforma y alarma estática (`KAN-459`).**
   - Correr `npm run contracts` en `../ArquitecturaBaseMutitenantFront` para reflejar el `openapi.json` sin los `501` de `K1`.
   - En `src/modules/assistant/settings/PlatformAssistantRetentionPart.tsx`, reemplazar el `crypto.randomUUID()` generado dentro de `send:` por una clave conservada por intento de guardado (renovada solo tras éxito, 4xx definitivo o edición de `retentionDays`, igual que `useIdempotentMutation`), de modo que un reintento ante error de red o 5xx envíe exactamente la misma `Idempotency-Key`.
   - Crear `src/test/datos-y-api-guard.test.ts` (copiando la estructura de `src/test/format-usage.test.ts`) que recorra `src/` (excluyendo tests y `src/shared/`) y falle si aparece:
     - `fetch(` directo fuera de `src/shared/api/`;
     - `localStorage` o `sessionStorage` fuera de `src/shared/lib/`;
     - `crypto.randomUUID()` en llamadas de API/componentes fuera de `src/shared/api/useIdempotentMutation.ts` (o helper compartido de `src/shared/api/`).
   - Actualizar `## Lo verifica` en `docs/rules/datos-y-api.md` del front para nombrar `src/test/datos-y-api-guard.test.ts`.
   - Tests: `npx vitest run src/modules/assistant/settings src/test/datos-y-api-guard.test.ts`, `npx tsc -b`, lint de los archivos tocados y `npm run contracts:check`.

**Texto para el chat del Front**

```text
Leé AGENTS.md del front, ../ArquitecturaBaseMutitenant/docs/plans/2026-12-08-patrones-transversales-pre-e18.md y docs/rules/datos-y-api.md. Con K1 ya commiteado en el back, hacé F1 (KAN-459): corré npm run contracts, corregí PlatformAssistantRetentionPart.tsx para que un reintento conserve la misma Idempotency-Key en vez de llamar crypto.randomUUID() en cada envío, creá la guarda estática src/test/datos-y-api-guard.test.ts (copiando el molde de src/test/format-usage.test.ts para prohibir fetch directo, localStorage/sessionStorage fuera de shared/lib y crypto.randomUUID fuera de shared/api) y actualizá «Lo verifica» en docs/rules/datos-y-api.md. Verificá con vitest focal, npx tsc -b, lint de lo tocado y npm run contracts:check, y commiteá en main con "Tarea: 2026-12-08-patrones-transversales-pre-e18/F1" -- <tus rutas>. No toques el back ni levantes ni recargues la app si está abierta.
```

## IA, reportes y MCP de la etapa

Ninguna acción `IAssistantActionSource`, lectura `IReadCapabilitySource`, dataset de reportes ni herramienta MCP nuevos: son costuras técnicas internas ([ADR 0068](../decisions/0068-acciones-del-asistente.md) y [ADR 0074](../decisions/0074-ia-integral-reportes-y-mcp.md)).

## Revisión y cierre

Sin tareas manuales: los corre el conductor (`etapa.js`, modo `cerrar`).

- **La revisión verifica especialmente:**
  - que `IAssistantTurnNotifier` nunca publique contenido de conversación ni datos personales en Redis y que con Redis caído el stream SSE y `Stop` sigan funcionando en `<= 2 s` sin perder autorización ni privacidad;
  - que las cinco funciones `SECURITY DEFINER` tengan `search_path` fijo, devuelvan solo `uuid` y tengan `EXECUTE` para `mt_app` sin abrir privilegios extra (`RuntimeRoleTableGrantsTests`);
  - que `tenant."DurableIdempotencyBindings"` tenga filtro EF `"Tenant"`, `FORCE RLS`, trigger `prevent_tenant_change` y purga en baja de cuenta (`DataClassificationTests`, `RlsTests`, `PersonalDataPurgeTests`);
  - que todas las guardas nuevas de `ArchitectureTests` y `datos-y-api-guard.test.ts` tengan control negativo real.
- **El cierre actualiza:** `docs/architecture/backend.md` (secciones de clientes HTTP externos, señal de stream del Asistente e idempotencia durable común), `docs/features/asistente.md` (stream SSE despertado por señal con respaldo de `2 s`), la fila de la etapa en `docs/plans/2026-09-27-plan-de-desarrollo.md`, cierra la spec y retira este plan.

## Verificación de la etapa

Corre sobre una copia del corte mientras arranca la E18 (`verificar-etapa.js`). No hay pantallas nuevas ni cambios visuales, por lo que no lleva galería ni pasos nuevos de recorrido.

- **Contrato:** `npm run contracts:check` en verde, sin `501` en rutas de etapas cerradas.
- **E2E real del Asistente:** enviar una consulta en el Inicio, recibir el stream completo y probar `Detener` a mitad de un turno largo, comprobando en `pg_stat_statements` la caída de `AssistantTurnRead` / `AssistantTurnCheck`.
- **Reposo multi-tenant:** corrida de los cinco `IScheduledJob` de `B3` sobre la base poblada sin vencimientos = 0 entradas por organización/persona.

## Relación con otras etapas

- **Usa de las anteriores:** `Wolverine` y `Hangfire` ([ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md)) con los 23 workers ya migrados (`KAN-398`), `ResilientDistributedCache` ([ADR 0058](../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md)) e `IdempotencyFilter` / `IdempotencyStore`.
- **Deja para las siguientes:**
  - **Para la E18:** `ExternalHttpClientExtensions` listo para `IWhatsAppMediaClient` (B4), y `IDurableIdempotencyWriter` + `IDurableIdempotencyContributor` listos para `POST conversations/{id}/attachments` (B11, que ya no necesita columnas `IdempotencyKey`, `OwnerUserId` ni `BodyHash` en `WhatsAppChatFiles`; allí mismo entra `KAN-460` al extraer `Api/Uploads/`).
  - **Para la E20, E21 y E25:** `IDurableIdempotencyContributor` para carga web, corrección, pasar documento y audios del Asistente, y la guarda `ScheduledJobDiscoveryArchitectureTests` para `FormDocumentRetentionJob` (E25 B14).
  - **Quedan en sus etapas previstas:** `KAN-461` (unificar tablas de contadores y `IPrivacyKeyHasher`, antes de la E23) y `KAN-462` (tolerancia de dos versiones en `SharedCache`, `FormDraft` y `SecurityEventReader` + interruptor único `BackgroundExecution:Enabled`, en la B6 de la E10).

## Cambios al contrato


## Para decidir

Nada: las cinco decisiones quedaron cerradas con el usuario el 2026-12-08 en la [ADR 0077](../decisions/0077-patrones-transversales-pre-e18.md).

# Costuras transversales previas a la E18 · Parte 3: nivelación de rendimiento E12–E17 y avisos en vivo por SSE (spec)

**Estado:** cerrado · verificada el 2026-12-09. Parte 3 de las costuras previas a la [E18](18-fotos-y-documentos.md). `KAN-473` y `KAN-474`. [ADR 0078](../../decisions/0078-avisos-en-vivo-por-sse.md).

## Qué leer ✓

1. **Lo anterior:** la [Parte 1](patrones-transversales-pre-e18.md) (dejó `rendimiento.md`, `NoSyncOverAsyncTests` con techo `<= 1` y `datos-y-api-guard.test.ts` con techo `<= 7` de `refetchInterval` y `<= 1` en `models.ts`) y la [Parte 2](outbox-vigencia-y-despertadores.md).
2. **Decisiones:** [ADR 0078](../../decisions/0078-avisos-en-vivo-por-sse.md) (que manda para SSE), [0058](../../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md), [0060](../../decisions/0060-dos-versiones-conviven.md) y [0077](../../decisions/0077-patrones-transversales-pre-e18.md).
3. **Fichas:** [rendimiento](../../rules/rendimiento.md), [paginado-y-busqueda](../../rules/paginado-y-busqueda.md), [multitenancy](../../rules/multitenancy.md), [persistencia-ef](../../rules/persistencia-ef.md), [guardado](../../rules/guardado.md), [cache](../../rules/cache.md), [datos-y-api](../../../../ArquitecturaBaseMutitenantFront/docs/rules/datos-y-api.md) y [accesos-y-permisos](../../../../ArquitecturaBaseMutitenantFront/docs/rules/accesos-y-permisos.md).
4. **Código para copiar:** `Api/Modules/Assistant/AssistantStreamResult.cs` y `Infrastructure/Modules/Assistant/RedisAssistantTurnNotifier.cs` (SSE con `fetch` y Redis Pub/Sub de la Parte 1), `Infrastructure/Modules/Forms/Persistence/Readers/{FormReader,FormCatalogReader}.cs`, `Application/Modules/Forms/Services/FormRecordExportService.cs`, `Infrastructure/Modules/WhatsApp/WhatsAppPlatformChannelState.cs` y `../ArquitecturaBaseMutitenantFront/src/shared/hooks/useResourceOptions.ts`.
5. **Referencia de producto:** decisiones 3 y 4 del usuario del 2026-12-08 (adelantadas antes de la E18 para no heredar deuda en E18–E25).

## Qué se construye

1. **`FormCatalogReferences` con `FORCE RLS` y contadores de opciones sin escaneo JSON (`KAN-473`):**
   - Tabla hija `tenant."FormCatalogReferences"` (`ITenantOwned`, filtro EF `"Tenant"`, `EnableTenantRls` con `FORCE ROW LEVEL SECURITY` y trigger `prevent_tenant_change`), poblada en la migración desde los formularios existentes y mantenida en la misma `IUnitOfWork` al crear, guardar borrador, publicar versión o borrar un formulario.
   - Contadores de opciones persistidos en `tenant."FormCatalogs"` mantenidos al guardar/importar opciones.
   - `FormReader` y `FormCatalogReader` dejan de ejecutar `CROSS JOIN LATERAL jsonb_array_elements` con regex `~*` y `jsonb_each_text("FieldValuesJson")` sobre hasta 10.000 filas, resolviendo el listado y detalle de catálogos por índices compuestos.
2. **Exportación en lotes de `1.000`, retiro del último sync-over-async y guardas de planes SQL (`KAN-473`):**
   - `FormRecordExportService` sube `BatchSize` de `100` a `1.000` (~30 consultas SQL en vez de ~300 para 10.000 respuestas).
   - `IWhatsAppChannelCache` y `WhatsAppPlatformChannelState` pasan a lectura asíncrona en sus consumidores, retirando `LoadAsync(...).GetAwaiter().GetResult()` y bajando a **`0`** el techo de `NoSyncOverAsyncTests`.
   - Entran `QueryIndexPlanTests` y `ConstantQueryCountTests`.
3. **Avisos en vivo por SSE entre réplicas con respaldo sin Redis (`KAN-474`, `ADR 0078`):**
   - Endpoints `GET /api/live-notices` (`[Access(Access.Consumer, Access.Business)]`) y `GET /api/platform/live-notices` (`[Access(Access.Platform)]`), con `text/event-stream`, `Cache-Control: no-store` y latido espaciado.
   - `ILiveNoticeOutbox` publica recién después del commit de `IUnitOfWork` sobre Redis Pub/Sub particionado por alcance (`mt:live:t:{tenantId}`, `mt:live:u:{userId}`, `mt:live:p`) con **cero datos personales** (solo tema, id opaco y `companyId` opcional).
   - El servidor filtra cada evento contra `(Access, TenantId, CompanyId, permisos efectivos vivos)` y cierra el stream si la sesión, la membresía o la organización dejaron de ser válidas.
   - Cuando Redis no responde (`ADR 0058`), el servidor emite automáticamente `event: resync` cada `30 s`.
   - Emisores conectados en WhatsApp (mensajes, conversaciones, sin tomar y Mensajes personal), turnos del Asistente, publicaciones de Formularios y fuentes de la campana.
4. **Front sin bucles de páginas, con selectores diferidos y `0` `refetchInterval` (`KAN-473`, `KAN-474`):**
   - `src/modules/assistant/api/models.ts` elimina el bucle `for (let page = 1; ; page++)`, bajando su techo a **`0`** en `datos-y-api-guard.test.ts`.
   - Todos los llamados a `useResourceOptions` en diálogos o filtros plegados reciben su condición `open` (`deferredOptions.test.tsx`).
   - Cliente SSE único en `src/shared/api/` usando `fetch` con el bearer token en memoria (o cookie en Plataforma) y reconexión limpia en `useSwitchAccess` / `queryClient.clear()`.
   - Se actualiza en vivo la campana, se retiran los **7 `refetchInterval`** (`UntakenBadge`, `ChatsWorkspace`, `ConversationView`, `MessagesPage`, `useAssistantRuntime`, `assistantLifetime` y `useFormPublicationTracking`) y el techo de `refetchInterval` en `datos-y-api-guard.test.ts` queda en **`0`**.

## Pantallas ✓

Sin pantallas ni tableros nuevos: las pantallas existentes y la campana simplemente se actualizan al instante sin sondear por reloj.

## Contrato ✓

- **Rutas nuevas:** `GET /api/live-notices` (`consumer` y `business`) y `GET /api/platform/live-notices` (`platform`), documentadas en `openapi.json` (`text/event-stream`) con su cuota adecuada en `cuotas.md`.
- **Eventos:** `event: notice` lleva `{ topic, id, companyId? }` con tema `whatsapp`, `assistant`, `forms` o `notifications`. `event: resync` lleva `{}` y pide actualizar las consultas activas. El latido es un comentario SSE.

## Datos ✓

Las migraciones aditivas crean `tenant."FormCatalogReferences"` y `tenant."FormCatalogFieldReferences"` con `FORCE RLS`, índices por organización y catálogo, y protección de la columna de organización. `FormCatalogs` guarda los contadores de opciones y los IDs tipados necesarios para ordenar por estado. Las migraciones cargan los datos existentes desde los JSON y los triggers sostienen la proyección cuando escribe el binario anterior.

## Pasos ✓

### Back

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| K1 | Declarar `GET /api/live-notices` y `GET /api/platform/live-notices` y regenerar `openapi.json` (`KAN-474`) | `P/Controllers/Notifications/LiveNoticesController.cs`, `PlatformLiveNoticesController.cs`, `docs/contracts/openapi.json` | `AssistantStreamResult.cs`, `NotificationsController.cs` | `OpenApiTests`, `AccessDeclarationTests`, `RouteIsolationMatrixTests` |
| B1 | `FormCatalogReferences` (`FORCE RLS`), contadores de opciones y retiro de escaneo JSON (`KAN-473`) | `D/Forms/*`, configuraciones EF, migración con backfill, `FormService.cs`, `FormCatalogService.cs`, `FormReader.cs`, `FormCatalogReader.cs` | `RoleConfiguration.cs`, `FormCatalogConfiguration.cs` | `FormCatalogsTests`, `RlsTests`, `DataClassificationTests` |
| B2 | Lote `1.000` en exportación, `IWhatsAppChannelCache` async con techo `0` y guardas de planes SQL (`KAN-473`) | `FormRecordExportService.cs`, `IWhatsAppChannelCache.cs`, `WhatsAppPlatformChannelState.cs`, `NoSyncOverAsyncTests.cs` (techo `0`), `QueryIndexPlanTests.cs`, `ConstantQueryCountTests.cs` | `WhatsAppIndexQueryPlanTests.cs` | `QueryIndexPlanTests`, `ConstantQueryCountTests`, `NoSyncOverAsyncTests` en `0` |
| B3 | `ILiveNoticeOutbox` post-commit, Redis Pub/Sub sin PII, filtro vivo, respaldo `resync` 30 s y emisores (`KAN-474`) | `A/Interfaces/Integrations/Notifications/ILiveNoticeOutbox.cs`, `I/Caching/RedisLiveNoticeHub.cs`, `P/Notifications/LiveNoticeStreamResult.cs`, emisores en WhatsApp/Assistant/Forms/campana | `RedisAssistantTurnNotifier.cs` (Parte 1) | `LiveNoticesMultiCopyTests` (entre 2 copias, filtro por `CompanyId`/permiso revocado y `resync` sin Redis) |

### Front

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| F1 | `models.ts` sin bucle completo (techo `0`) y `open` en selectores `useResourceOptions` (`KAN-473`) | `src/shared/api/generated/schema.d.ts`, `src/modules/assistant/api/models.ts`, llamadores de `useResourceOptions.ts`, `src/test/datos-y-api-guard.test.ts` | `useResourceOptions.ts` | `deferredOptions.test.tsx`, `datos-y-api-guard.test.ts` |
| F2 | Cliente SSE `fetch`, campana en vivo y retiro de los 7 `refetchInterval` con techo `0` (`KAN-474`) | `src/shared/api/liveNotices.ts`, conexión en layouts/auth, campana y los 7 archivos con `refetchInterval`, `src/test/datos-y-api-guard.test.ts` (techo `0`) | `stream` de `modules/assistant` | `liveNotices.test.ts`, tests de WhatsApp/Asistente/Forms/campana y `datos-y-api-guard.test.ts` con techo `0` |

## Acciones del asistente ✓

Ninguna.

## Qué verificar al arrancar ✓

Confirmar que las Partes 1 y 2 ya cerraron en `main`.

## Cierre del código ✓

La revisión y las verificaciones incluyeron las suites de ambos repos, `RlsTests`, `QueryIndexPlanTests`, `ConstantQueryCountTests`, `LiveNoticesMultiCopyTests`, `NoSyncOverAsyncTests` en `0`, `datos-y-api-guard.test.ts` en `0` y `contracts:check`. Al cerrar queda listo el terreno limpio para iniciar la [E18](18-fotos-y-documentos.md).

## Verificación operativa

Corte inicial del back `61dc6801` y del front `2204aec1`, con los ajustes de verificación en `main`.

| Paso | Resultado |
| --- | --- |
| Contrato y navegador | 332 ejemplos válidos. Playwright abrió Empresa y Persona con bearer y Plataforma con cookie. En una pestaña cambió de acceso y cerró la conexión anterior, a 1440 y 390 px. |
| Dos réplicas y Redis | Avisos de chat y campana después del commit, filtro vivo por empresa y permisos, revocación, respaldo de treinta segundos y recuperación de los avisos. |
| Datos y volumen | Backfill sobre datos anteriores, convivencia de escritores y planes SQL indexados con cantidad constante de consultas para catálogos, formularios y respuestas. |

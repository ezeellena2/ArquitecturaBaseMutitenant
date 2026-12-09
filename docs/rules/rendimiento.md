# Rendimiento con volumen y tiempo real

**Regla:** toda lectura, exportación y pantalla cuesta una cantidad constante y acotada de trabajo aunque la organización tenga decenas de miles de filas o cientos de pestañas abiertas. Nada escanea JSON en listados, bloquea hilos asíncronos ni sondea por reloj en el front.

## Cómo se hace
1. **Índice para filtrar y ordenar:** toda condición `WHERE` frecuente y cada campo de `SortMap` tienen su índice compuesto con `TenantId` adelante en tablas privadas; las búsquedas de texto usan `ApplySearch` con su índice GIN trigram ([paginado-y-busqueda](paginado-y-busqueda.md)).
2. **Cantidad constante de consultas SQL por pedido:** un listado o detalle resuelve sus datos en un número fijo de consultas (`O(1)` respecto de `pageSize`), sin `N+1` ni subconsultas que abran `jsonb_array_elements` o `jsonb_each_text` sobre tablas vivas.
3. **Referencias y contadores mantenidos al escribir:** si una relación o resumen vive dentro de un documento JSON (como los catálogos referenciados por las preguntas de un formulario), se proyecta en una tabla hija indexada con `FORCE RLS` o en columnas mantenidas dentro de la misma `IUnitOfWork` al guardar, publicar o borrar (`KAN-473`, E18).
4. **Toda lectura y proceso por lotes acotados:** toda consulta lleva `ToPagedResultAsync`, `ToCursorResultAsync` o un `Take` explícito; las exportaciones y limpiezas avanzan por páginas o lotes de `1.000` filas (`KAN-473`, E18) sin traer colecciones enteras a memoria.
5. **Asíncrono de punta a punta y camino caliente liviano:** ninguna propiedad ni servicio bloquea sobre `Task`; los caminos que corren por cada pedido o evento de stream usan la variante sin logs de `OperationLog` y leen `CacheTagVersions` una sola vez por pedido HTTP. Un stream renueva esa lectura antes de autorizar cada evento o latido (`KAN-455`, `KAN-470`, E18).
6. **Front sin bucles de páginas ni precargas ocultas:** los selectores remotos pasan `open` a `useResourceOptions` para no pedir datos con el diálogo o filtro cerrado, y ningún cliente recorre todas las páginas con `for (page++)` (`KAN-473`, E18).
7. **Tiempo real por señal, nunca por reloj (`ADR 0078`):** los cambios entre pestañas y réplicas llegan por SSE (`GET /api/live-notices` y `GET /api/platform/live-notices`, con respaldo `event: resync` cada `30 s` solo sin Redis), sin `refetchInterval` en componentes (`KAN-474`, E18).

## Prohibido
- `jsonb_array_elements`, `jsonb_each_text` o regex sobre JSON de varias filas en un listado o conteo.
- `.Result`, `.Wait()` o `.GetAwaiter().GetResult()` en `src/`.
- Traer una tabla sin `Take`/paginado, o exportar de a lotes chicos que multipliquen viajes SQL.
- `for (let page = 1; ; page++)` para bajar todas las páginas en el front, o `useResourceOptions` sin condición de apertura en diálogos y filtros cerrados.
- `refetchInterval` en queries del front o `EventSource` con el token en la URL.

## Copiá de
- `Infrastructure/Persistence/Readers/RoleReader.cs` (E4) y `Infrastructure/Persistence/Readers/CompanyReader.cs` (E6).

## Lo verifica
- `SortIndexTests` (E2), `SearchIndexTests` (E2) y `GrowingCollectionContractTests` (E0)
- `NoSyncOverAsyncTests` (E18), `QueryIndexPlanTests` (E18) y `ConstantQueryCountTests` (E18)
- `datos-y-api-guard.test.ts` (E18) y `LiveNoticesMultiCopyTests` (E18)

## Detalle
[paginado-y-busqueda](paginado-y-busqueda.md) · [cache](cache.md) · [ADR 0077](../decisions/0077-patrones-transversales-pre-e18.md) · [ADR 0078](../decisions/0078-avisos-en-vivo-por-sse.md)

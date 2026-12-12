# Rendimiento con volumen y tiempo real

**Regla:** toda lectura, exportación y pantalla cuesta una cantidad constante y acotada de trabajo aunque la organización tenga decenas de miles de filas o cientos de pestañas abiertas. Nada escanea JSON en listados, bloquea hilos asíncronos ni sondea por reloj en el front. Ningún diseño deja que una espera externa, una organización o un pedido repetido frenen a los demás: se piensa con cientos de organizaciones, muchas personas a la vez y la hora pico, desde el plan.

## Cómo se hace
1. **Índice para filtrar y ordenar:** toda condición `WHERE` frecuente y cada campo de `SortMap` tienen su índice compuesto con `TenantId` adelante en tablas privadas; las búsquedas de texto usan `ApplySearch` con su índice GIN trigram ([paginado-y-busqueda](paginado-y-busqueda.md)).
2. **Cantidad constante de consultas SQL por pedido:** un listado o detalle resuelve sus datos en un número fijo de consultas (`O(1)` respecto de `pageSize`), sin `N+1` ni subconsultas que abran `jsonb_array_elements` o `jsonb_each_text` sobre tablas vivas.
3. **Referencias y contadores mantenidos al escribir:** si una relación o resumen vive dentro de un documento JSON (como los catálogos referenciados por las preguntas de un formulario), se proyecta en una tabla hija indexada con `FORCE RLS` o en columnas mantenidas dentro de la misma `IUnitOfWork` al guardar, publicar o borrar (`KAN-473`, E18).
4. **Toda lectura y proceso por lotes acotados:** toda consulta lleva `ToPagedResultAsync`, `ToCursorResultAsync` o un `Take` explícito; las exportaciones y limpiezas avanzan por páginas o lotes de `1.000` filas (`KAN-473`, E18) sin traer colecciones enteras a memoria.
5. **Asíncrono de punta a punta y camino caliente liviano:** ninguna propiedad ni servicio bloquea sobre `Task`; los caminos que corren por cada pedido o evento de stream usan la variante sin logs de `OperationLog` y leen `CacheTagVersions` una sola vez por pedido HTTP. Un stream renueva esa lectura antes de autorizar cada evento o latido (`KAN-455`, `KAN-470`, E18).
6. **Front sin bucles de páginas ni precargas ocultas:** los selectores remotos pasan `open` a `useResourceOptions` para no pedir datos con el diálogo o filtro cerrado, y ningún cliente recorre todas las páginas con `for (page++)` (`KAN-473`, E18).
7. **Tiempo real por señal, nunca por reloj (`ADR 0078`):** los cambios entre pestañas y réplicas llegan por SSE (`GET /api/live-notices` y `GET /api/platform/live-notices`, con respaldo `event: resync` cada `30 s` solo sin Redis), sin `refetchInterval` en componentes (`KAN-474`, E18).
8. **Diseño para escala, antes de programar:** el plan de la etapa (`/plan-etapa`) y el revisor «Volumen y escala» (`.agents/workflows/etapa.js`) pasan cada flujo nuevo por las preguntas de abajo, con cientos de organizaciones, el tope real de la spec y el tráfico de la hora pico. Un diseño que falla una pregunta se cambia en el plan, no en el código (caso `KAN-469`: descargas de Meta de hasta 90 s planeadas en `work`, que atiende 4 a la vez para todas las organizaciones).

### Las preguntas de escala

- **¿Qué ocupa un lugar compartido mientras espera algo que no controlamos?** Lo que espera a un proveedor (Meta, correo, IA, archivos) nunca comparte cola con lo interno: va en la cola dedicada de su módulo, con su `ExecutionTimeout` ([trabajos-de-fondo](trabajos-de-fondo.md)). Ninguna llamada a un proveedor dentro de `ExecuteInTransactionAsync`: retiene la conexión y los bloqueos mientras el proveedor responde. Se guarda la intención, y el efecto sale después del commit, por un mensaje o el outbox ([guardado](guardado.md)). Un pedido HTTP no espera a un proveedor más que su plazo corto: lo lento va a la cola y la pantalla muestra el estado. Ninguna operación lenta retiene una conexión del pool: se lee, se suelta, se llama afuera y se vuelve a abrir.
- **¿Una organización puede frenar a las demás?** Lo que una organización puede mandar en ráfaga (difusiones, importaciones, archivos, respuestas) se reparte por turnos ([ADR 0080](../decisions/0080-turno-por-organizacion-en-las-colas.md)). Un trabajo grande se parte en tramos o lotes retomables: nunca un mensaje que hace 50.000 cosas. Nada atiende de a uno para todas las organizaciones: ni un lock global, ni un worker en serie, ni una fila que todos actualizan. Las cuotas y los topes de gasto (IA, mensajes del proveedor) son por persona y por organización ([cuotas](cuotas.md)).
- **¿Qué pasa si llega 1.000 veces?** Un doble clic, un reintento o un webhook repetido no duplican el efecto ([idempotencia](idempotencia.md)), y lo que llega fuera de orden se ordena por la secuencia del proveedor. Si muchos piden a la vez un dato vencido en la caché, uno lo recalcula y los demás esperan ese resultado ([cache](cache.md)). Un cálculo caro que se repite en cada pedido se guarda al escribir (punto 3). El front no pide una vez por fila ni por tecla: espera a que la persona termine de escribir y usa una ruta que trae todo junto. Los reintentos esperan cada vez más, con un azar, tienen tope y no golpean a un proveedor caído.
- **¿Qué pasa con muchas personas a la vez?** «Verifico y después actúo» (hay cupo → reservo) se hace en un solo paso atómico: un único en la base o un `UPDATE … WHERE … RETURNING` ([concurrencia](concurrencia.md)). Una fila que todos actualizan (contador, saldo, correlativo) se reparte o se reemplaza por registros que solo se agregan y se suman después. Los bloqueos se toman siempre en el mismo orden (por id), y un lock con vencimiento se renueva o la operación no depende de él.
- **¿Qué crece con el total y no con lo que cambió?** Un trabajo recurrente procesa solo lo nuevo o lo vencido, con una consulta previa de descubrimiento (`KAN-456`), nunca todas las organizaciones ni todas las filas. Un conteo exacto sobre una tabla enorme se reemplaza por uno estimado o por «más de 1.000», y un salto profundo de página, por un cursor ([paginado-y-busqueda](paginado-y-busqueda.md)). Una tabla que solo crece (mensajes, auditoría, eventos) nace con su retención o su borrado programado. Un reporte pesado lleva `statement_timeout`, avanza por lotes y no compite con la hora pico. Una migración sobre una tabla grande no la bloquea ([migracion](../guides/migracion.md), `MigrationSqlTests`). Un archivo o una planilla se leen y se escriben por partes, sin cargarlos enteros; lo cuadrático se calcula con el tope de la spec.

## Prohibido
- `jsonb_array_elements`, `jsonb_each_text` o regex sobre JSON de varias filas en un listado o conteo.
- `.Result`, `.Wait()` o `.GetAwaiter().GetResult()` en `src/`.
- Traer una tabla sin `Take`/paginado, o exportar de a lotes chicos que multipliquen viajes SQL.
- `for (let page = 1; ; page++)` para bajar todas las páginas en el front, o `useResourceOptions` sin condición de apertura en diálogos y filtros cerrados.
- `refetchInterval` en queries del front o `EventSource` con el token en la URL.
- Un mensaje cuyo consumidor espera a un proveedor externo en la cola `work`.
- Llamar a un proveedor externo dentro de `ExecuteInTransactionAsync`.
- Verificar un cupo o un estado y escribir en un paso aparte sin una condición atómica en la base.
- Un trabajo recurrente o una lectura cuyo costo crece con el total de organizaciones o de filas, y no con lo que cambió.

## Copiá de
- `Infrastructure/Persistence/Readers/RoleReader.cs` (E4) y `Infrastructure/Persistence/Readers/CompanyReader.cs` (E6).

## Lo verifica
- `SortIndexTests` (E2), `SearchIndexTests` (E2) y `GrowingCollectionContractTests` (E0)
- `NoSyncOverAsyncTests` (E18), `QueryIndexPlanTests` (E18), `ConstantQueryCountTests` (E18) con `ConstantQueryRouteInventoryTests`, el inventario de las rutas paginadas: cada una mide sus consultas con `ConstantQueryCount` o está en su línea base, que solo baja; `ExternalWaitQueueTests` (KAN-469) y `NoExternalCallInsideTransactionTests` (KAN-469)
- `datos-y-api-guard.test.ts` (E18) y `LiveNoticesMultiCopyTests` (E18)

## Detalle
[paginado-y-busqueda](paginado-y-busqueda.md) · [cache](cache.md) · [ADR 0077](../decisions/0077-patrones-transversales-pre-e18.md) · [ADR 0078](../decisions/0078-avisos-en-vivo-por-sse.md)

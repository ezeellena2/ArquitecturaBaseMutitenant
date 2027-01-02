---
title: "Rendimiento con volumen y tiempo real"
sidebarTitle: "Rendimiento"
icon: "gauge"
---

<Info>
**Regla:** cada página o lote limita las filas que trae a memoria y evita consultas por fila. El trabajo total de una exportación crece con las filas exportadas. Cada tanda debe dejar recursos disponibles para las demás organizaciones.
</Info>

**Cómo un trabajo por reloj vacía algo grande de a tandas:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega la hora del trabajo"] --> B["Busca qué organizaciones tienen algo pendiente"]
  B --> C["Hace una tanda corta en cada una, por turnos"]
  C --> D["¿Queda algo pendiente?"]
  D -->|"Sí, y hay tiempo"| C
  D -->|"Sí, pero no hay más tiempo"| E["Queda para la próxima corrida"]
  D -->|"No"| F["Termina"]
```

## Cómo se hace
1. **Un índice para filtrar y ordenar:** cada condición `WHERE` frecuente y cada campo de un `SortMap` tienen su índice compuesto, con `TenantId` adelante en las tablas privadas; la búsqueda usa `ApplySearch` con su índice trigram ([Listados y búsqueda](/rules/paginado-y-busqueda)).
2. **Una cantidad fija de consultas por pedido,** que no crece con `pageSize`. Evitá `N+1` y subconsultas que abran `jsonb_array_elements` o `jsonb_each_text` sobre tablas vivas. Para comparar páginas usá `RequestSqlRecorder` en un host propio y separá el calentamiento y cada pedido con `Take()`. Para un lector directo, contá solo su `DbContext`.
3. **Lo que vive dentro de un JSON se proyecta al escribir:** una tabla hija indexada con `FORCE ROW LEVEL SECURITY`, o columnas de conteo. Las de catálogos (`tenant."FormCatalogReferences"`, `tenant."FormCatalogFieldReferences"` y los contadores de opciones de `FormCatalogs`) las mantienen triggers de PostgreSQL en la misma transacción, así valen también cuando escribe la versión anterior del binario.
4. **Lotes acotados:** en listados que crecen, aplicá `ToPagedResultAsync`, `ToCursorResultAsync` o `Take` en la base, antes de materializar. Las consultas por clave única y los agregados con salida acotada no requieren un `Take` artificial. Revisá igualmente su plan de ejecución. `FormRecordExportService` lee hasta 1.000 respuestas por tanda, y menos si tienen muchas preguntas o ítems.
5. **Un tiempo máximo por sentencia dentro de un pedido HTTP** (KAN-725): la conexión de la app fija `statement_timeout` en `Database:Timeouts:RequestStatementSeconds` (5 s) al abrirse durante un pedido, y la sentencia que lo pasa responde `General.QueryTimeout` (503) con un log de la ruta. Los trabajos de fondo conservan el valor del rol aunque reciban la misma conexión del pool. Una ruta que exporta o importa una planilla entera lo amplía a `LongRequestStatementSeconds` (30 s) con `[LongRunningStatements]`, y el alcance de reportes fija el suyo con `SET LOCAL statement_timeout` (`CapabilityReadOnlyScope`); un listado nunca lo amplía; `ShortQueryTimeout` (3 s) sigue como el tope más corto de dos listas.
6. **Asíncrono de punta a punta y un camino caliente liviano:** nada bloquea sobre un `Task`; lo que corre por cada pedido o evento de un stream usa `OperationLog.RunQuietAsync` y lee `CacheTagVersions` una sola vez por pedido ([Caché](/rules/cache)).
7. **El front evita pedidos ocultos.** Si el selector queda montado al cerrar el diálogo, condicioná `useResourceOptions` a la apertura y a los permisos. Si se monta al abrir o siempre está visible, puede consultar al montarse.
8. **Tiempo real por señal, nunca por reloj** ([ADR 0078](/decisions/0078-avisos-en-vivo-por-sse)): los cambios llegan por SSE (`GET /api/live-notices` y `GET /api/platform/live-notices`); sin Redis, un `event: resync` cada 30 segundos hace de respaldo.
9. **La escala se diseña antes de programar:** el plan de la etapa (`/plan-etapa`) y el revisor «Volumen y escala» de `.agents/workflows/etapa.js` pasan cada flujo nuevo por las preguntas de abajo. Un diseño que falla una se cambia en el plan, no en el código.

### Las preguntas de escala
- **¿Qué ocupa un lugar compartido mientras espera a un tercero?** Lo que espera a un proveedor (Meta, correo, IA, archivos) va en la cola de su módulo, con su `ExecutionTimeout`, nunca en `work` ([Trabajos de fondo](/rules/trabajos-de-fondo)), y nunca dentro de `ExecuteInTransactionAsync`: se guarda la intención y el efecto sale después del commit ([Guardar](/rules/guardado)).
  - Un pedido HTTP espera a un proveedor solo su plazo corto; lo lento va a la cola y la pantalla muestra el estado.
- **¿Una organización puede frenar a las demás?** Lo que llega en ráfaga se reparte por turnos ([ADR 0080](/decisions/0080-turno-por-organizacion-en-las-colas)); un trabajo grande se parte en tramos retomables.
  - Nada atiende de a uno para todas: ni un lock global, ni un worker en serie, ni una fila que todos actualizan. Los topes de gasto son por persona y por organización ([Límites de uso](/rules/cuotas)).
- **¿Qué pasa si llega 1.000 veces?** Un doble clic, un reintento o un webhook repetido no duplican el efecto ([No duplicar](/rules/idempotencia)).
  - Si muchos piden a la vez un dato vencido de la caché, uno lo recalcula y los demás esperan. El front espera a que la persona termine de escribir y no pide una vez por fila. Los reintentos esperan cada vez más, con azar y con tope.
- **¿Qué pasa con muchas personas a la vez?** «Hay cupo, entonces reservo» va en un solo paso atómico: un índice único o un `UPDATE … WHERE … RETURNING` ([Dos personas a la vez](/rules/concurrencia)).
  - Una fila que todos actualizan (contador, saldo) se reemplaza por registros que se suman después. Los bloqueos se toman siempre en el mismo orden.
- **¿Qué crece con el total y no con lo que cambió?** Un trabajo recurrente descubre primero qué organizaciones tienen algo vencido y procesa solo eso.
  - Un conteo sobre una tabla enorme se estima o dice «más de 1.000»; un salto de página profundo usa cursor. Una tabla que solo crece nace con su [ciclo de vida y retención](/rules/ciclo-de-vida) y su entidad lleva `IGrowsWithoutBound` (`Domain/Common`), la lista única de las tablas que crecen sin fin (KAN-726).
  - Una migración sobre una tabla grande no la bloquea ([Cambiar la base](/guides/migracion)); un archivo se lee y se escribe por partes.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Una consulta de un pedido HTTP que ocupa la conexión más que su tope | con muchas personas a la vez llena el pool de todas las organizaciones | `RequestStatementTimeoutTests` |
| Esperar sincrónicamente una tarea con `.Result`, `.Wait()`, `Task.WaitAll`, `Task.WaitAny` o `.GetAwaiter().GetResult()` | bloquea un hilo por pedido | el [arnés de reglas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md#reglas-del-cambio) detecta formas directas. `NoSyncOverAsyncTests` comprueba los tipos y limita las excepciones a los métodos síncronos de infraestructura declarados |
| Una ruta paginada cuyas consultas crecen con la página | `N+1` con volumen | `ConstantQueryCountTests` y su inventario `ConstantQueryRouteInventoryTests` |
| Un listado que cuenta todas las filas o salta las anteriores (`ToPagedResultAsync`) sobre una tabla `IGrowsWithoutBound` | cada página recorre millones de filas | `GrowingTablePaging`, dentro de `ConstantQueryCount`, con su línea base que solo baja |
| Un listado que lee entera una tabla `IGrowsWithoutBound`: un `Seq Scan`, un índice sin condición, o todas las filas de la organización buscando por igualdad columnas sin índice | que el índice exista no garantiza que PostgreSQL lo use | `GrowingTableIndexPlan`, dentro de `ConstantQueryCount`, sobre el plan de cada `SELECT` de la página grande, con su línea base que solo baja |
| Una lista sin paginar en el contrato | crece sin tope | `GrowingCollectionContractTests` |
| `jsonb_array_elements`, `jsonb_each_text` o regex sobre JSON de varias filas en un listado o conteo | recorre todo en cada pedido | el arnés avisa por expansiones de JSON y paginación en memoria. `FormCatalogVolumeTests` comprueba los catálogos |
| Un consumidor que espera a un proveedor en la cola `work` | frena a todas las organizaciones | `ExternalWaitQueueTests` |
| Llamar a un proveedor dentro de `ExecuteInTransactionAsync` | retiene conexión y bloqueos | `NoExternalCallInsideTransactionTests` |
| Un trabajo recurrente que recorre todas las organizaciones sin descubrir antes cuáles | su costo crece con el total | `ScheduledJobDiscoveryArchitectureTests` |
| `refetchInterval` o `for (let page = 1; ; page++)` en el front | sondeo por reloj y descargas enteras | `datos-y-api-guard.test.ts` |
| Consultar opciones con el selector oculto o enviar un token en la URL de `EventSource` | genera pedidos inútiles o expone credenciales en los logs | el arnés del front avisa al reconocer apertura y consulta incondicional. Frena parámetros de autenticación explícitos en `new EventSource`. Revisá las URL armadas en otro lugar |
| Comprobar un cupo estricto y escribir sin una reserva atómica ni exclusión que proteja ambos pasos | dos pasan a la vez | `FormWorkLeaseTests` y `WhatsAppCodeQuotaPersistenceTests` hacen competir dos pedidos por el último lugar |

## Copiá de
- `Infrastructure/Persistence/Readers/RoleReader.cs` y `Infrastructure/Persistence/Readers/CompanyReader.cs`.

## Lo verifica
- `SortIndexTests` y `GrowingCollectionContractTests`: cada orden tiene su índice y ninguna lista del contrato crece sin tope.
- `ConstantQueryCountTests` y `ConstantQueryRouteInventoryTests` exigen medir cada ruta paginada o incluirla en la línea base, que solo baja. `AssistantUsageFinanceTests` verifica que las lecturas ajenas queden fuera del conteo y que se mida el SQL de paginación del pedido.
- `GrowingTablePaging`, en cada ruta de `ConstantQueryCount`: un `count(*)` sobre una tabla `IGrowsWithoutBound`, salvo el conteo con tope (`Take(n).CountAsync()`, un `count` sobre una entrada con `LIMIT`), o un `OFFSET` con parámetro sobre ella rompe, salvo las rutas de su línea base, que solo baja. Mira solo la tabla principal del `FROM` (también dentro de una tabla derivada): no ve un conteo correlacionado sobre otra tabla ni un `OFFSET 50` literal. `GrowingTablePagingTests` prueba el detector y fija las rutas que la línea base puede tener.
- `GrowingTableIndexPlan`, en cada ruta de `ConstantQueryCount`: pide el plan de cada `SELECT` de la página grande en la misma conexión (rol de la app, organización y RLS) con `enable_seqscan = off`, y rompe si lee entera una tabla `IGrowsWithoutBound`. Como RLS siempre filtra por `TenantId`, también cuenta el recorrido de toda la organización que busca por igualdad solo columnas que ningún índice del catálogo sirve; un `EXISTS` resuelto con tabla hash cuenta su clave como esa igualdad, para que las dos variantes del planner den el mismo veredicto (KAN-852). Las rutas de su línea base, que solo baja, quedan afuera; `GrowingTableIndexPlanTests` prueba el detector con un plan real de PostgreSQL.
- `QueryIndexPlanTests`: los listados de catálogos, formularios y respuestas usan un índice con volumen y con el rol de ejecución.
- `RequestStatementTimeoutTests`: una sentencia de un pedido se corta en su tope con `General.QueryTimeout`, y un trabajo de fondo que recibe la misma conexión no hereda el tope.
- `NoSyncOverAsyncTests` y `ExternalWaitQueueTests`: nada bloquea sobre un `Task` y nada espera a un proveedor en `work`; `datos-y-api-guard.test.ts`: el front no sondea por reloj ni baja todas las páginas.
- `LiveNoticesMultiCopyTests`: un aviso confirmado cruza de copia, un rollback no publica y sin Redis llega un `resync` a los 30 segundos.

## Detalle
[Listados y búsqueda](/rules/paginado-y-busqueda) · [Caché](/rules/cache) · [ADR 0077](/decisions/0077-patrones-transversales-pre-e18) · [ADR 0078](/decisions/0078-avisos-en-vivo-por-sse)

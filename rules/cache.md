---
title: "Caché: Redis compartido con generaciones"
sidebarTitle: "Caché"
icon: "zap"
---

<Info>
**Regla:** Redis es la caché compartida de datos de la aplicación ([ADR 0052](/decisions/0052-cache-compartida-redis)). Las lecturas cacheadas pasan por `SharedCache` desde el inventario cerrado. Para datos sensibles la clave incluye las **generaciones** de sus etiquetas. Para los datos comunes enumerados abajo se invalida la clave al confirmar. El mismo commit que cambia los datos avanza esas generaciones, incluso cuando una migración debe hacerlo por SQL.
</Info>

**Cómo se lee un dato de la caché y qué pasa cuando cambia:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se pide un dato que se guarda en la caché"] --> B["¿Hay una copia que todavía sirva?"]
  B -->|"Sí"| C["Se entrega la copia"]
  B -->|"No, o Redis no responde"| D["Se lee de la base y se intenta guardar la copia"]
  E["Alguien cambia ese dato"] --> F["El mismo guardado lo marca como cambiado"]
  F -->|"Ya confirmado"| G["La copia vieja se borra o se deja de usar"]
  G -->|"Si Redis falla justo ahí"| H["Un dato común puede verse viejo hasta que vence"]
```

## Cómo se hace
1. **La entrada:** `new CacheEntry(CacheKeys.Platform("settings"), [CacheTags.PlatformConfiguration], TimeSpan.FromMinutes(5))`. La clave lógica sale de `CacheKeys` (`t:`, `s:`, `u:`, `p:`) y las etiquetas, de `CacheTags`. Las de membresías, roles, asignaciones y empresas son por organización, nunca por persona.
2. **La lectura:** `cache.GetOrLoadAsync(entry, estado, static (services, estado, ct) => …, ct)`. La carga corre en un scope propio, sin el tracker ni la transacción de quien llama. Con una clave privada (`t:`), primero se verifica que el pedido esté en esa organización.
3. **El valor es un DTO:** un record de `Application/Models`, una fila de un lector, un enum o un arreglo. Nunca una entidad, un secreto, un token, un código ni un correo o teléfono completos: `PlatformSettingsReader` deja afuera los correos de contacto, los lee de PostgreSQL y los une por versión.
4. **Al escribir, como siempre,** con la unidad de trabajo ([Guardar](/rules/guardado)): `CacheTagCollector` junta las etiquetas de lo que cambia, `CacheGenerationInterceptor` las avanza en la misma transacción y las invalida en Redis después del commit. Un rollback no avanza nada. Vale igual para seeds, workers e Identity.
5. **Una caché nueva** entra en la lista `Inventory` de `CacheArchitectureTests` y en la tabla de la ADR 0052, con su clave, su vencimiento y sus etiquetas.

- Marca de Plataforma, preferencias de organización y los cinco catálogos de referencia usan claves estables por ambiente, base y alcance. Solo la primera lectura común de una copia necesita conocer la identidad fija de la base. Una vez cargada la entrada, leerla no consulta PostgreSQL. `CacheKeys.InvalidatedBy` define las claves que `CacheTagInvalidator` elimina al confirmar una escritura. Ante una invalidación perdida o una carga concurrente que termine tarde, los valores comunes pueden durar hasta 5 minutos (marca y preferencias) o 1 hora (catálogos). El vencimiento es absoluto. La próxima lectura vuelve a cargar el dato.
- Para accesos y el resto del inventario se conservan las generaciones. En los workers, `BeginAuthorization` agrupa las lecturas de vigencia de permisos y del Asistente dentro de **una decisión**. El alcance termina antes de la siguiente autorización. Nunca se guarda el resultado de acceso para todo el turno. Si una petición HTTP vuelve a decidir después del filtro, una lectura o un bloqueo, llamá a `IRequestCacheGenerations.RefreshOnNextRead()` antes de resolver el permiso. Otra copia pudo revocarlo sin cambiar la sesión.

### Varias réplicas
- Todas las API y consumidores comparten una autoridad lógica por clave y ambiente. No repartas una misma cuota o exclusión entre Redis independientes. Probá cambio de primario si hay varios nodos, pérdida de conexión de una sola copia, recuperación y lectura tras revocar permisos en otra copia.
- Diferenciá [cuotas de pedidos](/rules/cuotas) de límites estrictos de negocio. Sin Redis, `IExclusiveSlots` puede dar un lugar local por copia. Si el límite debe sobrevivir entre copias, usá la [barrera de PostgreSQL](/rules/concurrencia), restricción o actualización atómica correspondiente. Cancelá al perder la reserva y verificá titularidad antes de confirmar el efecto.

### Cuándo cambia algo
- **Datos cambiados por SQL** (una migración de datos) se saltean el guardado: se avanza a mano la generación de sus etiquetas con `INSERT … ON CONFLICT ("Tag") DO UPDATE SET "Generation" = "Generation" + 1` sobre `platform."CacheTagVersions"`. En los tests, `CacheGenerations.AdvanceAsync`.
- **La clave física** es `arquitecturabasemt:<ambiente>:v<esquema>:<clave lógica>:g<generaciones>`. La primera generación es la identidad de la base, un número al azar que fija la migración: una base recreada nunca lee lo que otra dejó en Redis.
- **En entradas sensibles, si las generaciones cambian mientras se carga,** el valor se descarta y se vuelve a leer; con cambios continuos se entrega una lectura directa, sin llenar la caché.
- **En un pedido HTTP** las etiquetas precargadas comparten la lectura de `CacheTagVersions` hasta la próxima renovación, sin copia local de los datos. Un `JsonException` al leer un valor de otra versión se trata como ausente y se borra la clave.
- Si la lectura del módulo precargó las generaciones de permisos y después esperaste otra lectura, como la de membresía, renová las generaciones justo antes de decidir el permiso. Conservá el control de módulo y comprobá la revocación desde otra réplica con la misma sesión, período vigente y caché caliente.
- **Una entrada caliente que vence no manda a todos a la base a la vez** (KAN-679): dentro de una copia, las lecturas de la misma clave ausente esperan una sola carga, y cada entrada vence al azar hasta un 10 % antes de lo declarado (`SharedCache.ExpirationSpread`, nunca después), así las claves cargadas juntas no vencen juntas. Entre copias, como mucho una carga por copia. Lo prueban `DistributedCacheTests`.
- **Si Redis se cae o rechaza por memoria llena,** el pedido no se rompe: la lectura va a PostgreSQL y la escritura o la invalidación se pierden (`ResilientDistributedCache`). `/health` queda en Degraded, que responde 200, y la copia sigue en el tráfico ([ADR 0058](/decisions/0058-sin-redis-la-copia-sigue-en-el-trafico)).
- **Las cuotas** usan el mismo Redis con `RedisWindowQuotaCounter`, con claves de etiqueta `{rl}` que escribe directamente su script de admisión ([Límites de uso](/rules/cuotas)).
- **Las claves de Data Protection** viven en PostgreSQL, así la cookie que emite una copia vale en la otra.
- **En desarrollo,** el AppHost levanta el recurso `cache` con el parámetro `redis-password` (queda en los user-secrets del AppHost). Los tests usan un Redis compartido por la corrida (`SharedRedis`).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Acceder a `HybridCache`, `IDistributedCache` o Redis desde las capas de la aplicación fuera de `Infrastructure/Caching` | saltea los adaptadores compartidos | [arnés de reglas](/guides/reglas-del-cambio) y `CacheArchitectureTests` |
| Una caché fuera del inventario, o que guarda una entidad | nadie la invalida o se filtra un dato | `CacheArchitectureTests` |
| Una clave armada a mano con `t:`, `s:`, `u:` o `p:` fuera de `CacheKeys` (y de `AdvisoryLockKeys`, que arma las de los locks) | se pierde el alcance de la organización | `CacheArchitectureTests` |
| `IMemoryCache`, `MemoryCache`, `MemoryDistributedCache` o `AddMemoryCache` | una copia local que otra copia no invalida | `BannedSymbols.txt` (rompe el build) |
| Invalidar a mano desde el servicio | El adaptador central borra los datos comunes y protege los accesos. Al confirmar la generación con los datos, las claves anteriores dejan de usarse aunque falle la limpieza de Redis | el arnés avisa por `RemoveByTagAsync` fuera del adaptador y la revisión confirma el alcance |
| Una etiqueta por persona para datos que cambian por organización | un cambio del rol no llega a todos | `RolePermissionCacheIsolationTests` comprueba que un cambio del rol alcance a dos miembros |
| Guardar la falla de un proveedor externo (un padrón caído) | el próximo pedido no vuelve a probar | `DistributedCacheTests` prueba una carga fallida y el reintento. Distinguí una respuesta vacía válida de una falla devuelta como dato. `HelpdeskClassificationIssueReader` guarda dos minutos que Jira no respondió porque solo decide un aviso: el envío siempre vuelve a probar |
| Leer las generaciones con el contexto de quien llama | vería lo que todavía no se confirmó | `DistributedCacheTests` lee con una generación sin confirmar y cruza una carga con un commit |
| Leer de una caché nueva en el mismo despliegue que suma su etiqueta a `CacheTags.Changed`, si una tabla vieja escribe sus datos | la versión anterior guarda sin avanzarla; el avance va un despliegue antes ([ADR 0060](/decisions/0060-dos-versiones-conviven)) | `RolePermissionCacheIsolationTests` reproduce una escritura sin avance y otra lectura tras avanzarla. El orden entre versiones requiere revisar el despliegue |
| Filtrar lo que se guarda por el catálogo que conoce esta versión | la otra versión perdería lo que solo ella conoce; se guarda lo leído y cada una filtra al usarlo | `PermissionInclusionAdversarialTests` |

## Copiá de
- `Infrastructure/Caching/TenantStatusCache.cs` para una entrada con una etiqueta.
- `Infrastructure/Caching/RolePermissionCache.cs` para una clave privada y una carga con seguridad por fila.

## Lo verifica
- `HelpdeskPermissionChangeTests.Private_content_requires_read_all_after_the_final_member_read` retira solo el permiso de leer todos los pedidos durante la comprobación final de la membresía. Verifica la lista y el detalle privados con y sin revocación. El caso 2 del arnés lo ejecuta al cambiar `HelpdeskAccessGuard`. En otros guardas revisá qué esperas separan la carga de generaciones de la decisión.
- El [selector del cambio](/guides/reglas-del-cambio#seis-casos-de-réplicas-mcp-y-colas) vincula los contadores HTTP, las reservas y la autorización del Asistente con pruebas de caída, pérdida de titularidad y revocación entre copias. `WhatsAppAssistantConsentGuardTests` simula dos decisiones en una petición con el permiso vigente y con una revocación entre ambas. Falta comprobar el corte por HTTP al conectar la ruta.
- `DistributedRateLimitTests` cubre cuotas entre dos API con caída y vuelta de Redis. `RedisExclusiveSlotsTests` cubre pérdida de la reserva. La conmutación entre nodos se verifica aparte en la topología del despliegue.
- `CacheArchitectureTests`: solo `Infrastructure/Caching` toca Redis, toda lectura sale del inventario, guarda DTO y no arma claves a mano.
- `BannedSymbols.txt`: las cachés en memoria rompen el build.
- `DistributedCacheTests`: un commit se lee en la otra copia sin esperar, un rollback no avanza nada, una carga que cruza un commit no guarda lo viejo y sin Redis se responde con `/health` en Degraded.
- `CacheKeyScopeTests`: cada clave lleva su alcance.
- `NetworkFaultTests`: con Redis vivo pero 5 s tarde, el pedido responde desde PostgreSQL dentro de sus timeouts de operación.
- `PermissionInclusionAdversarialTests`: la caché de permisos conserva un código que solo conoce la versión siguiente.

## Detalle
[ADR 0052](/decisions/0052-cache-compartida-redis) · [backend.md §17](/architecture/backend-operacion#17-logging-openapi-health-rate-limiting-caché)

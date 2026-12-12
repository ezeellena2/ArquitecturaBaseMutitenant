# Caché: Redis compartido con generaciones

**Regla:** Redis es la **única** caché ([ADR 0052](../decisions/0052-cache-compartida-redis.md)). Toda lectura cacheada pasa por `SharedCache` desde una caché del inventario cerrado; la clave lleva las **generaciones** de sus etiquetas, que avanza el mismo commit que cambia los datos. Nadie invalida a mano.

## Cómo se hace
1. **La entrada:** `new CacheEntry(CacheKeys.Tenant(tenantId, "dato"), [CacheTags.Organization(tenantId), …], vencimiento)`. La clave lógica sale de `CacheKeys` (`t:`, `s:`, `u:`, `p:`) y las etiquetas, de `CacheTags`. Las de membresías, roles, asignaciones y empresas son por organización, nunca por persona.
2. **La lectura:** `cache.GetOrLoadAsync(entry, estado, static (services, estado, ct) => …, ct)`. La carga corre en un scope propio, sin el tracker ni la transacción de quien llama. Si la clave es privada (`t:`), primero se verifica que el pedido esté en esa organización.
3. **El valor:** un DTO. Puede ser un record de `Application/Models`, una fila de un reader, un enum o un arreglo, pero nunca una entidad, un secreto, un token, un código ni un correo o teléfono completos. `PlatformSettingsReader` deja afuera los correos de contacto: los lee de PostgreSQL y los une por versión.
4. **Escribir:** como siempre, con la unidad de trabajo ([guardado](guardado.md)). `CacheTagCollector` junta las etiquetas de lo que cambia; `CacheGenerationInterceptor` las avanza en la misma transacción, antes del commit, y las invalida en Redis después. Un rollback no avanza ni invalida nada. Sirve igual para seeds, workers e Identity.
5. **Cambiar datos por SQL** (una migración de datos, por ejemplo) se saltea el guardado: hay que avanzar a mano la generación de sus etiquetas, `INSERT … ON CONFLICT ("Tag") DO UPDATE SET "Generation" = "Generation" + 1` sobre `platform."CacheTagVersions"`. En los tests, `CacheGenerations.AdvanceAsync`.
- La clave física es `arquitecturabasemt:<ambiente>:v<esquema>:<clave lógica>:g<generaciones>`. Las generaciones empiezan por la identidad de la base, un número al azar que fija la migración, así una base nueva o recreada nunca lee lo que otra dejó en Redis.
- Si las generaciones cambian mientras se carga, el valor se descarta y se vuelve a leer; con cambios continuos se entrega una lectura directa, sin llenar la caché. En un pedido HTTP, las etiquetas consultadas comparten una lectura de `CacheTagVersions` por pedido sin caché L1 de datos, y un `JsonException` al deserializar entre versiones se trata como miss borrando la clave (`KAN-470`, E18).
- Una caída de Redis o un rechazo `OOM` (`noeviction`, `KAN-470`, E18) nunca rompe un pedido: la lectura va a PostgreSQL y la escritura o la invalidación se pierden (`ResilientDistributedCache`), sin quitar corrección. Mientras tanto, `/health` queda en Degraded, que responde 200, y la copia sigue en el tráfico ([ADR 0058](../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md)); `/alive` no lo incluye. En `IExclusiveSlots`, si `RenewScript` devuelve `0` avisa pérdida de reserva (`KAN-470`, E18).
- Varias réplicas comparten Redis y también las claves de Data Protection, que viven en PostgreSQL: la cookie que emite una vale en la otra.
- `RedisWindowQuotaCounter` hace las admisiones atómicas de cuotas HTTP y del ritmo de las difusiones en el mismo Redis. Sus claves tienen la etiqueta `{rl}` y se escriben directamente con el script de admisión ([cuotas](cuotas.md)).
- En desarrollo, el AppHost levanta el recurso `cache` con el parámetro `redis-password` (se genera una vez y queda en los user-secrets del AppHost) y un volumen propio. El recorrido aislado usa un Redis efímero, y los tests, uno compartido por la corrida (`SharedRedis`).

| Dato | Clave lógica | TTL | Etiquetas |
|---|---|---|---|
| Estado de organización | `t:…:status` | 60 s | organización |
| Estado de cuenta | `u:…:status` | 60 s | cuenta |
| Membresía y clase de acceso | `t:…:member:<persona>:<clase>:status` | 60 s | organización, cuenta, membresías |
| Permisos de los roles de organización de una persona | `t:…:permissions:<persona>:organization` | 60 s | organización, cuenta, membresías, roles, asignaciones |
| Permisos de los roles de empresa de una persona | `t:…:permissions:<persona>:companies` | 60 s | las anteriores y empresas |
| Módulos y vencimientos | `t:…:features` | 5 min | módulos |
| Preferencias de organización | `t:…:settings` | 5 min | preferencias |
| Configuración no sensible y marca de Plataforma | `p:settings`, `p:branding` (E18) | 5 min | configuración de Plataforma |
| Sitio público existente por subdominio (nunca `null`) | `s:<slug>` (E18) | 5 min | organización, sitio público |
| Catálogos de referencia | `p:ref:<catálogo>` | 1 h | referencias |
| Versiones de documentos legales | `p:legal:versions` | 5 min | documentos legales |
| Aceptaciones legales de una persona | `u:…:legal:acceptances` | 5 min | aceptaciones legales de la cuenta |

## Prohibido
- Usar `HybridCache`, `IDistributedCache` o Redis fuera de `Infrastructure/Caching`.
- Una caché nueva fuera del inventario: se agrega a la ADR, a esta ficha y a `CacheArchitectureTests`.
- Invalidar a mano después del commit, o una copia local en memoria (L1).
- Una etiqueta por persona para datos que cambian por organización.
- Cachear entidades, datos personales o una clave privada leída desde otra organización.
- Guardar la falla de un proveedor externo: si la carga puede devolver la falla de un tercero (un padrón caído, por ejemplo), ese resultado no se guarda y el próximo pedido vuelve a probar.
- Leer las generaciones con el contexto de quien llama: vería lo que todavía no se confirmó.
- Leer de una caché nueva en el mismo despliegue que suma a `CacheTags.Changed` la etiqueta que la invalida, si sus datos los escribe una tabla que ya existía: la versión con la que convive guarda sin avanzarla, y la nueva sirve lo viejo hasta que la entrada vence (KAN-288). El avance va un despliegue antes que la lectura cacheada ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)).
- Filtrar lo que se guarda en una entrada por el catálogo que conoce esta versión: en cada despliegue la comparte la versión con la que convive ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)), que perdería lo que solo ella conoce hasta que la entrada venza. Se guarda lo leído y cada versión filtra al usarlo, como `RolePermissionCache` y `PermissionService` con los permisos.

## Copiá de
- `Infrastructure/Caching/TenantStatusCache.cs` para una entrada con una etiqueta (E9).
- `Infrastructure/Caching/RolePermissionCache.cs` para una clave privada y una carga con RLS (E9).

## Lo verifica
- `CacheArchitectureTests` (E9); desde la E12, también una clave armada a mano: un literal o una constante que empieza con `t:`, `s:`, `u:` o `p:` fuera de `CacheKeys` y de `AdvisoryLockKeys`, que arma las de los locks con los mismos alcances ([multitenancy](multitenancy.md))
- `BannedSymbols.txt` (E12): `IMemoryCache`, `MemoryCache`, sus extensiones, `MemoryDistributedCache` y `AddMemoryCache` rompen el build (RS0030)
- `DistributedCacheTests` (E9)
- `PermissionProjectionTests` (E9)
- `CacheKeyScopeTests` (E2)
- `PermissionInclusionAdversarialTests` (E12): la caché de permisos conserva un código que solo conoce la versión siguiente

## Detalle
[ADR 0052](../decisions/0052-cache-compartida-redis.md) · [backend.md §17](../architecture/backend.md#17-logging-openapi-health-rate-limiting-caché)

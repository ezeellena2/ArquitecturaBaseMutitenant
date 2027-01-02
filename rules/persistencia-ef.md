---
title: "Entidades, tablas y consultas"
sidebarTitle: "Entidades y tablas"
icon: "table"
---

<Info>
**Regla:** EF Core vive en Infrastructure. El repositorio carga la entidad que se va a modificar y registra los cambios. El reader proyecta datos de consulta sin seguimiento. Cada entidad tiene su configuración.
</Info>

**Cómo se crea una tabla nueva:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Clasificás el dato y lo anotás en el inventario"] --> B["Escribís la entidad y su configuración"]
  B --> C["Generás la migración"]
  C --> D["Le sumás los permisos y, si no es global, la seguridad por fila"]
  D --> E["Revisás el SQL generado"]
  E --> F["Decís cómo se limpia o por qué se conserva"]
```

## Cómo se hace
- **Ubicación.** Sumá cada tabla nueva al [inventario](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-almacenamiento-hibrido/inventario.md#tablas) con el motivo y la base donde va a vivir: `central`, `operativa`, `quien confirma` o `referencia`. Lo que se confirma junto queda en una sola base, y ninguna clave foránea, consulta, función, trigger ni transacción une la central con la operativa. Si algo tiene que cruzar, sumalo a `StorageCrossings.txt` con el corte del inventario que lo va a separar, y definí cómo se recupera. Hoy se usa una sola base. Ver [ADR 0081](/decisions/0081-almacenamiento-hibrido).
- Las configuraciones aportadas por un módulo pueden declarar una FK a `ApplicationUser` únicamente si implementan `IEntityTypeConfiguration<T>`, pertenecen al namespace declarado por su contribuidor y `T` figura explícitamente como entidad global `identity`. Esto no habilita repositorios, readers ni servicios a acceder a Identity; lo comprueba `IdentityAccessTests`.
- **Entidad:**
  - hereda de `Entity` (Id Guid v7). El Guid v7 no ordena lo creado en el mismo milisegundo: el `Id` es solo el último desempate;
  - tiene constructor privado para EF, fábrica estática que valida con `ArgumentException` (un bug) y métodos que devuelven `Result` (reglas);
  - sus propiedades son `private set`.
- **Excepción de referencias globales:** las once entidades de `Domain/ReferenceData` usan las claves naturales `Code`/`Id` y las claves compuestas de traducciones y `TimeZoneCountries`, como fija [`datos-de-referencia.md` §2](/architecture/datos-de-referencia#2-las-tablas-esquema-platform-globales-sin-rls). No heredan de `Entity` ni reciben Guid artificial; viven en `platform` sin RLS.
- **Configuración:**
  - `internal sealed class XConfiguration : IEntityTypeConfiguration<X>` en `Configurations/<Esquema>/`;
  - enums como texto (`HasConversion<string>().HasMaxLength(TextLimits.X)`) y `decimal` con `HasPrecision`. Un valor nuevo de un enum guardado se lee un despliegue antes de escribirse, porque la versión vieja lanzaría al leerlo ([migración](/guides/migracion#convivencia-de-versiones));
  - esquema según la clase de dato.
  - un módulo aporta sus configuraciones mediante `Infrastructure.Persistence.IPersistenceModelContributor`, con su namespace de configuración y un diccionario **explícito** tipo → esquema global. No se exime un namespace completo de clasificación. El núcleo aplica sus configuraciones y cada contribuidor aplica exclusivamente las suyas, exactamente una vez.
  - runtime registra el contribuidor desde el módulo; DesignTime, bootstrap y fábricas sin DI lo descubren neutralmente con `PersistenceModelContributors.Discover()`, sin opciones, secretos ni red. `new ApplicationDbContext(..., modelContributors: [])` construye el núcleo sin módulos; la clave de caché EF distingue ambos conjuntos. Apagar un canal no quita tablas.
- **Nombres** (la 0008 de ArquitecturaBase):
  - en los repositorios, `Get…` devuelve la entidad seguida por EF o `null`, y además hay `Add` y `Remove`, que solo cambian el contexto. `Lock…` toma un lock de Postgres ([Guardar](/rules/guardado)); él y todo método que escribe con SQL (`ExecuteUpdate`, `ExecuteSql`) llaman antes a `RequireTransaction()`, que lanza fuera del límite;
  - en los readers, `Find…` devuelve una proyección, un registro o un escalar; `List…`, una colección o página; `Exists…`, un `bool`, y `Count…`, un `int` o un registro de conteos, contado en SQL;
  - una colección nunca sale de un `Find…` ni un diccionario de un `Count…`, tampoco en un repositorio: es un `List…`, que devuelve una colección o una página (`PagedResult`, `CursorResult` o un registro con sus filas y sus totales). Un reader no tiene `Get…`: eso es del repositorio (`CountFiltersAsync`, `FindPlatformKeyAsync`). Los demás verbos (`Lock…`, `Add`, `Remove`) no se miran, y los puertos de `Interfaces/Integrations`, como `IUserDisplayNameReader`, no son persistencia. Los servicios conservan sus nombres (`GetFilterCountsAsync`).
- **Readers:** usá `AsNoTracking` y proyectá lo necesario. Por ejemplo, `IRoleReader.FindByIdAsync` devuelve una fila y `IRoleRepository.GetByIdAsync` carga la entidad para editarla.
- **Migración:** el comando de [`docs/guides/migracion.md`](/guides/migracion). Cada tabla nueva llama al helper RLS de su clase: `tenant` → `EnableTenantRls`, `public_site` → `EnablePublicRls`, `engagement` → `EnablePartiesRls` ([Aislar organizaciones](/rules/multitenancy)). Si la tabla es de `tenant`, además lleva un índice `(TenantId, campo, Id)` por cada campo de su `SortMap` ([Listados y búsqueda](/rules/paginado-y-busqueda)). Se revisa el SQL generado antes de commitear.
- **Permisos de la tabla nueva:** la base no tiene privilegios por defecto, así que la migración que crea una tabla le da su `GRANT` a `mt_app`, el rol de la Api (`SELECT, INSERT, UPDATE, DELETE`, o solo `SELECT` si la escriben funciones `SECURITY DEFINER`). Sin él, la Api responde 500 con «permission denied» (42501) en cuanto la lee. Dos excepciones (KAN-23): un catálogo global de seed (una entidad de `Domain.ReferenceData`) va sin `DELETE`, con `SELECT, INSERT, UPDATE` para el seed de arranque, y una tabla append-only (con `PreventUpdateDelete`, y `platform."SecurityEvents"`), solo con `SELECT, INSERT` ([auditoría](/rules/auditoria)).
- **Lo que EF no modela** (una clave diferida, un índice parcial con SQL propio) va en SQL dentro de la migración generada, con un comentario en la migración y en la configuración. La migración que quita el módulo lo suelta y lo recrea a mano, porque EF no lo ve ([migración](/guides/migracion), paso 7).
- **Dos versiones conviven en cada despliegue:** se agrega antes de borrar, y un CHECK nuevo sobre una tabla existente va en el despliegue siguiente ([ADR 0060](/decisions/0060-dos-versiones-conviven)).
- **Orden alfabético en español (collation):** la base se crea con collation **ICU `es-AR`**: `CREATE DATABASE … LOCALE_PROVIDER icu ICU_LOCALE 'es-AR' TEMPLATE template0`. Así "Álvarez" queda antes que "Zapata" y "Ñandú" después de "Nuñez". En Development la crea `DatabaseBootstrapExtensions`; en producción, el DBA con el mismo comando. `RuntimeRoleValidator` **aborta** el arranque si la base no es ICU `es-AR`.
- **Versión:** una entidad que se edita desde una pantalla implementa `IVersioned` ([Dos personas a la vez](/rules/concurrencia)).
- **Índice único que traduce un caso de uso:** el control previo del servicio («¿ya existe?») no alcanza ante dos pedidos simultáneos; la barrera es el índice. Su nombre va en `UniqueKeys` (`Application/Interfaces/Persistence`), la configuración lo fija con `HasDatabaseName(UniqueKeys.X)` y el servicio lo compara en `catch (UniqueConstraintViolationException e) when (e.ConstraintName == UniqueKeys.X)`, alrededor de la transacción. Un dato repetido devuelve su `Error` (`RoleErrors.AlreadyExists`, `TenantSlugErrors.Taken`); dos primeros guardados del mismo registro son una edición simultánea y lanzan `ConcurrencyConflictException` (`PlatformFeatureService`, `PublicPageService`). Nunca un nombre de índice escrito a mano en Application.
- **Clave foránea que traduce un caso de uso:** igual que el índice único. Si un pedido guarda una fila que apunta a otra mientras otro pedido la borra, la base rechaza al que guarda segundo: 23503 al guardar la fila que apunta, 23001 al borrar con `ON DELETE RESTRICT`. `UnitOfWork` traduce los dos a `ForeignKeyViolationException`; el nombre va en `ForeignKeys` (`Application/Interfaces/Persistence`), la configuración lo fija con `HasConstraintName(ForeignKeys.X)` y el servicio lo compara en `catch (ForeignKeyViolationException e) when (e.ConstraintName == ForeignKeys.X)` y devuelve el `Error` de cada lado: asignar un rol borrado es `RoleErrors.NotFound`; borrar un rol recién asignado, `RoleErrors.HasUsers`.
- **Un conversor que depende del alcance** (el contenido cifrado de un chat, [ADR 0065](/decisions/0065-contenido-del-chat-cifrado)) toma la organización de la base que está leyendo o guardando, `PersistenceOperation.Current`, que fijan cada consulta (`OperationQueryCompiler`) y cada guardado de `ApplicationDbContext`: la misma que fija `app.tenant_id`. Nunca de un estático, de la fila ni del flujo: dos bases recorridas a la vez no se mezclan (`Tenancy/WhatsAppChatContentIsolationTests`). Una consulta compilada a mano (`EF.CompileQuery`) no pasa por ahí y el conversor falla.
- **Largos:** `HasMaxLength(TextLimits.X)`, nunca un número suelto ([Nombres y textos](/rules/textos-libres)). Los correos, CUIT y teléfonos son value objects ([Correos](/rules/emails), [CUIT, CUIL y DNI](/rules/identificacion-fiscal), [Teléfonos](/rules/telefonos)).
- **Soft delete:** `ISoftDeletable` y `Remove()`. El interceptor lo convierte en una marca. Para ver lo borrado: `IgnoreQueryFilters(["SoftDelete"])`.
- `Tenant.Slug` es único globalmente. Respetá el filtro de cada índice único. En `LoginMethods` el par tipo y valor es único entre métodos verificados, en `TenantDomains` el dominio lo es mientras su estado sea distinto de `Removed` y en WhatsApp el `PhoneNumberId` mientras el canal esté en un estado distinto de `Disconnected`.

## Prohibido
- `DbContext` fuera de Infrastructure.
- `SaveChanges` en repositorios (ver [Guardar](/rules/guardado)).
- Fijar a mano los sellos de auditoría, de baja lógica o del acceso activo. En datos compartidos, `TenantStampInterceptor` sella el lado activo al crear y protege ambos lados contra cambios. La fábrica recibe la contraparte ya resuelta, como en `WhatsAppConversationLink.Create` ([Aislar organizaciones](/rules/multitenancy)).
- `ExecuteUpdate`/`ExecuteDelete` sobre entidades `IAuditable` o `ISoftDeletable`.
- SQL armado a mano con `FromSqlRaw`, `ExecuteSqlRaw` o `SqlQueryRaw`, también en los tests: se escribe la versión interpolada (`FromSql`, `ExecuteSql`), con un string interpolado que EF pasa como parámetros ([ADR 0068](/decisions/0068-acciones-del-asistente)).
- Editar una migración ya aplicada.
- Comparar `ConstraintName` con un literal en Application. El [arnés del cambio](/guides/reglas-del-cambio) frena esa comparación, el SQL crudo de EF y `Get…` en métodos asincrónicos de interfaces de lectura de persistencia. Avisa ante `EF.CompileQuery` y `EF.CompileAsyncQuery` para revisar los conversores.
- Eventos de dominio (ADR 0003).

## Copiá de
- `Infrastructure/Persistence/Configurations/Tenant/RoleConfiguration.cs`, `Repositories/RoleRepository.cs` y `Readers/RoleReader.cs`

## Lo verifica
- `EntityConfigurationTests`, `DataClassificationTests`, `DecimalPrecisionTests`, `TextLimitsTests`, `TransactionBoundaryTests`, `UniqueKeysTests`, `PersistenceNamingTests`: el prefijo y lo que devuelve cada método de `Interfaces/Persistence`
- `RuntimeRoleTableGrantsTests`: cada tabla que mapea el modelo, ya migrada, tiene su `GRANT SELECT` a `mt_app`; los catálogos (las entidades de `Domain.ReferenceData` del modelo), sin `DELETE`, y las tablas append-only (las del trigger `prevent_update_delete` y `SecurityEvents`), sin `UPDATE` ni `DELETE`
- `ModelSnapshotTests`: el modelo de EF, con el núcleo y los módulos, no tiene cambios fuera de una migración, y el snapshot es el modelo de la última. Dos migraciones generadas en paralelo se regeneran una encima de la otra
- `TableRetentionTests`: toda tabla dice qué trabajo la limpia o por qué se conserva (con datos personales, en `PersonalDataPurgeTests`; las demás, en `TableRetention.txt`); las «pendiente» solo bajan.
- `StorageLocationTests`: cada tabla tiene una ubicación en el inventario, y falla ante una dependencia nueva entre la base central y la operativa aunque hoy compartan base. Las conocidas están en `StorageCrossings.txt` y solo bajan. No ve bloqueos consultivos ni lecturas sueltas: eso se revisa a mano
- `BannedSymbols.txt`: `FromSqlRaw`, `ExecuteSqlRaw` y `SqlQueryRaw` rompen el build (RS0030), también en los tests

## Detalle
[Ciclo de vida](/rules/ciclo-de-vida) · [backend.md §9](/architecture/backend#9-persistencia)

# Migraciones de la base

Las migraciones productivas viven solo en `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations/`. Cada cambio de modelo se entrega con su migración y con el SQL revisado. Los datos globales de referencia van en `platform`; las tablas de negocio se clasifican antes de crearlas según [multitenancy](../architecture/multitenancy.md#4-tres-clases-de-datos).

## Crear una migración

1. Definí la entidad y su `IEntityTypeConfiguration` en el esquema correcto. Una entidad `ITenantOwned` usa `tenant`, una `IPublishedByBusiness` usa `public_site` y una `IConsumerBusinessShared` usa `engagement`. Las tablas globales explícitas van en `platform` o `identity`.
2. Compilá el backend. Cargá `ConnectionStrings:appdb` desde user-secrets o una variable de entorno local para que el proyecto de inicio pueda construir el contexto; `migrations add` no se conecta a la base. Usá la versión de `dotnet-ef` correspondiente a `Microsoft.EntityFrameworkCore.Design` en `Directory.Packages.props`.
3. Desde la raíz del repo, generá la migración:

   ```text
   dotnet ef migrations add <Nombre> --project src/ArquitecturaBaseMultitenant.Infrastructure --startup-project src/ArquitecturaBaseMultitenant.Api --output-dir Persistence/Migrations -- --environment Development --Logging:EventLog:LogLevel:Default None
   ```

   EF genera `<ts>_<Nombre>.cs`, `<ts>_<Nombre>.Designer.cs` y actualiza `ApplicationDbContextModelSnapshot.cs`. Los tres archivos van en el mismo commit. El argumento de EventLog evita que las advertencias de EF impidan usar la herramienta en Windows sin permisos sobre el registro de eventos.
4. Revisá `Up` y `Down`: tablas, columnas, FKs, índices, nombres y esquemas. Cada tabla nueva de `tenant`, `public_site` o `engagement` llama, después de `CreateTable`, a `migrationBuilder.EnableTenantRls`, `EnablePublicRls` o `EnablePartiesRls`, respectivamente. `AuditEntries` además llama a `PreventUpdateDelete`. Para cada campo de un `SortMap` privado, creá el índice `(TenantId, campo, Id)`; para cada columna buscable, el índice GIN trigram sobre `f_unaccent(lower(col))`. Para cualquier cambio sobre tablas ya existentes, cumplí [Migraciones sin bloqueos sobre tablas existentes](#migraciones-sin-bloqueos-sobre-tablas-existentes).

   Un `Down` que perdería datos se niega antes de cualquier DDL: `LOCK TABLE … IN ACCESS EXCLUSIVE MODE` y un `DO $$ … RAISE EXCEPTION …` si los hay, sin borrar ni transformar nada para pasar la guarda. En una tabla con RLS forzada, la guarda mira entre `NO FORCE ROW LEVEL SECURITY` y `FORCE ROW LEVEL SECURITY`, en la misma transacción: `mt_owner` corre la migración sin organización y no saltea la RLS, así que sin eso no vería ninguna fila (`InvitationWhatsAppConsent`). El SQL de toda migración va en una línea, sin `\r` (`MigrationSqlTests`). Su test va y vuelve: el Up, el Down sin datos y el Down que se niega con datos (`InvitationWhatsAppConsentMigrationTests`, `NotificationReadsMigrationTests`).
5. Revisá el SQL completo antes de commitear:

   ```text
   dotnet ef migrations script --idempotent --project src/ArquitecturaBaseMultitenant.Infrastructure --startup-project src/ArquitecturaBaseMultitenant.Api -- --environment Development --Logging:EventLog:LogLevel:Default None
   dotnet ef migrations has-pending-model-changes --project src/ArquitecturaBaseMultitenant.Infrastructure --startup-project src/ArquitecturaBaseMultitenant.Api -- --environment Development --Logging:EventLog:LogLevel:Default None
   ```

   El segundo comando debe indicar que el modelo coincide con la última migración. `MigrationsTests` comprueba lo mismo sin abrir conexión.

   El script `--idempotent` de una migración con `CONCURRENTLY` sirve para leerla, pero no se puede ejecutar: envuelve cada sentencia en un `DO $EF$`, y ahí `CONCURRENTLY` falla. Se aplica con el bundle (`OutboxRotationIndex`).
6. **Con `core.autocrlf`,** que Git para Windows trae prendido, el snapshot puede salir con `\r\n` escapado dentro de un CHECK. Volvelo a LF antes de commitear, y escribí cada CHECK en una sola línea: así no depende del fin de línea de quien genera la migración.
7. **Lo que EF no modela va en SQL dentro de la migración generada,** con un comentario en la migración y otro en la configuración de la entidad. Por ejemplo, una clave única o foránea diferida, para guardar en un solo paso dos filas nuevas que se apuntan entre sí (las de los catálogos de la E12). EF no la ve, así que la migración que quita el módulo la suelta a mano en su `Up` y la recrea, también diferida, en su `Down`, y la guía de quitar el módulo lo nombra ([modulos](../rules/modulos.md)).

## Migraciones sin bloqueos sobre tablas existentes

En producción hay varias copias de la Api atendiendo a la vez. Un DDL sobre una tabla que ya existe puede pedir un bloqueo fuerte (`ACCESS EXCLUSIVE` o `SHARE ROW EXCLUSIVE`): si una consulta o transacción abierta está leyendo esa tabla, el DDL espera detrás de ella y **enfila detrás de sí todas las lecturas y escrituras nuevas**, dejando colgadas las réplicas. Para toda migración posterior a `20261130012201` rigen tres reglas obligatorias, controladas automáticamente por `MigrationSqlTests`:

1. **`SET LOCAL lock_timeout` en DDL transaccional sobre tablas existentes.**
   Antes de cualquier operación transaccional sobre una tabla que no se creó en el mismo método (`AddColumn`, `DropColumn`, `AlterColumn`, `RenameColumn`, `RenameTable`, `DropTable` sobre una tabla previa, `AddUniqueConstraint`, `DropUniqueConstraint`, `DropForeignKey`, `DropCheckConstraint`, `AddPrimaryKey`, `DropPrimaryKey`, `ALTER TABLE`, `LOCK TABLE`, triggers o políticas), fijá un límite corto en la transacción:

   ```csharp
   migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
   ```

   Nunca fijes `'0'` ni lo coloques después del primer DDL sobre la tabla existente.
   - **Fuera de transacción (`suppressTransaction: true`):** `SET LOCAL` solo aplica dentro de un bloque `BEGIN ... COMMIT` (en autocommit PostgreSQL lo descarta con una advertencia). No pongas `SET LOCAL` en sentencias con `suppressTransaction: true`. Además, en Npgsql cada llamada con `suppressTransaction: true` debe contener **una única sentencia SQL** (varias sentencias separadas por `;` crean una transacción implícita y fallan con `25001: CREATE INDEX CONCURRENTLY cannot run inside a transaction block`). Si necesitás acotar la espera en una sentencia fuera de transacción, ejecutá `SET lock_timeout = '5s';` y `RESET lock_timeout;` en llamadas `Sql(..., suppressTransaction: true)` separadas, o apoyate en el reintento seguro del bundle si vence `55P03 lock_not_available`.

2. **Índices sobre tablas ya existentes con `CONCURRENTLY` (`suppressTransaction: true`).**
   Está prohibido usar `migrationBuilder.CreateIndex(...)` o `migrationBuilder.DropIndex(...)` (o `CREATE INDEX` / `DROP INDEX` en `Sql`) sobre tablas que no se crean (`CreateTable`) o eliminan (`DropTable`) dentro del mismo método (`Up`/`Down`). Copiá el patrón de `20261128210643_OutboxRotationIndex.cs` y `20261129182125_WhatsAppChatIndexes.cs`:
   - **Crear o reemplazar un índice:** primero `DROP INDEX CONCURRENTLY IF EXISTS`, luego `CREATE INDEX CONCURRENTLY`, cada uno en su propia llamada con `suppressTransaction: true`:

     ```csharp
     migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS esquema."IX_Tabla_Nombre";""", suppressTransaction: true);
     migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_Tabla_Nombre" ON esquema."Tabla" (...);""", suppressTransaction: true);
     ```

   - **Eliminar un índice sin borrar la tabla (en `Up` o en `Down`):**

     ```csharp
     migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS esquema."IX_Tabla_Nombre";""", suppressTransaction: true);
     ```

   El `DROP INDEX CONCURRENTLY IF EXISTS` previo vuelve idempotente el reintento si un corte o timeout dejó el índice inválido (`indisvalid = false`) sin anotar la migración (`OutboxMigrationTests`, `WhatsAppIndexQueryPlanTests`). La configuración EF y el snapshot conservan el índice para que `has-pending-model-changes` / `MigrationsTests` sigan en verde. *(Tip para restricciones `UNIQUE` sobre tablas grandes: creá primero el índice `CREATE UNIQUE INDEX CONCURRENTLY` y adjuntalo con `ADD CONSTRAINT ... UNIQUE USING INDEX` bajo `SET LOCAL lock_timeout = '5s'`.)*

3. **Claves foráneas y `CHECK` sobre tablas ya existentes en dos pasos (`NOT VALID` + `VALIDATE CONSTRAINT`).**
   Está prohibido usar `migrationBuilder.AddForeignKey(...)` o `migrationBuilder.AddCheckConstraint(...)` (o `ADD CONSTRAINT ... FOREIGN KEY / CHECK` directo sin `NOT VALID`) sobre tablas ya existentes, porque escanean toda la tabla reteniendo `ACCESS EXCLUSIVE` / `SHARE ROW EXCLUSIVE`. En su lugar:
   - **Paso 1 (dentro de la transacción, con `SET LOCAL lock_timeout = '5s'`):** agregá la restricción con `NOT VALID`. Toma el bloqueo un instante sin recorrer filas viejas y empieza a validar toda escritura nueva de inmediato:

     ```csharp
     migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
     migrationBuilder.Sql("""ALTER TABLE esquema."Tabla" ADD CONSTRAINT "CK_Tabla_Regla" CHECK (...) NOT VALID;""");
     ```

     (Para una clave foránea: `ALTER TABLE esquema."Hija" ADD CONSTRAINT "FK_..." FOREIGN KEY (...) REFERENCES esquema."Padre" (...) ON DELETE ... NOT VALID;`).
   - **Paso 2 (fuera de transacción para liberar el bloqueo fuerte antes del escaneo):** validá las filas existentes con `VALIDATE CONSTRAINT`, que toma solo `SHARE UPDATE EXCLUSIVE` y no bloquea lecturas ni escrituras:

     ```csharp
     migrationBuilder.Sql("""ALTER TABLE esquema."Tabla" VALIDATE CONSTRAINT "CK_Tabla_Regla";""", suppressTransaction: true);
     ```

## Convivencia de versiones

En cada despliegue, la migración corre antes que la imagen nueva, y la imagen vieja atiende contra el esquema nuevo hasta que la nueva pasa readiness. Al volver a la imagen anterior, la vieja lee lo que escribió la nueva. Lo que escribe la nueva lo tiene que poder leer y escribir la vieja. Se resuelve en dos despliegues: el primero deja que las dos versiones toleren el cambio, y el siguiente lo empieza a usar ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)).

- **Un CHECK nuevo sobre una tabla que ya existía va en el despliegue siguiente.** Rechazaría lo que guarda la versión vieja, que no conoce la columna nueva. En la misma migración solo va un CHECK sobre una tabla nueva o que mencione únicamente columnas nuevas.
- **Una columna que pasa a aceptar nulos** se tolera primero: una versión que lee el nulo sin romper, y después la que lo escribe.
- **Un borrado no viaja con su reemplazo.** Se agrega lo nuevo en un despliegue y se borra lo viejo en el siguiente. Un renombre es siempre un agregado y un borrado. Para partir una migración que borra, se sacan de la generada el borrado del `Up` y su inverso del `Down`, con un comentario, y en el despliegue siguiente se escriben en otra generada vacía.
- **Un valor nuevo de un enum guardado como texto** se lee en un despliegue y se escribe en el siguiente, porque la versión vieja lanzaría al leerlo.
- **Un dato serializado que la app vuelve a abrir** (un JSON guardado, un comprobante sellado) ignora los miembros que no conoce.
- **Una excepción** se anota en la migración y en el control, con su motivo y con lo que pasa al volver a la imagen anterior.

Lo comprobará `MigrationCoexistenceTests` (E10) en cada migración posterior a la última aplicada: un CHECK nuevo sobre una tabla existente, una columna que pasa a aceptar nulos, un borrado de columna junto con un agregado en la misma tabla y un renombre. Hoy se revisa a mano, con esta lista.

## Aplicación y controles

En Development, `DatabaseBootstrapExtensions` prepara la base ICU `es-AR` y aplica las migraciones con `appdb-admin` antes del seed. En los demás ambientes, el despliegue aplica un migration bundle con el rol administrador antes de iniciar la Api. El runtime usa `mt_app` y nunca aplica migraciones.

El bundle espera cada sentencia lo que diga el `Command Timeout` de su conexión, y sin él, los 30 s por defecto de Npgsql. Una migración con `CREATE INDEX CONCURRENTLY` sobre una tabla grande, como `OutboxRotationIndex` sobre `platform.OutboxMessages`, puede pasarlos: esa migración, y cada una que use `CONCURRENTLY`, pide un `Command Timeout` alto en la conexión del bundle (`--connection`), por ejemplo `Command Timeout=0`, que no corta. Si igual se corta, el índice queda inválido y la migración sin anotar, y volver a correr el bundle la termina (`OutboxMigrationTests`).

La migración inicial crea los cinco esquemas, `unaccent`, `pg_trgm`, `public.f_unaccent`, las funciones de triggers, grants para `mt_app`, las once tablas de referencia, `platform.IdempotencyKeys` y `tenant.AuditEntries`. Las tablas `Widget`, `Poster` y `Deal` de aislamiento viven únicamente en el proyecto de tests: `IsolationSchema.ApplyAsync` las crea después de aplicar las migraciones reales.

No edites una migración ya aplicada. Si el modelo cambia, generá otra migración. Para revisar una migración nueva todavía no aplicada, corregí la fuente y regenerala antes de commitear.

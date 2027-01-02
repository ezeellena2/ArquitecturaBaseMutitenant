---
title: "Migraciones de la base"
sidebarTitle: "Cambiar la base"
icon: "database"
description: "Crear una migración que conviva con la versión anterior."
---

Las migraciones productivas viven solo en `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations/`. Cada cambio de modelo se entrega con su migración y con el SQL revisado. Los datos globales de referencia van en `platform`; las tablas de negocio se clasifican antes de crearlas según [Organizaciones y aislamiento](/architecture/multitenancy#4-tres-clases-de-datos).

Para cambios de esquema, revisá la [ubicación de cada entidad](/rules/persistencia-ef). Hoy hay una sola base: el migrador por destino está [en pausa](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-almacenamiento-hibrido/plan.md#en-pausa).

## Crear una migración

**Cómo se crea una migración:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Definís la entidad y su configuración"] --> B["Compilás y generás la migración"]
  B --> C["Revisás la subida, la bajada y el SQL"]
  C --> D["Comprobás que el modelo coincida con ella"]
  D -->|"No coincide"| B
  D -->|"Coincide"| E["Commiteás los tres archivos juntos"]
```

1. Definí la entidad y su `IEntityTypeConfiguration` en el esquema correcto. Una entidad `ITenantOwned` usa `tenant`, una `IPublishedByBusiness` usa `public_site` y una `IConsumerBusinessShared` usa `engagement`. Las tablas globales explícitas van en `platform` o `identity`.
2. Compilá el backend. Instalá la herramienta una vez, en la versión de `Microsoft.EntityFrameworkCore.Design` que fija `Directory.Packages.props`: `dotnet tool install --global dotnet-ef --version <versión>`. No hace falta una cadena de conexión: `migrations add` no se conecta a la base.
3. Desde la raíz del repo, generá la migración:

   ```text
   dotnet ef migrations add <Nombre> --project src/ArquitecturaBaseMultitenant.Infrastructure --startup-project src/ArquitecturaBaseMultitenant.Api --output-dir Persistence/Migrations -- --environment Development --Logging:EventLog:LogLevel:Default None
   ```

   EF genera `<ts>_<Nombre>.cs`, `<ts>_<Nombre>.Designer.cs` y actualiza `ApplicationDbContextModelSnapshot.cs`. Los tres archivos van en el mismo commit. El argumento de EventLog evita que las advertencias de EF impidan usar la herramienta en Windows sin permisos sobre el registro de eventos.
4. Revisá `Up` y `Down`: tablas, columnas, FKs, índices, nombres y esquemas. Cada tabla nueva de `tenant`, `public_site` o `engagement` llama, después de `CreateTable`, a `migrationBuilder.EnableTenantRls`, `EnablePublicRls` o `EnablePartiesRls`, respectivamente. `AuditEntries` además llama a `PreventUpdateDelete`. Cada tabla nueva termina con su `GRANT SELECT, INSERT, UPDATE, DELETE ON <esquema>."<Tabla>" TO mt_app;`: sin él, la Api responde 500. Para cada campo de un `SortMap` privado, creá el índice `(TenantId, campo, Id)`; para cada columna buscable, el índice GIN trigram sobre `f_unaccent(lower(col))`. Toda migración nueva cumple [Migraciones sin bloqueos](#migraciones-sin-bloqueos).

   Un `Down` que perdería datos se niega antes de cualquier otro DDL, después del `SET LOCAL lock_timeout`: `LOCK TABLE … IN ACCESS EXCLUSIVE MODE` y un `DO $$ … RAISE EXCEPTION …` si los hay, sin borrar ni transformar nada para pasar la guarda. En una tabla con RLS forzada, la guarda mira entre `NO FORCE ROW LEVEL SECURITY` y `FORCE ROW LEVEL SECURITY`, en la misma transacción: `mt_owner` corre la migración sin organización y no saltea la RLS, así que sin eso no vería ninguna fila (`InvitationWhatsAppConsent`). El SQL de toda migración va en una línea, sin `\r` (`MigrationSqlTests`). Su test va y vuelve: el Up, el Down sin datos y el Down que se niega con datos (`InvitationWhatsAppConsentMigrationTests`, `NotificationReadsMigrationTests`).
5. Revisá el SQL completo antes de commitear:

   ```text
   dotnet ef migrations script --idempotent --project src/ArquitecturaBaseMultitenant.Infrastructure --startup-project src/ArquitecturaBaseMultitenant.Api -- --environment Development --Logging:EventLog:LogLevel:Default None
   dotnet ef migrations has-pending-model-changes --project src/ArquitecturaBaseMultitenant.Infrastructure --startup-project src/ArquitecturaBaseMultitenant.Api -- --environment Development --Logging:EventLog:LogLevel:Default None
   ```

   El segundo comando debe indicar que el modelo coincide con la última migración. `MigrationsTests` comprueba lo mismo sin abrir conexión.

   El script `--idempotent` de una migración con `CONCURRENTLY` sirve para leerla, pero no se puede ejecutar: envuelve cada sentencia en un `DO $EF$`, y ahí `CONCURRENTLY` falla. Se aplica con el bundle (`OutboxRotationIndex`).
6. **Con `core.autocrlf`,** que Git para Windows trae prendido, el snapshot puede salir con `\r\n` escapado dentro de un CHECK. Volvelo a LF antes de commitear, y escribí cada CHECK en una sola línea: así no depende del fin de línea de quien genera la migración.
7. **Lo que EF no modela va en SQL dentro de la migración generada,** con un comentario en la migración y otro en la configuración de la entidad. Por ejemplo, una clave única o foránea diferida, para guardar en un solo paso dos filas nuevas que se apuntan entre sí (las de los catálogos de la E12). EF no la ve, así que la migración que quita el módulo la suelta a mano en su `Up` y la recrea, también diferida, en su `Down`, y la guía de quitar el módulo lo nombra ([Módulos que se sacan](/rules/modulos)).

## Migraciones sin bloqueos

Antes de cambiar una tabla creciente, revisá su [ciclo de vida](/rules/ciclo-de-vida). Si se evalúa particionamiento, aplicá las garantías de identidad de la [ADR 0084](/decisions/0084-ciclo-de-vida) y ensayá ambas versiones con búsquedas sin fecha, FK, unicidad global, RLS y vuelta atrás.

En producción hay varias copias de la Api atendiendo a la vez. Un DDL sobre una tabla que ya existe puede pedir un bloqueo fuerte (`ACCESS EXCLUSIVE` o `SHARE ROW EXCLUSIVE`): si una consulta o transacción abierta está leyendo esa tabla, el DDL espera detrás de ella y **enfila detrás de sí todas las lecturas y escrituras nuevas**, dejando colgadas las réplicas. Para toda migración posterior a `20261129182125` (`WhatsAppChatIndexes`) rigen estas cinco reglas, y las controla `MigrationSqlTests`.

**Excepciones de migración completa** que ya se registraron:
- `20261130012201_FormCatalogItemValueType` (Tanda 15A) hace `DropForeignKey`, `AddColumn`, `AlterColumn`, `AddUniqueConstraint`, `CreateIndex`, `AddCheckConstraint` y `AddForeignKey` sobre tablas existentes. Queda exenta porque `FormCatalogItems` tiene tres días, la migración no salió a ningún ambiente y no hay producción, y corre entera en una transacción, con `LOCK TABLE … IN ACCESS EXCLUSIVE MODE` de `FormCatalogs` y `FormCatalogItems`.
- `20261202125231_AddWhatsAppWabaOwnerExclusion` (Tanda 17, KAN-54) agrega la `EXCLUDE USING gist` que deja una sola organización dueña de cada cuenta de Meta. PostgreSQL no admite una exclusión con `USING INDEX` ni con `NOT VALID`, así que construye su índice con `WhatsAppChannels` tomada (`ACCESS EXCLUSIVE`). La tabla es chica (una fila por número conectado), la migración lleva `lock_timeout` (si no consigue el bloqueo falla y se reintenta) y se niega antes de cualquier DDL si ya hay dos dueñas.

El `Down` de `20261210004250_WhatsAppFlowSessionFiles` suelta `IX_WhatsAppFlowSessions_OpenBinding` dentro de la transacción, después de la guarda de recepciones activas. La guarda ya tomó `ACCESS EXCLUSIVE` con un `lock_timeout` de 5 s. Si el `Down` se niega, el índice sigue disponible. `MigrationSqlTests` acota la excepción a esa operación.

Los `Down` de `20261212141800_EnableFormRecordCorrections` y `20261212141900_FormActionWakeupDiscovery` llaman a la misma guarda de E21. Con las tablas bloqueadas y un `lock_timeout` de 5 s, comprueban que no haya reglas, ejecuciones, correcciones ni archivos compartidos. En esta reversión de preproducción, un `Down` restaura los dos índices únicos anteriores en su transacción y el otro retira el índice y la función de descubrimiento juntos. Si la guarda se niega, los índices activos y la función quedan disponibles. `MigrationSqlTests` acota la excepción a esos tres cambios de índice en `Down`.

Una excepción nueva se anota acá y en `MigrationSqlTests`, con su motivo y el alcance de la operación. Fuera de ellas, un `UNIQUE` o un `PRIMARY KEY` escritos en SQL sobre una tabla existente van solo adjuntando un índice ya construido (`ADD CONSTRAINT … USING INDEX`), y un `EXCLUDE`, solo como excepción anotada.

1. **Lo que va fuera de transacción va antes, o aparte.** EF corre cada `Up` y cada `Down` en una transacción, pero antes de cada sentencia con `suppressTransaction: true` confirma la que venía y abre otra para lo que sigue. Si algo se corta después, lo anterior ya quedó confirmado y la migración sin anotar, y volver a correrla falla: un `AddColumn` y después un `CREATE INDEX CONCURRENTLY` que vence dan, al reintentar, `42701 column already exists`. Además, el `SET LOCAL lock_timeout` del primer tramo no llega a lo que sigue. EF lo avisa con `NonTransactionalMigrationOperationWarning`. Por eso, en un mismo método, **después de la primera sentencia en transacción no va ninguna con `suppressTransaction: true`**. Lo suprimido va:
   - **solo, en una migración propia**, como `20261128210643_OutboxRotationIndex` y `20261129182125_WhatsAppChatIndexes`; o
   - **como prefijo repetible, antes de la parte en transacción**: cada sentencia aguanta correr dos veces por la operación misma (`DROP … IF EXISTS`, `CREATE … IF NOT EXISTS`, `ADD COLUMN IF NOT EXISTS`, `ADD VALUE IF NOT EXISTS`, el par `DROP INDEX CONCURRENTLY IF EXISTS` + `CREATE INDEX CONCURRENTLY`, `VALIDATE CONSTRAINT`, `SET` y `RESET`). El `IF EXISTS` de `ALTER TABLE IF EXISTS` mira solo la tabla: `ALTER TABLE IF EXISTS … ADD COLUMN` falla la segunda vez. Si la parte en transacción se corta, no queda nada confirmado de ella ni anotado, y volver a correr el bundle repite el prefijo sin error y la intenta de nuevo entera.

   Cada llamada con `suppressTransaction: true` lleva **una sola sentencia**: Npgsql corre varias juntas en una transacción implícita, y con `CONCURRENTLY` fallan con `25001`. Para acotar la espera fuera de transacción, `SET lock_timeout = '5s';` y `RESET lock_timeout;` van en llamadas suprimidas aparte, dentro del prefijo.

2. **`SET LOCAL lock_timeout` primero.** La parte en transacción de cada `Up` y cada `Down` que tenga DDL empieza con:

   ```csharp
   migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
   ```

   Vale también para una tabla nueva: `CREATE TABLE … REFERENCES platform."Tenants"` toma `SHARE ROW EXCLUSIVE` sobre la tabla referida. El límite es positivo y de 30 s como mucho: nunca `'0'`, nunca después de otra sentencia y nunca con `suppressTransaction: true`, porque fuera de una transacción PostgreSQL lo descarta. Después, en esa parte, nada lo cambia: un `SET lock_timeout`, un `RESET lock_timeout` o un `set_config` le sacan el tope al DDL que sigue. Si vence (`55P03 lock_not_available`), la transacción se deshace entera y volver a correr el bundle la retoma.

3. **Índices sobre tablas ya existentes con `CONCURRENTLY` (`suppressTransaction: true`).**
   Está prohibido usar `migrationBuilder.CreateIndex(...)` o `migrationBuilder.DropIndex(...)` (o `CREATE INDEX` / `DROP INDEX` en `Sql`, o la anotación `Npgsql:CreatedConcurrently`) sobre tablas que no se crean (`CreateTable`) o eliminan dentro del mismo método (`Up`/`Down`). Copiá el patrón de `20261128210643_OutboxRotationIndex.cs` y `20261129182125_WhatsAppChatIndexes.cs`:
   - **Crear un índice nuevo:** primero `DROP INDEX CONCURRENTLY IF EXISTS`, con el esquema de la tabla, luego `CREATE INDEX CONCURRENTLY`, con nombre, cada uno en su propia llamada con `suppressTransaction: true`, solos en la migración o como prefijo:

     ```csharp
     migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS esquema."IX_Tabla_Nombre";""", suppressTransaction: true);
     migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_Tabla_Nombre" ON esquema."Tabla" (...);""", suppressTransaction: true);
     ```

   - **Reemplazar un índice que ya existe,** sobre todo uno único: nunca se borra primero. Entre el `DROP` y el `CREATE` nada frena un duplicado, y si entra uno, el índice único nuevo ya no se puede construir. El nuevo va con otro nombre, con el par de arriba, y el viejo se borra con `DROP INDEX CONCURRENTLY IF EXISTS` recién cuando el nuevo quedó válido, en una migración posterior: la del despliegue siguiente si la versión que convive lo usa ([Convivencia de versiones](#convivencia-de-versiones)). `OutboxRotationIndex` suelta `IX_OutboxMessages_Fairness` en la misma migración, después del `CREATE`, porque no era único y ninguna de las dos versiones lo leía, y `DropOutboxDueAndNarrowOrderingIndex` suelta `IX_OutboxMessages_Ordering` después de crear `IX_OutboxMessages_OrderingStillToGo`, que las dos versiones ya usan. Mientras no haya producción, `PeriodicJobsScanLessIndexes` también suelta en la misma migración los dos índices de archivos liberados, después de crear los nuevos con otro nombre. Lo mismo hacen `OutboxClosedRetentionIndex` y `AccountDeletionDueIndex` con el que reemplaza cada una. `MigrationSqlTests` sigue los índices de todas las migraciones y rechaza el par de arriba con el nombre de uno que ya existía.

   - **Eliminar un índice sin borrar la tabla (en `Up` o en `Down`):**

     ```csharp
     migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS esquema."IX_Tabla_Nombre";""", suppressTransaction: true);
     ```

   El `DROP INDEX CONCURRENTLY IF EXISTS` previo vuelve repetible el `CREATE` si un corte o un timeout dejó el índice inválido (`indisvalid = false`) sin anotar la migración (`OutboxMigrationTests`, `WhatsAppIndexQueryPlanTests`). Sin el esquema de la tabla, el `DROP` busca por el `search_path` y no lo encuentra; sin nombre, no hay `DROP` que lo suelte. La configuración EF y el snapshot conservan el índice para que `has-pending-model-changes` / `MigrationsTests` sigan en verde.
   - **Una restricción `UNIQUE` sobre una tabla existente** se arma sobre un índice, nunca con `AddUniqueConstraint`, que construye el índice con la tabla tomada, y en dos migraciones. El `DROP INDEX CONCURRENTLY IF EXISTS` + `CREATE UNIQUE INDEX CONCURRENTLY` va en una migración anterior, solo, y `ALTER TABLE esquema."Tabla" ADD CONSTRAINT "AK_…" UNIQUE USING INDEX "IX_…";`, en la posterior, en la parte en transacción, después del `SET LOCAL lock_timeout`. Nunca en el prefijo de la misma migración: si la parte en transacción se corta, el reintento borra un índice único que ya era válido y frenaba duplicados, entre el `DROP` y el `CREATE` puede entrar uno, y el índice ya no se construye. Con el índice en una migración ya anotada, el reintento de la que lo adjunta no lo toca. Lo mismo vale para un índice único sin restricción: va solo en su migración, no como prefijo de una que sigue en transacción, y para una `PRIMARY KEY`, que se adjunta con `ADD CONSTRAINT "PK_…" PRIMARY KEY USING INDEX "IX_…"` sobre columnas que ya son `NOT NULL` (si no, el `SET NOT NULL` implícito recorre la tabla). En SQL, una `UNIQUE` o una `PRIMARY KEY` con columnas, aunque lleven `USING INDEX TABLESPACE`, construyen el índice con la tabla tomada, como `AddUniqueConstraint`.
   - **Un `EXCLUDE` sobre una tabla existente no tiene forma sin bloqueo:** PostgreSQL no lo deja adjuntar a un índice creado antes. Va sobre una tabla nueva o como excepción anotada. Tampoco van sobre una tabla existente las restricciones de columna dentro de un `ADD COLUMN` (`UNIQUE`, `PRIMARY KEY`, `REFERENCES`, `CHECK`), que recorren la tabla con el bloqueo tomado: la columna va sola y la restricción aparte, con estas reglas.

4. **Claves foráneas y `CHECK` sobre tablas ya existentes en dos migraciones (`NOT VALID` y después `VALIDATE CONSTRAINT`).**
   Está prohibido usar `migrationBuilder.AddForeignKey(...)` o `migrationBuilder.AddCheckConstraint(...)` (o `ADD CONSTRAINT ... FOREIGN KEY / CHECK` directo sin `NOT VALID`) sobre tablas ya existentes, porque escanean toda la tabla reteniendo `ACCESS EXCLUSIVE` / `SHARE ROW EXCLUSIVE`. En su lugar:
   - **En una migración, en la parte en transacción, después del `SET LOCAL lock_timeout`:** agregá la restricción con `NOT VALID`. Toma el bloqueo sin recorrer filas viejas y empieza a validar toda escritura nueva de inmediato, pero lo retiene hasta el `COMMIT` de la parte en transacción: después del `ADD`, en esa parte, no va nada lento (el `lock_timeout` acota solo la espera para tomarlo, no cuánto se retiene). Nunca va con `suppressTransaction: true`: así espera el bloqueo sin tope y, si el bundle se corta antes de anotar la migración, el reintento falla porque la restricción ya existe. Vale para cada acción de un `ALTER TABLE`, también junto a otras o con `IF EXISTS`:

     ```csharp
     migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
     migrationBuilder.Sql("""ALTER TABLE esquema."Tabla" ADD CONSTRAINT "CK_Tabla_Regla" CHECK (...) NOT VALID;""");
     ```

     (Para una clave foránea: `ALTER TABLE esquema."Hija" ADD CONSTRAINT "FK_..." FOREIGN KEY (...) REFERENCES esquema."Padre" (...) ON DELETE ... NOT VALID;`).
   - **En una migración posterior, que puede salir en el mismo despliegue:** validá las filas existentes con `VALIDATE CONSTRAINT` y `suppressTransaction: true`, solo o como prefijo. Toma solo `SHARE UPDATE EXCLUSIVE`, que no frena lecturas ni escrituras, y validar dos veces no hace nada:

     ```csharp
     migrationBuilder.Sql("""ALTER TABLE esquema."Tabla" VALIDATE CONSTRAINT "CK_Tabla_Regla";""", suppressTransaction: true);
     ```

   Nunca en la misma migración: en la misma transacción, el `VALIDATE` recorre la tabla con el bloqueo fuerte del `ADD` tomado, y suprimido después del `ADD` es la mezcla de la regla 1. El control junta las migraciones: cada `NOT VALID` de un `Up` necesita su `VALIDATE CONSTRAINT` en el `Up` de una migración con un timestamp mayor. Un `Down` que vuelve a poner una restricción la deja `NOT VALID`: frena lo que se escriba desde ahí, y validarla va aparte.

5. **El control tiene que poder leerla.** El SQL y el esquema de cada operación van en literales o constantes (`const`, y sumas o interpolaciones de constantes). Es violación un `Sql` con un string armado al correr o devuelto por un helper, una variable o una constante local ilegible que se llama como una constante, un comentario SQL (`--` o `/*`) dentro del string, que el control no distingue de un texto entre comillas (el comentario va en C#), un texto `E'…'`, cuya barra invertida escapa la comilla sin que el control la siga (va con comillas comunes y la comilla duplicada: `'it''s'`), un esquema explícito que no se puede leer, que el control no toma por el de siempre, un `suppressTransaction` que no sea `true` o `false` literal, y el builder dentro de un `if`, un `for`, una lambda o una variable: cada operación va en su propia sentencia, de arriba abajo. Un método de extensión del builder, o un helper que recibe `migrationBuilder`, cuenta como DDL en transacción: pide el `SET LOCAL lock_timeout` antes y nada suprimido después. La lista blanca son los helpers de RLS (`EnableTenantRls`, `EnablePublicRls`, `EnablePartiesRls` y `PreventUpdateDelete`), con el esquema y la tabla legibles, después del `CreateTable` de esa tabla. El control lee los nombres del SQL como PostgreSQL: sin comillas, en minúsculas (`tenant.IX_Orders_Tag` es `ix_orders_tag`, y su `DROP` no suelta `"IX_Orders_Tag"`).

## Convivencia de versiones

En cada despliegue, la migración corre antes que la imagen nueva, y la imagen vieja atiende contra el esquema nuevo hasta que la nueva pasa readiness. Al volver a la imagen anterior, la vieja lee lo que escribió la nueva. Lo que escribe la nueva lo tiene que poder leer y escribir la vieja. Se resuelve en dos despliegues: el primero deja que las dos versiones toleren el cambio, y el siguiente lo empieza a usar ([ADR 0060](/decisions/0060-dos-versiones-conviven)).

**Cómo se cambia una tabla con dos versiones conviviendo:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Primer despliegue: se agrega lo nuevo, sin borrar"] --> B["Corre la migración y la versión vieja sigue atendiendo"]
  B --> C["La versión nueva queda lista y la reemplaza"]
  C -->|"En el siguiente despliegue"| D["La aplicación empieza a usar el cambio"]
  C -->|"En el siguiente despliegue"| E["Se borra lo viejo, si había reemplazo"]
```

- **Un CHECK nuevo sobre una tabla que ya existía va en el despliegue siguiente.** Rechazaría lo que guarda la versión vieja, que no conoce la columna nueva. En la misma migración solo va un CHECK sobre una tabla nueva o que mencione únicamente columnas nuevas.
- **Una columna que pasa a aceptar nulos** se tolera primero: una versión que lee el nulo sin romper, y después la que lo escribe.
- **Un borrado no viaja con su reemplazo.** Se agrega lo nuevo en un despliegue y se borra lo viejo en el siguiente. Un renombre es siempre un agregado y un borrado. Para partir una migración que borra, se sacan de la generada el borrado del `Up` y su inverso del `Down`, con un comentario, y en el despliegue siguiente se escriben en otra generada vacía.
- **Un valor nuevo de un enum guardado como texto** se lee en un despliegue y se escribe en el siguiente, porque la versión vieja lanzaría al leerlo.
- **Un dato serializado que la app vuelve a abrir** (un JSON guardado, un comprobante sellado) ignora los miembros que no conoce.
- **Una excepción** se anota en la migración y en el control, con su motivo y con lo que pasa al volver a la imagen anterior.

Lo comprobará `MigrationCoexistenceTests` (E10) en cada migración posterior a la última aplicada: un CHECK nuevo sobre una tabla existente, una columna que pasa a aceptar nulos, un borrado de columna junto con un agregado en la misma tabla y un renombre. Hoy se revisa a mano, con esta lista.

## Aplicación y controles

En Development, `DatabaseBootstrapExtensions` prepara la base ICU `es-AR` y aplica las migraciones con `appdb-admin` antes del seed. En los demás ambientes las va a aplicar el despliegue, con el rol administrador y antes de iniciar la Api ([cómo](/despliegue/base-de-datos#el-migrador-planeado-b11)). El runtime usa `mt_app` y nunca aplica migraciones.

El bundle espera cada sentencia lo que diga el `Command Timeout` de su conexión, y sin él, los 30 s por defecto de Npgsql. Una migración con `CREATE INDEX CONCURRENTLY` sobre una tabla grande, como `OutboxRotationIndex` sobre `platform.OutboxMessages`, puede pasarlos: esa migración, y cada una que use `CONCURRENTLY`, pide un `Command Timeout` alto en la conexión del bundle (`--connection`), por ejemplo `Command Timeout=0`, que no corta. Si igual se corta, el índice queda inválido y la migración sin anotar. Como lo suprimido va solo o como prefijo repetible ([regla 1](#migraciones-sin-bloqueos)), volver a correr el bundle suelta el índice inválido y la termina (`OutboxMigrationTests`). Una migración que mezcla no se termina así: lo confirmado antes del corte se revierte a mano.

La migración inicial crea los cinco esquemas, `unaccent`, `pg_trgm`, `public.f_unaccent`, las funciones de triggers, grants para `mt_app`, las once tablas de referencia, `platform.IdempotencyKeys` y `tenant.AuditEntries`. Las tablas `Widget`, `Poster` y `Deal` de aislamiento viven únicamente en el proyecto de tests: `IsolationSchema.ApplyAsync` las crea después de aplicar las migraciones reales.

No edites una migración ya aplicada. Si el modelo cambia, generá otra migración. Para revisar una migración nueva todavía no aplicada, corregí la fuente y regenerala antes de commitear.

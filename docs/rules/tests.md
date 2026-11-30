# Tests

**Regla:** TDD donde hay lógica. Cada conducta con reglas propias tiene un test en el proyecto y la carpeta equivalentes; los DTO, la documentación y las delegaciones simples no necesitan un test que replique su implementación. Durante la etapa se verifican los cambios coherentes con tests dirigidos y build del proyecto afectado; `dotnet build` de la solución sin advertencias y `dotnet test` completos corren en la revisión del código listo de cada etapa y en CI.

## Cómo se hace
- Para un cambio de lógica, observar rojo por la conducta ausente, implementar, repetir el test focal en verde y commitear el cambio coherente. Los pasos internos no necesitan un commit ni una suite completa cada uno.
- Los tests de integración y de seguridad corren una vez por etapa, con todo el código terminado, en la revisión del código listo: un agente corre las suites enteras de los dos repos en una copia de `HEAD` dentro de `.local/`, a la vez que los revisores, y cada fallo es un hallazgo (código primero, pedido del usuario del 2026-11-26; cierre del 2026-11-27). Cada tarea corre su test dirigido aunque sea de integración, y quien arregla un hallazgo corre solo su prueba y el build. Para no llenar la consola, `node scripts/arneses/verificar.mjs` muestra solo lo que falla. Las pruebas con Testcontainers usan Docker.
- Para documentación, capturas o configuración sin lógica, usar la comprobación pertinente; no escribir un test que solo repita el cambio.
- **Con la app abierta en el IDE,** `dotnet build` y `dotnet test` llevan `--artifacts-path .local/artifacts`, una carpeta ignorada del repo, para no chocar con los ensamblados que la app tiene tomados. Nunca en el temporal del sistema: los ArchitectureTests buscan `ArquitecturaBaseMultitenant.slnx` subiendo desde su ensamblado (`SolutionRoot`) y fallan. Con más de un origen de NuGet en la PC, el primer restore de esa carpeta corta con NU1507: se restaura con `--source https://api.nuget.org/v3/index.json` y se sigue con `--no-restore`.
- **Lista de control de cada etapa (2026-10-24):** los doce puntos de la skill `/puerta` («Lista de control»). Cada punto que aplica a la etapa lleva su test, escrito durante la etapa, y la revisión de código del cierre lo comprueba.
| Qué | Dónde | Con qué |
|---|---|---|
| Regla de una entidad o value object | `Domain.UnitTests/<Área>/` | puro |
| Servicio | `Application.UnitTests/Services/<Área>/` | `ServiceFixture`: `FakeUnitOfWork`, `FakeTimeProvider`, `FakeLogger`, repositorios `InMemory*` |
| Ruta, reader, RLS | `Api.IntegrationTests/<Área>/` y `Tenancy/` | `ApiFactory` (Testcontainers), `AccountJourney` u `OrganizationJourney` (registro e ingreso reales), `TenantFixture` |
| Regla de arquitectura | `ArchitectureTests/` | NetArchTest + Mono.Cecil |
- **Nombres:** en inglés y como frase: `Deleted_rows_are_hidden_from_queries_and_endpoints`.
- **Ruta nueva:** fila en `ExplicitRouteInventoryTests`, test de éxito, errores, 401/403 y **un test de aislamiento** (el id de otro tenant da 404).
- **Acción nueva del asistente** ([0068](../decisions/0068-acciones-del-asistente.md); etapa «Acciones del asistente»): sus casos y su escenario en `TestFeatures`. La batería genérica de las acciones la prueba sola: permisos, otra organización y otra empresa, validación, que no escriba, efectos, revocación en el medio, versión y guardado único. No se repite a mano ([receta](../guides/agregar-una-accion-al-asistente.md)).
- **Datos de prueba:** se preparan dentro de un límite real (`factory.InTransactionAsync`).
- Lo que existe solo para probar va en `TestFeatures/`, nunca en `src/`.
- `ApiFactory` arranca con `ValidateOnBuild`, como Development: una clase que pide algo sin registrar rompe el arranque de toda la suite. `ValidateScopes` queda apagado porque hay pruebas que leen servicios scoped desde la raíz.
- La configuración base de `ApiFactory` fija `Email:Delivery=PickupDirectory`, `WhatsApp:PhoneNumberId` vacío, `WhatsApp:ProcessInboundInBackground=false` (cada prueba procesa la cola de entrada a mano, sin que otro host compita), `Seed:PlatformOwner:Phone` vacío y Google deshabilitado (`ClientId`/`ClientSecret` vacíos), también para hosts Development: no heredan transportes externos, Google ni el Phone del operador local. Una fixture puede sobrescribirlos explícitamente; los tests del proveedor declaran sus valores sintéticos y los del seed y del módulo verifican sus overrides. Los hosts Development de SPA/documentación usan `UseDevelopmentTestOwner` para el operador sintético.
- **Un solo PostgreSQL por corrida** (`Support/SharedPostgres`): su plantilla se migra una vez con el bootstrap real y el esquema de aislamiento, y cada `ApiFactory` recibe una copia propia (`CREATE DATABASE … TEMPLATE`, con su identidad de caché sorteada de nuevo) y la borra al terminar. Antes cada fábrica levantaba su contenedor y corría las migraciones, unos 8 segundos más por fábrica. Como el servidor es compartido, una prueba nunca nombra la base `appdb` (usa `factory.DatabaseName`) y filtra por su base lo que lee de `pg_stat_activity` o `pg_locks` (lo frena `Support/SharedPostgresRulesTests`). La que cambia roles del servidor o corre el bootstrap sobre otra base usa `ApiFactory.WithOwnServer()`, o `OwnServerFixture` como fixture de clase.
- **Colecciones en paralelo**, como ArquitecturaBase: `ApiTestCollectionFactory` reparte las clases de `ApiTestGroup` en 32 colecciones, cada una con su `ApiFactory`, y `ApiTestCollectionOrderer` larga primero las que más tardaron en la última medición (`Support/api-test-durations.json`; una clase que no figura pesa sus casos al promedio). Si los tiempos cambian mucho, `Support/update-api-test-durations.ps1` la regenera desde el informe de una corrida entera (`-result-xml`). A diferencia de allá, corren todos los hilos (`xunit.runner.json`): acá el CI es un solo job de 4 núcleos, y con la mitad tardaría casi lo mismo que en serie. Las colecciones no comparten datos, pero sí el proceso y el servidor: una escucha de trazas o métricas oye a todos los hosts y elige lo suyo por un identificador del escenario (traza, canal), y la clase que levanta la Api en Development o corre el bootstrap va en `DevelopmentHostTestGroup`, en serie, porque el bootstrap cambia los roles del servidor y dos `ALTER ROLE` a la vez chocan.
- Para aislar `Widget`, `Poster` y `Deal`, la plantilla compartida (o el servidor propio) aplica primero las migraciones reales y después llama a `IsolationSchema.ApplyAsync(connection)` del proyecto de tests. Ese helper crea sus tablas con SQL generado por las mismas plantillas de `RlsSql`: `EnableTenantRls`, `EnablePublicRls` y `EnablePartiesRls`. Estas tablas no llevan migraciones productivas.
- `ApiFactory` configura un pickup `.eml` único por fixture bajo el directorio temporal del sistema y lo borra al terminar; los tests leen los códigos mediante `Support/PickupCodeReader`, filtrando por destinatario y por el párrafo OTP de seis dígitos propio de la plantilla de prueba. Un número dentro de una URL de invitación no es el código. Se consume sólo el archivo Authentication seleccionado. Los lectores de avisos del outbox no descifran payloads vacíos ya purgados al enviar.
- `Tenancy/SuspensionJourneyTests` ejerce estado de organización, membresía y cuenta en base real, cachés reales, token B2B, ruta protegida, `/api/me` y refresh.
- `TestContext.Current.CancellationToken` en lugar de `CancellationToken.None`.
- El E2E real (`npm run test:e2e:real` del front) corre una vez por etapa, en su verificación, el segundo hito (`verificar-etapa.js`, pedido del usuario del 2026-11-27; desde E3a iba en la puerta de cada etapa), sobre una copia del corte mientras se programa la siguiente, y otra en la prueba integral del cierre del bloque E12–E25: navegador Playwright, front y Api reales, una base PostgreSQL migrada exclusiva del E2E y códigos leídos de `.eml` en un pickup temporal. El runner crea allí la persona y la organización que necesita. Recorrido obligatorio: registro nuevo → Personal → logout → cuenta propia del E2E por `/login/empresa` → `/org` → F5 conserva el acceso empresa → Perfiles/Personal → logout. No hay mocks ni intercepción de red en esta prueba. `E2E_PICKUP_DIR` apunta al directorio absoluto configurado como `Email:PickupDirectory`. La prueba no lee ni modifica la base Development de Aspire y no imprime códigos, correos ni secretos.

## Prohibido
- Moq, NSubstitute, FluentAssertions.
- Tests que dependen del orden o del reloj real.
- Saltear el test de aislamiento de una ruta de negocio.
- Sustituir el recorrido Playwright real por dobles de API, sesión, correo o base.

## Copiá de
- `Application.UnitTests/Services/Roles/RoleServiceWriteTests.cs` y `Api.IntegrationTests/Organization/RolesTests.cs` (E4)

## Lo verifica
- `HarnessTests` (E0)

## Detalle
[backend.md §4.6](../architecture/backend.md#46-tests)

# Tests

**Regla:** TDD donde hay lógica. Cada conducta con reglas propias tiene un test en el proyecto y la carpeta equivalentes; los DTO, la documentación y las delegaciones simples no necesitan un test que repita su implementación. Cuándo corre cada suite lo dice la «Forma de trabajo» del [AGENTS.md raíz](../../AGENTS.md).

## Cómo se hace
1. **Para un cambio de lógica,** mirá el test rojo por la conducta que falta, implementá y repetí ese test en verde. Para documentación o configuración sin lógica, usá la comprobación pertinente: no escribas un test que solo repita el cambio.
2. **Ubicalo según la tabla** y nombralo en inglés, como una frase: `Deleted_rows_are_hidden_from_queries_and_endpoints`.
3. **Una ruta nueva** lleva su fila en `ExplicitRouteInventoryTests`, un test de éxito, sus errores, el 401 y el 403, y su caso en la matriz de aislamiento: el id de otra organización da 404.
4. **Una acción nueva del asistente** suma sus casos y su escenario en `TestFeatures/AssistantActions/`; la batería genérica prueba sola permisos, aislamiento, validación, que no escriba y el guardado único ([receta](../guides/agregar-una-accion-al-asistente.md)).
5. **Los datos de prueba** se preparan dentro de un límite real: `IUnitOfWork.ExecuteInTransactionAsync` desde un scope de la fábrica. Lo que existe solo para probar va en `TestFeatures/`, nunca en `src/`.
6. **La cancelación** es `TestContext.Current.CancellationToken`, no `CancellationToken.None`.
7. **Cobertura:** el resumen del job «Compilar y tests rápidos» trae la tabla de líneas por proyecto y el artefacto `cobertura-back`, el detalle. Mide solo Domain y Application con sus tests unitarios ([`cobertura.config`](../../tests/cobertura.config)): lo que cubre la integración figura sin cubrir. No hay umbral.
8. **Mutantes:** `node scripts/mutantes.mjs` (Stryker sobre Domain; en CI, `mutantes.yml`, semanal o a pedido) deja el informe HTML en `.local/mutantes/reports/`. Un mutante que **sobrevive** es un cambio de conducta que ningún test notó: se agrega o se afina el test, salvo que el cambio no altere nada que importe. No lo corras junto con otro build del mismo checkout.

| Qué | Dónde | Con qué |
|---|---|---|
| Regla de una entidad o value object | `Domain.UnitTests/<Área>/` | puro |
| Servicio | `Application.UnitTests/Services/<Área>/` | `ServiceFixture` (`FakeTimeProvider`, `FakeLogger` y el validador real), `FakeUnitOfWork` y repositorios falsos escritos en el test |
| Ruta, reader, RLS | `Api.IntegrationTests/<Área>/` y `Tenancy/` | `ApiFactory` (Testcontainers), `AccountJourney` u `OrganizationJourney` (registro e ingreso reales), `TenantFixture` |
| Regla de arquitectura | `ArchitectureTests/` | NetArchTest + Mono.Cecil |
### La suite de integración
- `ApiFactory` arranca con `ValidateOnBuild`: una clase que pide algo sin registrar rompe el arranque de toda la suite. Su configuración base apaga los transportes externos (correo a un pickup `.eml`, WhatsApp y Google); una fixture los sobrescribe solo de forma explícita.
- **Un solo PostgreSQL por corrida** (`Support/SharedPostgres`): cada `ApiFactory` recibe su copia de una plantilla ya migrada. Por eso una prueba nunca nombra la base `appdb` (usa `factory.DatabaseName`) y filtra por su base lo que lee de `pg_stat_activity` o `pg_locks`.
- La prueba que cambia roles del servidor o corre el bootstrap usa `ApiFactory.WithOwnServer()` u `OwnServerFixture`, y va en `DevelopmentHostTestGroup`, en serie.
- Las clases de `ApiTestGroup` corren en colecciones paralelas (`ApiTestCollectionFactory`): no comparten datos, pero sí el proceso, así que una escucha de trazas o métricas elige lo suyo por un id del escenario.
- Los códigos de los correos se leen con `Support/PickupCodeReader`, por destinatario. Las tablas de prueba del aislamiento (`Widget`, `Poster`, `Deal`) las crea `TestFeatures/Isolation/IsolationSchema.cs` con las plantillas de `RlsSql`.
- **Con la app abierta en el IDE,** `dotnet build` y `dotnet test` llevan `--artifacts-path .local/artifacts`; nunca el temporal del sistema, porque los ArchitectureTests buscan la solución subiendo desde su ensamblado.
- El E2E real del front (`npm run test:e2e:real`) recorre front, Api y una base PostgreSQL propia con Playwright, sin dobles de red, sesión, correo ni base.
## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Moq, NSubstitute o FluentAssertions | los dobles se escriben a mano y las aserciones son las de xUnit | la revisión (ningún test) |
| Tests que dependen del orden o del reloj real | fallan según la máquina y la corrida | la revisión (ningún test) |
| Una ruta de negocio sin su caso de aislamiento | una fuga entre organizaciones no la vería nadie | `RouteIsolationMatrixTests` |
| Nombrar `appdb` o leer `pg_stat_activity` o `pg_locks` sin filtrar por la base | el servidor es compartido entre colecciones | `SharedPostgresRulesTests` |
| Sustituir el recorrido Playwright real por dobles de API, sesión, correo o base | deja de probar lo que ve la persona | la revisión (ningún test) |
## Copiá de
- `Application.UnitTests/Services/Roles/RoleServiceWriteTests.cs` y `Api.IntegrationTests/Organization/RolesTests.cs`
## Lo verifica
- `BuildConfigurationTests` (E10): el CI publica la cobertura y los mutantes corren solo por semana o a pedido.
- `RouteIsolationMatrixTests` (E9): toda ruta con identificadores tiene su caso, y los de otra organización, persona u operador dan 404.
- `ExplicitRouteInventoryTests` (E1): la lista de rutas de la Api es exactamente la declarada.
- `SharedPostgresRulesTests` (E14): ninguna prueba nombra `appdb` ni lee vistas del servidor sin filtrar por su base.
- `HarnessTests` (E0): los tests nombrados en las fichas existen.
## Detalle
[backend.md §4.6](../architecture/backend-capas.md#46-tests)

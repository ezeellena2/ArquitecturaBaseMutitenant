---
title: "Tests"
sidebarTitle: "Pruebas"
icon: "flask-conical"
---

<Info>
**Regla:** TDD donde hay lógica. Cada conducta con reglas propias tiene un test en el proyecto y la carpeta equivalentes; los DTO, la documentación y las delegaciones simples no necesitan un test que repita su implementación. Antes de subir, `node scripts/tocado.mjs` corre las que toca el cambio; cuándo corre cada suite lo dice la «Forma de trabajo» del [AGENTS.md raíz](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md).
</Info>

**Cómo se elige qué prueba escribir:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Vas a cambiar algo"] -->|"No tiene lógica propia"| B["Usás la comprobación que corresponda"]
  A -->|"Tiene lógica"| C["Elegís dónde: regla, servicio, ruta o arquitectura"]
  C --> D["Escribís la prueba y la ves fallar"]
  D --> E["Programás y la repetís hasta verla en verde"]
```

## Cómo se hace
**Antes de cerrar un error**, comprobá la corrección y los lugares parecidos. Dejá una prueba que falle antes del cambio y pase después. Si puede repetirse en otra área, completá la regla y el control comunes o agregalos si faltan.

**Al crear o modificar una regla**, revisá qué test fallaría si se incumple. Reutilizalo o completá la cobertura que falte. En el mismo cambio, creá o actualizá el arnés y sus pruebas para que actúe solo sobre lo tocado. En «Lo verifica» indicá qué se comprueba y qué requiere revisión manual.

1. **Para un cambio de lógica,** mirá el test rojo por la conducta que falta, implementá y repetí ese test en verde. Para documentación o configuración sin lógica, usá la comprobación pertinente: no escribas un test que solo repita el cambio.
2. **Ubicalo según la tabla** y nombralo en inglés, como una frase: `Deleted_rows_are_hidden_from_queries_and_endpoints`.
3. **Ruta nueva.** Registrala en `ExplicitRouteInventoryTests`. Probá el éxito y los errores del contrato. Si exige autenticación, probá el 401 sin sesión. Si exige un permiso, probá el 403 sin ese permiso. Para cada identificador cubrí el 404 con datos ajenos en la matriz de aislamiento o justificá por qué el identificador queda fuera de ese caso.
4. **Una acción nueva del asistente** suma sus casos y su escenario en `TestFeatures/AssistantActions/`; la batería genérica prueba sola permisos, aislamiento, validación, que no escriba y el guardado único ([receta](/guides/agregar-una-accion-al-asistente)).
5. **Datos de integración.** Para preparar escrituras usá `IUnitOfWork.ExecuteInTransactionAsync` desde un scope de la fábrica. Los adaptadores exclusivos de prueba van en `TestFeatures/`. Las utilidades de la suite van en `Support/` y los dobles unitarios en el proyecto que los usa.
6. **Cancelación.** Propagá `TestContext.Current.CancellationToken` a las llamadas que espera el test. El [arnés del cambio](/guides/reglas-del-cambio) avisa si encuentra `CancellationToken.None` en una llamada directa con `await`. Una expresión que solo describe un trabajo o un doble sin contexto de xUnit puede necesitar otro token.
7. **Una carpeta nueva en `src/`** declara qué pruebas le corresponden en [`destinos.mjs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/tocado/destinos.mjs). Hasta entonces cada cambio ahí corre toda la integración, y `destinos.test.mjs` falla.
8. **Cobertura:** en la pasada completa, el resumen del job «Compilar y tests rápidos» trae la tabla de líneas por proyecto y el artefacto `cobertura-back`, el detalle. Mide solo Domain y Application con sus tests unitarios ([`cobertura.config`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/cobertura.config)): lo que cubre la integración figura sin cubrir. No hay umbral.
9. **Mutantes:** `node scripts/mutantes.mjs` (Stryker sobre Domain; en CI, `mutantes.yml`, semanal o a pedido) deja el informe HTML en `.local/mutantes/reports/`. Un mutante que **sobrevive** es un cambio de conducta que ningún test notó: se agrega o se afina el test, salvo que el cambio no altere nada que importe. No lo corras junto con otro build del mismo checkout.

| Qué | Dónde | Con qué |
|---|---|---|
| Regla de una entidad o value object | `Domain.UnitTests/<Área>/` | puro |
| Servicio | `Application.UnitTests/Services/<Área>/` | `ServiceFixture` (`FakeTimeProvider`, `FakeLogger` y el validador real), `FakeUnitOfWork` y repositorios falsos escritos en el test |
| Ruta, reader, RLS | `Api.IntegrationTests/<Área>/` y `Tenancy/` | `ApiFactory` (Testcontainers), `AccountJourney` u `OrganizationJourney` (registro e ingreso reales), `TenantFixture` |
| Regla de arquitectura | `ArchitectureTests/` | NetArchTest + Mono.Cecil. Las llamadas, los tipos que nombra el código y sus textos salen de `CallSites`, que recorre cada ensamblado una sola vez por corrida. Quien necesita el IL lo abre con `CallSites.OpenModule` y lo recorre con `MethodsWithBody`, que suelta cada cuerpo: retenidos, los de Infrastructure ocupan 2 GB. Por lo mismo, una regla de NetArchTest que la incluye va con `GroupedTypes` |
### La suite de integración
- `ApiFactory` arranca con `ValidateOnBuild`: una clase que pide algo sin registrar rompe el arranque de toda la suite. Su configuración base apaga los transportes externos (correo a un pickup `.eml`, WhatsApp y Google); una fixture los sobrescribe solo de forma explícita.
- **PostgreSQL compartido.** Cada `ApiFactory` recibe una copia de una plantilla ya migrada. En la PC la plantilla queda guardada en Docker (`TemplateImage`) y se vuelve a armar si cambia lo que la forma; con `ABMT_PRUEBAS_SIN_PLANTILLA=1`, o en el CI, migra siempre. En el servidor compartido usá `factory.DatabaseName` y filtrá por la base al consultar `pg_stat_activity` o `pg_locks`. Va sin autovacuum: la prueba de un plan que necesita estadísticas corre su `ANALYZE`. Las pruebas de servidor propio tienen excepciones explícitas en `SharedPostgresRulesTests`.
- La prueba que cambia roles del servidor o corre el bootstrap usa `ApiFactory.WithOwnServer()` u `OwnServerFixture`, y va en `DevelopmentHostTestGroup`, en serie. Un servidor propio corre todas las migraciones, unos 10 s en el CI. Si alcanza con una base propia usá `ApiFactory`, que la copia. Los roles del transporte salen de `SharedRabbit.EnsureRolesAsync`.
- **Estados que cambian en segundo plano.** Esperá por condición y con tope a que se conecte una copia o cambien los consumidores del broker. Si medís una sonda de `/health`, aislala con `KeepOnlyHealthCheck`. Para observar la [liberación de un archivo](/rules/archivos), retené `DeleteStoredFiles` con `SignalQueue`. Antes de entregar el mensaje comprobá su organización, el archivo y `ReleasedAtUtc`. Después verificá la ausencia en una lectura nueva. Un rechazo conserva el archivo sin ordenar su borrado.
- Las colecciones de `ApiTestGroup` comparten el proceso. Una escucha de trazas o métricas elige lo suyo por un identificador del escenario. Dentro de cada colección, varias clases comparten la fábrica y la base de prueba. Cuando simules consumir un aviso, procesá solo el identificador que devolvió la operación. Un barrido puede tomar reintentos de otro caso con un doble distinto. Para publicar formularios, pasá el `publicationId` aceptado a `IFormPublicationRunner.RunAsync`. El barrido queda privado en `FormPublicationsTests` para probar el trabajo en lote.
- Cerrá cada servidor auxiliar al terminar el caso, incluso si falla. Usá `await using` o `IAsyncDisposable` en la instancia de prueba. Si dos organizaciones comparten el servidor, lo cierra una sola vez quien lo creó. La fábrica de la colección sigue disponible para el caso siguiente.
- Los códigos de los correos se leen con `Support/PickupCodeReader`, por destinatario. Las tablas de prueba del aislamiento (`Widget`, `Poster`, `Deal`) las crea `TestFeatures/Isolation/IsolationSchema.cs` con las plantillas de `RlsSql`.
- **Con la app abierta en el IDE,** `dotnet build` y `dotnet test` llevan `--artifacts-path .local/artifacts`; nunca el temporal del sistema, porque los ArchitectureTests buscan la solución subiendo desde su ensamblado.
- El E2E real del front (`npm run test:e2e:real`) recorre front, Api y una base PostgreSQL propia con Playwright, sin dobles de API, sesión, correo ni base.
## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Moq, NSubstitute o FluentAssertions | los dobles se escriben a mano y las aserciones son las de xUnit | el arnés frena los `using` de esas bibliotecas en `tests/` |
| Omitir una prueba con `Skip` incondicional o declarar una prueba `async void` | se puede perder una falla | el arnés detecta `Fact` y `Theory` en C#. Para pruebas asincrónicas devolvé `Task` o `ValueTask` |
| Tests que dependen del orden o del reloj real | Al cambiar la ventana de una cuota, un pedido puede entrar aunque la prueba espere un rechazo. | El arnés avisa ante `Thread.Sleep` y lecturas directas del reloj en `*Tests.cs`. Revisá el orden y las esperas. Para comprobar una cuota de ventana fija, congelá el reloj del servidor de prueba hasta el rechazo y avanzalo hasta el límite para comprobar la renovación. |
| Una ruta de negocio sin su caso de aislamiento | una fuga entre organizaciones no la vería nadie | `RouteIsolationMatrixTests` |
| Fijar `appdb` en una prueba de servidor compartido o leer vistas globales sin filtrar por la base | se mezclan los datos de distintas colecciones | `SharedPostgresRulesTests` |
| Sustituir la API, sesión, correo o base del recorrido Playwright real por dobles | el flujo debe comprobar la aplicación en el entorno aislado | el arnés del front avisa por `fulfill` y `routeFromHAR`. Revisá la procedencia de los datos. Se admiten los proveedores externos simulados y los cortes para probar reintentos |
| Buscar sufijos de teléfono o identificación fiscal en todo el JSON o borrarlos globalmente | Pueden coincidir en correos, identificadores o fechas. Verificá valores completos y parciales por campo, incluso en listas. Admití solo la ruta y el valor o formato esperados. | `AssistantSnapshotPrivacyTests` reproduce la coincidencia fija y detecta la fuga incluso enmascarada en otro campo. |
## Copiá de
- `Application.UnitTests/Services/Roles/RoleServiceWriteTests.cs` y `Api.IntegrationTests/Organization/RolesTests.cs`
## Lo verifica
- `destinos.test.mjs`: toda carpeta de `src/` tiene sus pruebas de integración asignadas.
- El arnés del cambio recuerda revisar la cobertura cuando se agrega una ficha o cambian sus criterios. Quien hace el cambio comprueba que el test y el arnés detecten el incumplimiento.
- `BuildConfigurationTests`: el CI publica la cobertura y los mutantes corren solo por semana o a pedido.
- `RouteIsolationMatrixTests`: toda ruta con identificadores tiene su caso, y los de otra organización, persona u operador dan 404.
- `ExplicitRouteInventoryTests`: la lista de rutas de la Api es exactamente la declarada.
- `WhatsAppFlowDeprecationTests` comprueba que el servidor auxiliar compartido se detiene aunque falle el caso y que se conserva el error original.
- `WhatsAppWebhookTests` e `InvitationsHttpTests` comprueban el rechazo, el tiempo de espera y la renovación en el límite exacto de la ventana. En otros casos, revisá que solo cambie el reloj del servidor de prueba correspondiente.
- `SharedPostgresRulesTests` controla el nombre de la base, el filtro de las vistas del servidor y las referencias al barrido de publicaciones fuera de `FormPublicationsTests`, incluso en utilidades. En los demás consumidores se revisa que cada aviso use su identificador. `WhatsAppFlowBindingsTests` comprueba que publicar con otro cliente deja intacta una verificación vencida de otra organización.
- `CallSitesTests`: la lectura compartida del IL no mezcla nombres entre métodos y `GroupedTypes` encuentra lo mismo que NetArchTest. Que un lector nuevo suelte cada cuerpo se mira en la revisión.
- `calidad.test.mjs` verifica los avisos de `pruebas.mjs` sobre sufijos sensibles en el JSON completo, `Assert.Equal` con `ConsumerCountAsync` y aserciones modificadas de `ReleasedAtUtc` con `SingleAsync` sin cola controlada. Revisá a mano los nombres, los auxiliares y el orden de entrega. `StoredFileLifecycleTests` comprueba la liberación y el consumo.
- `HarnessTests`: los tests nombrados en las fichas existen.
## Detalle
[backend.md §4.6](/architecture/backend-capas#46-tests)

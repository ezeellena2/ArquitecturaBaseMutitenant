# ArquitecturaBaseMultitenant: reglas para agentes
**Tickets KAN individuales, para cualquier agente.** Antes de tomar o editar, leé la [guía única de tickets](.agents/skills/ticket/SKILL.md) y ejecutá desde el back `node scripts/arneses/coordinador/ticket.mjs preparar KAN-<n>`. Seguí la reserva, la revisión del cambio y la verificación de esa guía. Si una copia local difiere, manda la versionada. [Comandos y límites](scripts/arneses/README.md#flujo-de-un-ticket).

Versión multitenant **B2B + B2C** de `../ArquitecturaBase`, como Mercado Libre y para cualquier tipo de negocio: una persona tiene una sola cuenta con dos accesos que no se mezclan, **como persona** (B2C) y **como empresa** (B2B); cada organización puede tener su página pública en un subdominio, y las personas interactúan con ella. La plantilla trae los accesos y la mecánica; no trae módulos de negocio. Usa .NET 10, Aspire 13.6 y PostgreSQL. El front vive en `../ArquitecturaBaseMutitenantFront`. Este archivo es el índice de reglas.

Las reglas que mandan están en este archivo y en las fichas de [`docs/rules/`](docs/rules/README.md). El panorama de la arquitectura está en dos documentos:
- [`docs/architecture/backend.md`](docs/architecture/backend.md): capas, patrones y carpetas;
- [`docs/architecture/multitenancy.md`](docs/architecture/multitenancy.md): organizaciones, empresas y aislamiento.

Cada área tiene su ficha funcional en `docs/features/`, como [Identidad e ingreso](docs/features/identidad.md). El área de referencia para copiar código es Roles ([Roles y permisos](docs/features/roles.md)). Leé la ficha del área antes de cambiar su conducta o sus límites.

Las decisiones están en [`docs/decisions/README.md`](docs/decisions/README.md) y el plan en [`docs/plans/2026-09-27-plan-de-desarrollo.md`](docs/plans/2026-09-27-plan-de-desarrollo.md).

## Antes de escribir código: el arnés

**No inventes.** Para cada tema hay una ficha en [`docs/rules/`](docs/rules/README.md), con la regla, cómo se hace, qué está prohibido, el archivo real que hay que copiar y el test que te va a frenar. Cada carpeta de código tiene además un `AGENTS.md` corto que dice qué va ahí y qué fichas leer. Cómo funciona: [`docs/architecture/arnes.md`](docs/architecture/arnes.md). Antes de crear un helper o método `private` para parsear, normalizar, validar o paginar, buscá en `Domain/ValueObjects/`, `Domain/Common/`, `Application/Common/` e `Infrastructure/` si ya existe una pieza compartida; si hace falta en dos áreas o módulos, se centraliza en esa capa común (nunca llamando helpers estáticos entre `*Service` ni validando en `Api/Contracts` o controllers). Una copia de 100 tokens en `src/` rompe `DuplicateCodeTests` ([duplicacion](docs/rules/duplicacion.md)).

| Si vas a… | Leé |
|---|---|
| guardar algo en la base | [guardado](docs/rules/guardado.md) |
| devolver un error o validar | [result-y-errores](docs/rules/result-y-errores.md), [validacion](docs/rules/validacion.md) |
| usar una fecha u hora | [fechas-y-zonas](docs/rules/fechas-y-zonas.md) |
| usar una moneda, un país, una zona horaria, una cultura o un tipo de identificación fiscal | [datos-de-referencia](docs/rules/datos-de-referencia.md) (nunca una lista en el código) |
| usar un monto, decimal o porcentaje | [numeros-y-moneda](docs/rules/numeros-y-moneda.md) |
| hacer un listado o consulta sobre datos que crecen | [paginado-y-busqueda](docs/rules/paginado-y-busqueda.md), [rendimiento](docs/rules/rendimiento.md) |
| guardar o validar un teléfono | [telefonos](docs/rules/telefonos.md) |
| recibir un correo, un CUIT o DNI, o un texto libre | [emails](docs/rules/emails.md), [identificacion-fiscal](docs/rules/identificacion-fiscal.md), [textos-libres](docs/rules/textos-libres.md) |
| hacer una pantalla que edita algo | [concurrencia](docs/rules/concurrencia.md) |
| crear, adaptar o comparar lienzos, tableros y marcas del front | [skill de Diseño](.agents/skills/diseno-multitenant/SKILL.md) y Estudio local del front |
| programar un trabajo de fondo (worker) | [trabajos-de-fondo](docs/rules/trabajos-de-fondo.md), [concurrencia](docs/rules/concurrencia.md), [multitenancy](docs/rules/multitenancy.md) |
| hacer un `POST` que crea o envía | [idempotencia](docs/rules/idempotencia.md) |
| agregar una funcionalidad vendible u opcional | [modulos-habilitados](docs/rules/modulos-habilitados.md) |
| tocar el registro, la cuenta o datos personales | [datos-personales](docs/rules/datos-personales.md) |
| mostrar un texto al usuario | [textos-y-traducciones](docs/rules/textos-y-traducciones.md) |
| crear una entidad o una tabla | [persistencia-ef](docs/rules/persistencia-ef.md), [multitenancy](docs/rules/multitenancy.md), [auditoria](docs/rules/auditoria.md), [migracion](docs/guides/migracion.md) (dos versiones conviven) |
| definir dónde se guarda un dato o agregar un módulo | [persistencia y ubicación](docs/rules/persistencia-ef.md), [ADR 0081](docs/decisions/0081-almacenamiento-hibrido.md) y [E10-H](docs/plans/2026-12-12-etapa-10-almacenamiento-hibrido.md) (implementación pendiente) |
| cachear un dato o cambiar uno cacheado | [cache](docs/rules/cache.md) (Redis con generaciones; nunca invalidar a mano) |
| limitar pedidos o declarar la cuota de una ruta | [cuotas](docs/rules/cuotas.md) (trece perfiles cerrados; nunca un limitador por proceso) |
| subir, guardar o mostrar un archivo | [archivos](docs/rules/archivos.md) (un solo registro en `StoredFiles`; el módulo guarda solo el vínculo, [ADR 0075](docs/decisions/0075-archivos-en-el-nucleo.md)) |
| exponer una ruta | [api-http](docs/rules/api-http.md), [permisos](docs/rules/permisos.md) |
| loguear | [logs](docs/rules/logs.md) |
| tocar WhatsApp u otro módulo | [modulos](docs/rules/modulos.md); un mensaje nuevo por WhatsApp: [plantillas](docs/operations/whatsapp-plantillas.md); probarlo de punta a punta: [e2e-whatsapp](docs/guides/e2e-whatsapp.md) |
| configurar Google, Gmail o WhatsApp, o cargar secretos | [configuracion](docs/despliegue/README.md) (nunca un secreto en el repo) |
| poner un tope, un plazo, un cupo o un valor por defecto de negocio | [reglas de negocio en pantalla](docs/despliegue/en-pantalla.md) (nunca fijo en el código ni en `appsettings`) |
| escribir tests | [tests](docs/rules/tests.md) |
| crear un servicio, un helper, un puerto o un controller | [capas-y-flujo](docs/rules/capas-y-flujo.md) (la lista cerrada de sufijos de los helpers) |
| copiar un bloque o repetir una lógica que ya existe | [duplicacion](docs/rules/duplicacion.md) (las piezas compartidas y la línea base de copias, que solo baja) |
| agregar un área completa | [agregar-un-area](docs/guides/agregar-un-area.md) |
| que la IA cree, edite, elimine, arme reportes o se exponga por MCP (E14–E25) | [agregar-una-accion-al-asistente](docs/guides/agregar-una-accion-al-asistente.md) ([ADR 0068](docs/decisions/0068-acciones-del-asistente.md), [ADR 0074](docs/decisions/0074-ia-integral-reportes-y-mcp.md)), skill [`/arquitectura-ia`](.agents/skills/arquitectura-ia/SKILL.md) |
| entender cómo funciona un área o un caso | skill [`/explicar`](.agents/skills/explicar/SKILL.md) (lee la ficha y el código en el momento) |
| planificar o programar una etapa (back y front en paralelo, desde la E8) | [etapa-en-paralelo](docs/guides/etapa-en-paralelo.md), skill [`/plan-etapa`](.agents/skills/plan-etapa/SKILL.md) |
| programar una etapa con agentes y verificarla | [conducir-una-etapa](docs/guides/conducir-una-etapa.md) (el workflow `etapa` hasta «Código listo», directo con `modo: 'todo'`, y `verificar-etapa` hasta «Verificada») |
| verificar una etapa o la prueba integral del cierre del bloque | skills [`/puerta`](.agents/skills/puerta/SKILL.md) y [`/recorrido`](.agents/skills/recorrido/SKILL.md) |
| sacar, revisar o mergear un PR desde el checkout compartido, o entender por qué falló su CI | skill [`/pr`](.agents/skills/pr/SKILL.md) (rama con índice temporal, prueba en una copia, revisión a fondo, `main` local al día sin pisar a nadie) |
| revisar la arquitectura de un desarrollo terminado | [revisar-arquitectura](docs/guides/revisar-arquitectura.md) ([ADR 0059](docs/decisions/0059-revision-de-arquitectura.md)) |
| crear un documento o saber si uno quedó viejo | [documentacion](docs/rules/documentacion.md) |
| correr o crear un arnés ejecutable (realinear docs, programar una rutina) | [scripts/arneses/README.md](scripts/arneses/README.md), [agregar-un-arnes](docs/guides/agregar-un-arnes.md) |

El inventario de todos los estándares transversales (los definidos y los propuestos) está en [`docs/architecture/estandares.md`](docs/architecture/estandares.md). Si una regla no está escrita: **copiá cómo lo resuelve ArquitecturaBase** (`../ArquitecturaBase`, `../ArquitecturaBaseFront`); si tampoco está ahí, **decidí vos lo más simple y coherente con estos docs, anotalo en una línea del plan de la etapa y seguí**. Frená y preguntá **solo** si la decisión cambia el producto (qué ve o puede hacer un usuario, una pantalla del lienzo, el modelo de accesos) o contradice una regla escrita. Una duda técnica menor nunca frena una etapa. **Una excepción a una regla escrita** vale solo si es lo más robusto y correcto, acotada y escrita (enmienda en la ficha o nota en el plan), nunca por comodidad ni para cambiar una decisión de diseño ya confirmada (traspaso 15). Una convención transversal nueva se agrega a la ficha y se verifica con un test pertinente, existente o nuevo; una decisión local queda en la feature o el informe, con test de conducta si agrega lógica.

## Forma de trabajo
- Commits chicos, en español, con conventional commits. **Commitear cada cambio coherente y verificado**; los pasos internos de una tarea no requieren commits separados. No acumular trabajo terminado sin commitear.
- **Todo en `main`, también la puerta** (pedido del usuario, «fundamental», traspaso 10, 2026-11-07): sin ramas ni worktrees, ni siquiera temporales. **main local y GitHub van siempre juntos** (pedido del 13/12, después de que main estuvo días en rojo con 11 commits sin subir): cada commit en main se sube solo y el CI corre sobre cada uno; antes de empezar un desarrollo, un ticket o un PR se trae GitHub; si el CI de main falla, se abre el issue «main en rojo» y lo arregla quien lo rompió antes de seguir. Lo hacen los hooks y la tarea de [`scripts/hooks`](scripts/hooks/README.md) (`pwsh scripts/hooks/instalar.ps1`, una vez por clon). **Excepción para tickets individuales de Jira tomados de «To Do» (2026-11-28):** se trabajan estrictamente de a uno por vez, sin commitear directo a `main`, y se avisa al usuario con la lista exacta de rutas tocadas para que Claude Code cree la rama, abra el PR y lo revise con **Claude Ship** (ver [`.agents/skills/ticket/SKILL.md`](.agents/skills/ticket/SKILL.md)). Varias sesiones trabajan a la vez en el mismo checkout: cada una commitea solo lo suyo (`git commit -- <rutas>`, o su fragmento en el índice), y nunca hace stash, reset, cambio de rama ni revierte lo de otra. Un commit se arma sobre el `HEAD` del momento: `git commit -- <rutas>` lo hace solo; un índice propio se arma con `git read-tree HEAD` justo antes, y `git update-ref` recibe el `HEAD` viejo, así falla si otro commiteó en el medio (en ArquitecturaBase un commit armado sobre una copia vieja deshizo 34 archivos). Si el checkout no compila por el trabajo a medias de otra sesión, se prueba en una copia de `HEAD` dentro de `.local/`, que se borra al terminar (allá las copias llenaron el disco con 387 GB). Con la app levantada, ninguna sesión edita el `src` del front: Vite le recarga la página al usuario y le borra lo que no guardó.
- **Con el usuario** (traspaso 10): **las pruebas en el navegador las hace el agente** (pedido del 2026-11-25): usa el Chrome del usuario, que ya tiene abierto WhatsApp Web, y hace cada clic y cada carga de cada paso; al usuario no se le pide hacer en la página nada que pueda hacer el agente. Se conecta a ese Chrome con la extensión de Claude en Chrome (`/chrome` en Claude Code) y habla con el bot en esa misma pestaña de WhatsApp Web, sin pedir otro QR. Solo si esa conexión no está, levanta un Chrome con Playwright y lo avisa. Fuera del navegador, nada de manejar su PC (computer use o escritorio remoto), y se le avisa de cualquier efecto visible en su pantalla. Ninguna clave real pasa por un agente: la pega él en la pantalla de configuración. Para decidir: pocas opciones, la recomendada primero y una captura o un tablero antes. Las corridas largas, con la PC despierta: Docker no se recupera de una suspensión. Los videos que manda se miran por cuadros y con una transcripción local. Pierde el hilo de lo pendiente: se le recuerda desde la [hoja de ruta](docs/plans/2026-09-27-plan-de-desarrollo.md).
- **Sesiones y cupo** (traspaso 15). Tres o cuatro chats programando a la vez; no se abren sesiones en paralelo salvo que el usuario lo pida, y un chat quieto se archiva solo con su visto bueno. Una tarea de más de unos 80 pasos sigue con un subagente nuevo, porque cada paso relee todo y uno corto gasta mucho menos ([ADR 0071](docs/decisions/0071-conductor-en-carriles.md)), y las correcciones de una revisión van a uno nuevo, no al que programó. **El cupo de la semana** se mira antes de empezar: con 85 % se escribe lo que falta, tarea por tarea, y con 95 % no se empieza nada nuevo; una revisión se planifica con su costo medido.
- **Un «terminado» se comprueba contra el código,** no contra los commits ni el reporte de un chat. Al listar lo que falta, se separa lo que el usuario decidió de lo que solo propone un plan.
- **Advertencias** (traspaso 15): la PC cargada parece un bug (tests que vencen, timeouts de Redis): antes de culpar al código se miran los procesos y las corridas de otras sesiones. Una corrida con un proveedor real (IA, Meta) pide el visto bueno del usuario y la máquina sin suites del back. Si la app de Claude o Windows se reinician (una actualización, a la noche), las corridas en segundo plano mueren sin avisar y hay que retomarlas. **Con varias sesiones a la vez** (traspaso 18): una corrida pesada por vez (compilar la solución, una suite entera, la integración, el front entero, la corrida visual o un arnés; los carriles del back del conductor compilan cada uno en su copia de `.local/copias/` y su integración espera turno en la fila pesada de `carril.mjs`), sin esperar una respuesta en la consola (`npx --yes`) y cortada si queda quieta; dos desarrollos que generan migraciones las regeneran una encima de la otra, en el orden en que entran, y corren el test que compara el modelo con el snapshot; sacar una clave de `appsettings` y reconstruir la app van juntos, igual que un campo nuevo del contrato y su lector en el front.
- TDD donde hay lógica: test dirigido rojo → verde. **Código primero** (pedido del usuario del 2026-11-26; cambia el del traspaso 10 y la integración por carril): cada tarea termina con su test dirigido y el build de la solución (en el front, `tsc -b` y el lint de lo que tocó), para que `main` siempre compile, y nada más. Antes de cada commit, quien programa revisa lo suyo con las listas de los tres cazadores de bugs de la revisión (pedido del usuario del 2026-11-28). Los tests rápidos enteros, la integración y la seguridad corren una vez, con todo el código de la etapa terminado: en la revisión del código listo, que corre la solución completa (`dotnet build` sin advertencias y `dotnet test` con Docker) y el front entero, y en CI. Cada tarea corre su test dirigido aunque sea de integración, y quien corrige un hallazgo corre solo su prueba. Apagar Aspire con `aspire stop` si se levantó.
- Una pantalla nueva del front se dibuja antes de programarse, y el usuario aprueba el tablero en el lienzo. **Desde la Etapa 7 se programa directo** (pedido del usuario, 2026-10-07):
  - tests donde importan;
  - sin visto bueno por pantalla ni capturas en cada avance;
  - **dos hitos por etapa,** «Código listo» y «Verificada» (2026-11-27, abajo);
  - **una prueba integral con el usuario al cerrar el bloque E12–E25** (pedido del 2026-11-18), como pasada final, además de los dos hitos de cada etapa: cada chat termina todo lo que se le pidió, back y front; al final se recorre todo de punta a punta: el agente hace los clics con Playwright, y el usuario mira y manda capturas. Lo que encuentre se arregla en el momento solo si bloquea; lo demás va a una lista para después.

  Desde la Etapa 8, el back y el front van en paralelo, con el contrato primero ([etapa-en-paralelo](docs/guides/etapa-en-paralelo.md)).
- **Velocidad y cierre liviano** (pedido explícito del usuario, 2026-10-11). Las etapas que quedan tienen que salir mucho más rápido que la 8 y la 8b. Esas dos se programaron en dos días y tardaron otros tantos en cerrarse, por verificar y documentar de más. **El trabajo es programar**; la calidad la cuidan las reglas de abajo y sus tests, no las actas.
  - **Cada verificación pasa completa una sola vez.** Las suites de cada repo corren enteras una vez por etapa, en la revisión del código listo; el contrato, el E2E real, la galería y el recorrido de los pasos de la etapa (`--etapa=<clave>`), una vez por etapa, en su verificación, y otra en la prueba integral del bloque, donde el recorrido corre entero (pedido del usuario del 2026-11-28: el entero, en los dos anchos y repetido después de los arreglos, se llevaba más de dos horas de cada verificación). Lo que falla va a los arreglos, que corren solo su test dirigido y el build. No se repite todo al final ni se arma un corte nuevo por cada arreglo.
  - **Planes cortos.** Un plan de etapa tiene unas 4.000 palabras como mucho: contrato, tareas con sus archivos y tests, y el texto para cada chat. No lleva historial.
  - **Sin actas.** El estado de un plan es una tabla de tareas (hecha o pendiente), y el del cierre, otra tabla corta. No se registra cada corrida ni se commitea documentación por cada paso. La documentación se toca cuando cambia una regla, un contrato o una decisión.
  - **Lo técnico lo decide quien programa, y lo avisa después.** Entran ahí los cambios de contrato que no cambian lo que una persona ve o puede hacer, los arreglos de scripts y de datos de prueba, y fusionar la propia documentación ya verificada. Al usuario se le pregunta solo lo de producto.
  - **Lo que no se hace** (en la puerta de la 8 hubo 177 corridas y 558 archivos de evidencia):
    - revisiones por tarea o por arreglo, ni verificadores aparte: la revisión va una vez, en el código listo (abajo), y el único verificador es el de las pantallas contra el tablero, en la verificación;
    - repetir un test que ya pasó, ni corridas «de estabilidad»: un test que se pasó de tiempo se corre solo una vez más, aislado;
    - guardar evidencia (recibos, hashes, logs de diagnóstico): las salidas quedan en `.local/` y en el plan va solo la tabla final;
    - recapturar pantallas de antes: la galería es solo de las nuevas o cambiadas en la etapa;
    - probar el retiro de un módulo en varias variantes: va una vez, en la etapa de ese módulo, con la base vacía (build, tests e ingreso);
    - worktrees, ramas o etiquetas, tampoco para los tests enteros: corren en copias de `HEAD` dentro de `.local/`.
  - **Una etapa tiene dos hitos,** que se avisan por separado (pedido del usuario del 2026-11-27; cambia la puerta y la revisión del 2026-11-26). **«Código listo»** lo deja el conductor (`etapa.js`) con todo el código terminado, en cuatro pasos:
    - **revisión, todo a la vez, con unos 10 agentes:** un revisor de reglas por repo tocado, con las fichas de `docs/rules/` que tocan sus archivos (salvo las que controla entera un test), que busca solo lo que tiene efecto; tres cazadores de bugs que siempre corren («Lo que se rompe al usarlo», «Entradas hostiles e ingreso» y «Volumen y escala»), cada hallazgo con los pasos de una persona; «Arquitectura, clean code y SOLID» y «Lo que no está en la spec»; uno adversarial por cada tema de riesgo tocado (datos; permisos; efectos: Meta, correo, archivos o IA; aislamiento: RLS, `ITenantScope`, trabajos de fondo, caché y cuotas); y los tests enteros con los detectores;
    - **arreglos:** un agente por repo comprueba cada hallazgo, sin repetidos, descarta lo que no es real y arregla lo demás con su test;
    - **una última revisión** del diff entero: lo chico lo arregla, lo demás va al backlog, sin otra ronda;
    - **cierre y commit:** la spec cerrada, el plan retirado, la hoja de ruta y su sección de verificación al backlog.

    **«Verificada»** lo da `verificar-etapa.js`: el contrato, el E2E real, la galería contra los tableros y el recorrido de esa etapa, sobre una copia de su corte, mientras la siguiente se programa en `main`; los arreglos entran en `main`, con su dueño. Así se encadenan: E12 código → (verificación E12 ∥ código E13) → (verificación E13 ∥ código E14)… Ningún revisor recibe la conclusión de quien programó. Las etapas que salen juntas se revisan y cierran una vez.

## Reglas que no se negocian
1. **Capas:** Domain ← Application ← Infrastructure; Api compone. El recorrido es `Controllers → I<X>Service → <X>Service → I<X>Repository/I<X>Reader/Integrations → Infrastructure` (un mensaje lo consume un `I<X>Service` con `IQueuedMessageConsumer<T>` y Wolverine solo ve el adaptador de la base en Infrastructure: no es un handler ni CQRS). Sin handlers ni CQRS con `ICommand`, sin repositorio genérico, sin Minimal APIs de negocio, sin Scrutor ni AutoMapper.
2. **Una sola forma de guardar:** `IUnitOfWork.ExecuteInTransactionAsync(work, CommitPolicy, ct)`, una vez por cada método público que escribe. Se valida afuera; adentro van locks → lecturas → reglas → escrituras; después del commit, caché y logs.
3. **Result:** las reglas de negocio devuelven `Result`/`Result<T>` con errores de `<Entidad>Errors` y código `Area.Entidad.Motivo`. Las excepciones son solo para bugs. Toda respuesta de error es ProblemDetails con `code` y `traceId`.
4. **Accesos y tenant (B2C + B2B):** una cuenta, dos accesos (`access=consumer|business`) más `platform`. Una persona B2C nunca crea empresas. El tenant sale solo del claim `tenant_id`; el subdominio resuelve solo lo público. Todo dato se clasifica: privado (`ITenantOwned`, `tenant`), público (`IPublishedByBusiness`, `public_site`) o compartido (`IConsumerBusinessShared`, `engagement`), con su helper RLS. Nunca se setean a mano las columnas de tenant ni se ignoran filtros fuera de la lista blanca. Las rutas declaran `[Access(...)]` o `[PublicSite]` (solo el subdominio de una organización publicada); las anónimas del dominio principal (ingreso, registro, invitación, legales, contacto, directorio, webhooks) llevan solo `[AllowAnonymous]` y su controller va en la lista explícita de `AccessDeclarationTests`. Un recurso ajeno responde 404 ([multitenancy](docs/rules/multitenancy.md)).
5. **Plataforma:** entra a una organización solo con `ITenantScope.Enter(tenantId)`, después de autorizar y de registrar el `SecurityEvent`, y nunca con una transacción abierta. La cuenta de un operador es exclusiva de Plataforma, con permisos individuales y sin roles: no tiene perfiles de persona ni entra a una organización ([ADR 0042](docs/decisions/0042-operadores-de-plataforma.md)).
6. **Permisos, no roles:** `[HasPermission]`, `[HasCompanyPermission]` o `[HasPlatformPermission]`. Un permiso nuevo va en el catálogo, en `Permissions.resx` y `.en.resx`, y en el seed de los roles de sistema.
7. **Tiempo:** `TimeProvider` inyectado, `DateTime` UTC con sufijo `Utc`, `DateOnly` para fechas civiles, ISO con `Z`. `BannedSymbols.txt` rompe el build.
8. **Datos y formatos:** montos siempre como `Money` (monto + moneda ISO); `decimal` y nunca `double`; porcentajes como fracción; `null` para "sin dato"; redondeo `AwayFromZero` en el backend, salvo los cálculos de un formulario, que redondean al par ([numeros-y-moneda](docs/rules/numeros-y-moneda.md)). Lo que ve un usuario en correos y WhatsApp se formatea solo con `DisplayFormatter`, con cultura y zona explícitas ([backend.md §18](docs/architecture/backend.md#18-representación-y-formato-de-datos-unificado)).
9. **Textos:** todo lo que ve el usuario sale de resources, en es y en (`ResourceParityTests`). Español rioplatense con voseo. "Tenant" nunca en pantalla: se dice "Organización".
10. **Logs:** `[LoggerMessage]` siempre; cada método público de un servicio va envuelto en `OperationLog.RunAsync`. Nunca se registran códigos, tokens, enlaces, emails ni teléfonos completos.
11. **Build:** `TreatWarningsAsErrors`. Las versiones van solo en `Directory.Packages.props`. Los secretos van en user-secrets o variables de entorno.
12. **Varias copias y dos versiones:** la Api corre en varias copias que atienden a todas las organizaciones, y en cada despliegue conviven dos versiones. Se agrega antes de borrar, y un valor nuevo se lee un despliegue antes de escribirse ([ADR 0060](docs/decisions/0060-dos-versiones-conviven.md), [migración](docs/guides/migracion.md#convivencia-de-versiones)). Cada trabajo de fondo que borra o avisa corre una vez entre copias ([concurrencia](docs/rules/concurrencia.md)).

## Dónde va cada cosa

| Pieza | Carpeta |
|---|---|
| Controller / contrato HTTP | `Api/Controllers/<Área>/` · `Api/Contracts/<Área>/` |
| Adaptador de la petición | `Api/RequestContext/`, `Api/Tenancy/` |
| Interfaz de servicio | `Application/Interfaces/Services/` |
| Servicio y helpers (un sufijo de la lista cerrada de [capas-y-flujo](docs/rules/capas-y-flujo.md)) | `Application/Services/<Área>/` |
| Repositorio, reader, `IUnitOfWork`, `ITenantScope` | `Application/Interfaces/Persistence/` |
| Puerto externo | `Application/Interfaces/Integrations/<Tema>/` |
| Modelos / validadores / opciones | `Application/Models/<Área>/` · `Application/Validation/<Área>/` · `Application/Configuration/<Área>/` |
| Textos | `Application/Resources/*.resx` + `.en.resx` |
| Entidad y errores | `Domain/<Área>/` |
| Permisos | `Domain/Authorization/Permissions.cs` (organización y empresa), `PersonalPermissions.cs`, `PlatformPermissions.cs` |
| EF: repositorio / reader / configuración / migración | `Infrastructure/Persistence/{Repositories,Readers,Configurations/<Esquema>,Migrations}/` |
| Adaptador técnico o worker | `Infrastructure/<Tema>/` |
| Módulo quitable (WhatsApp, E8) | `Domain/WhatsApp/` y `Modules/WhatsApp/` en Application, Infrastructure y Api (E8); se enchufa por puertos del núcleo; el núcleo nunca referencia `*.Modules.*` |
| Módulo Formularios (E12, [Formularios](docs/features/formularios.md)) | `Domain/Forms/` y `Modules/Forms/` en Application, Infrastructure y Api; habla con WhatsApp solo por puertos del núcleo (`IStructuredContactSource`) y el núcleo nunca referencia `*.Modules.Forms` |
| Receta paso a paso | `docs/guides/` (agregar un área, permiso nuevo, migración, prefijo de backend, quitar WhatsApp) |
| Registro DI | `DependencyInjection.cs` o `*Registration.cs` de la capa dueña |
| Tests | `tests/<Proyecto>/<Área>/`; los de aislamiento, en `Api.IntegrationTests/Tenancy/` |
| Decisión | `docs/decisions/NNNN-*.md` + índice |

## Comandos
- `dotnet build ArquitecturaBaseMultitenant.slnx`
- `dotnet test`, o `dotnet test --project tests/<P>/<P>.csproj -- --filter-class "<Clase>"`
- `aspire run` / `aspire stop`
- `node scripts/arneses/arnes.mjs realinear-docs --detectar` (0 tokens). Sin `--detectar`, el arnés completo trabaja en una copia de `HEAD` en `.local/arneses/copias/`, sin ramas ni worktrees, y `--fusionar` trae su commit con `--ff-only`. Tests: `node --test "scripts/arneses/**/*.test.mjs"`.
- `node scripts/arneses/arnes.mjs alinear-etapas --detectar` (0 tokens): dice qué etapa que falta programar no está completa o no está alineada.
- `node scripts/arneses/arnes.mjs estado-docs --detectar` (0 tokens): dice qué documentos quedaron viejos, terminaron o están fuera de formato.
- `node scripts/arneses/arnes.mjs conformidad --detectar --plan <plan>` (0 tokens): dice qué sumaron los commits de la etapa que su spec no nombra.
- Migración: ver [backend.md §9](docs/architecture/backend.md#9-persistencia).

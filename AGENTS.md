# ArquitecturaBaseMultitenant: reglas para agentes
**Tickets KAN individuales, para cualquier agente.** Antes de tomar o editar, leé la [guía única de tickets](.agents/skills/ticket/SKILL.md) y ejecutá desde el back `node scripts/arneses/coordinador/ticket.mjs preparar KAN-<n>`. Seguí la reserva, la revisión del cambio y la verificación de esa guía. Si una copia local difiere, manda la versionada. [Comandos y límites](scripts/arneses/README.md#flujo-de-un-ticket).

Plantilla multitenant **B2B + B2C** de `../ArquitecturaBase` para cualquier negocio, sin módulos de negocio. Cada persona tiene una sola cuenta con dos accesos separados, como persona (B2C) y como empresa (B2B). Cada organización puede tener un subdominio público para interactuar con las personas. Usa .NET 10, Aspire 13.6 y PostgreSQL. Front en `../ArquitecturaBaseMutitenantFront`.

Rigen este índice y las [fichas de reglas](docs/rules/README.md). Consultá [capas, patrones y carpetas](docs/architecture/backend.md), [organizaciones, empresas y aislamiento](docs/architecture/multitenancy.md), [decisiones](docs/decisions/README.md) y [plan](docs/plans/plan-de-desarrollo.md).

**Documentación.** `docs/` se cambia como el código: [en tu copia y por PR](#forma-de-trabajo). Para planes y especificaciones, empezá por el [índice por área](docs/plans/README.md). Las pruebas y las salidas van a `.local/`.

Antes de cambiar la conducta o los límites de un área, leé su ficha en `docs/features/`, como [Identidad e ingreso](docs/features/identidad.md). Para copiar código, usá como referencia [Roles y permisos](docs/features/roles.md).

## Antes de escribir código: el arnés
**Identidad por canal.** Toda operación en nombre de una persona exige su cuenta registrada, autenticada y autorizada. El canal solo puede restringir los permisos vigentes. Revalidá antes de descubrir, ejecutar y entregar, incluso si la operación ya estaba en curso. El teléfono, el modelo y la clave del proveedor no otorgan permisos. [Regla y matriz por operación](docs/guides/nuevo-desarrollo.md#matriz-por-operación).

**[Regla del asistente contextual](docs/rules/capas-y-flujo.md).** Toda funcionalidad debe poder descubrirse, entenderse y utilizarse mediante el Asistente, por voz o texto, con el contexto de la tarea, los permisos vigentes y los canales habilitados. Agregar una función o conectar una herramienta compatible no debe requerir reprogramar el agente. Revisá la matriz por operación y las exclusiones antes de planificar y al cerrar.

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
| programar un worker | [trabajos-de-fondo](docs/rules/trabajos-de-fondo.md) (eventos nuevos por RabbitMQ, sin sondear pendientes), [concurrencia](docs/rules/concurrencia.md), [multitenancy](docs/rules/multitenancy.md) |
| hacer un `POST` que crea o envía | [idempotencia](docs/rules/idempotencia.md) |
| agregar una funcionalidad vendible u opcional | [modulos-habilitados](docs/rules/modulos-habilitados.md) |
| tocar el registro, la cuenta o datos personales | [datos-personales](docs/rules/datos-personales.md) |
| mostrar un texto al usuario | [textos-y-traducciones](docs/rules/textos-y-traducciones.md) |
| crear una entidad o una tabla | [persistencia-ef](docs/rules/persistencia-ef.md), [multitenancy](docs/rules/multitenancy.md), [auditoria](docs/rules/auditoria.md), [migracion](docs/guides/migracion.md) (dos versiones conviven) |
| definir dónde se guarda un dato o agregar un módulo | [persistencia y ubicación](docs/rules/persistencia-ef.md), [ADR 0081](docs/decisions/0081-almacenamiento-hibrido.md) y [E10-H](docs/plans/almacenamiento/10-almacenamiento-hibrido/plan.md) (implementación pendiente) |
| usar Redis o cambiar un dato cacheado | [cache](docs/rules/cache.md) (generaciones, caída parcial y recuperación entre réplicas, sin invalidar a mano) |
| limitar pedidos o declarar la cuota de una ruta | [cuotas](docs/rules/cuotas.md) (trece perfiles cerrados; nunca un limitador por proceso) |
| subir, guardar o mostrar un archivo | [archivos](docs/rules/archivos.md) (un solo registro en `StoredFiles`; el módulo guarda solo el vínculo, [ADR 0075](docs/decisions/0075-archivos-en-el-nucleo.md)) |
| exponer una ruta | [api-http](docs/rules/api-http.md), [permisos](docs/rules/permisos.md) |
| loguear | [logs](docs/rules/logs.md) |
| tocar WhatsApp u otro módulo | [modulos](docs/rules/modulos.md); un mensaje nuevo por WhatsApp: [plantillas](docs/operations/whatsapp-plantillas.md); probarlo de punta a punta: [e2e-whatsapp](docs/guides/e2e-whatsapp.md) |
| configurar Google, Gmail o WhatsApp, o cargar secretos | [configuracion](docs/despliegue/README.md) (nunca un secreto en el repo) |
| poner un tope, un plazo, un cupo o un valor por defecto de negocio | [reglas de negocio en pantalla](docs/despliegue/en-pantalla.md) (nunca fijo en el código ni en `appsettings`) |
| escribir tests | [tests](docs/rules/tests.md) |
| crear una clase: un servicio, un helper, un puerto, un controller u otra | [capas-y-flujo](docs/rules/capas-y-flujo.md) (la lista cerrada de sufijos de los helpers y el resumen que lleva arriba cada archivo) |
| copiar un bloque o repetir una lógica que ya existe | [duplicacion](docs/rules/duplicacion.md) (las piezas compartidas y la línea base de copias, que solo baja) |
| empezar una funcionalidad, integración, módulo o traspaso | usá [nuevo-desarrollo](.agents/skills/nuevo-desarrollo/SKILL.md) (spec, matriz de permisos, Asistente, reportes y MCP, pruebas y ficha funcional) y, para un área, [agregar-un-area](docs/guides/agregar-un-area.md) |
| que la IA cree, edite, elimine, arme reportes o se exponga por MCP (E14–E25) | [agregar-una-accion-al-asistente](docs/guides/agregar-una-accion-al-asistente.md) ([ADR 0068](docs/decisions/0068-acciones-del-asistente.md), [ADR 0074](docs/decisions/0074-ia-integral-reportes-y-mcp.md)), skill [`/arquitectura-ia`](.agents/skills/arquitectura-ia/SKILL.md) |
| entender cómo funciona un área o un caso | skill [`/explicar`](.agents/skills/explicar/SKILL.md) (lee la ficha y el código en el momento) |
| elegir arquitectura, infraestructura o librerías antes de fijar un contrato | [evaluar-alternativas](.agents/skills/evaluar-alternativas/SKILL.md). Antes de editar cada tarea cruzá los archivos con las fichas, el ejemplo y la prueba del riesgo. Reusá decisiones vigentes. |
| planificar o programar una etapa (back y front en paralelo, desde la E8) | [etapa-en-paralelo](docs/guides/etapa-en-paralelo.md), skill [`/plan-etapa`](.agents/skills/plan-etapa/SKILL.md) |
| programar una etapa con agentes y verificarla | [conducir-una-etapa](docs/guides/conducir-una-etapa.md) (los workflows `etapa` y `verificar-etapa` todavía commitean en `main`: leé su aviso antes de lanzarlos) |
| verificar una etapa o la prueba integral del cierre del bloque | skills [`/puerta`](.agents/skills/puerta/SKILL.md) y [`/recorrido`](.agents/skills/recorrido/SKILL.md) |
| abrir, revisar o integrar un PR, o entender por qué falló su CI | skill [`/pr`](.agents/skills/pr/SKILL.md) (desde tu copia y tu rama) |
| revisar la arquitectura de un desarrollo terminado | [revisar-arquitectura](docs/guides/revisar-arquitectura.md) ([ADR 0059](docs/decisions/0059-revision-de-arquitectura.md)) |
| crear un documento o saber si uno quedó viejo | [documentacion](docs/rules/documentacion.md) |
| correr o crear un arnés ejecutable (realinear docs, programar una rutina) | [scripts/arneses/README.md](scripts/arneses/README.md), [agregar-un-arnes](docs/guides/agregar-un-arnes.md) |

El inventario de todos los estándares transversales (los definidos y los propuestos) está en [`docs/architecture/estandares.md`](docs/architecture/estandares.md). Si una regla no está escrita: **copiá cómo lo resuelve ArquitecturaBase** (`../ArquitecturaBase`, `../ArquitecturaBaseFront`); si tampoco está ahí, **decidí vos lo más simple y coherente con estos docs, anotalo en una línea del plan de la etapa y seguí**. Frená y preguntá **solo** si la decisión cambia el producto (qué ve o puede hacer un usuario, una pantalla del lienzo, el modelo de accesos) o contradice una regla escrita. Una duda técnica menor nunca frena una etapa. **Una excepción a una regla escrita** vale solo si es lo más robusto y correcto, acotada y escrita (enmienda en la ficha o nota en el plan), nunca por comodidad ni para cambiar una decisión de diseño ya confirmada (traspaso 15). Al crear o modificar una regla, revisá los tests y creá o actualizá el arnés en el mismo cambio ([tests](docs/rules/tests.md)). Una decisión local va en la feature o el informe, con test si agrega lógica.

## Forma de trabajo
- **Cada cambio va en su rama y entra por PR. En `main` no commitea nadie.** Vale para código, pruebas y documentación, en los dos repos.
  1. **Las carpetas principales se leen, no se editan.** Las comparten varios chats y tienen trabajo ajeno sin guardar: ahí no se edita ni se commitea, no se cambia de rama y no se hace stash, reset ni worktrees.
  2. **Trabajá en tu copia,** `.local/copias/<tema>/`, con los dos repos clonados de GitHub, uno al lado del otro y con su nombre exacto. Creá la rama antes del primer commit.
  3. **Commiteá cada parte terminada y verificada,** en español y con conventional commits: si se apaga la PC, lo que no está en un commit se pierde. Un commit que toca `src/` lleva su prueba y su página del manual, o la línea `QA-interno: <motivo>`: el CI los mira [de a uno](scripts/arneses/README.md#flujo-de-un-ticket) y otro commit no lo arregla. Nunca fuerces un push.
  4. **Abrí el PR contra `main`** con [`/pr`](.agents/skills/pr/SKILL.md). Lo revisa el chat que coordina y **se integra solo si el usuario lo aprueba**.
  5. **Después de integrar se alinea el `main` de la PC,** en los dos repos. Si falla el CI de `main`, se abre solo el issue «main en rojo» y lo arregla quien lo rompió, antes de seguir ([cómo se cuida](scripts/hooks/README.md)).
- **Con el usuario** (traspaso 10): **las pruebas en el navegador las hace el agente** (pedido del 2026-11-25): usa el Chrome del usuario, que ya tiene abierto WhatsApp Web, y hace cada clic y cada carga de cada paso; al usuario no se le pide hacer en la página nada que pueda hacer el agente. Se conecta a ese Chrome con la extensión de Claude en Chrome (`/chrome` en Claude Code) y habla con el bot en esa misma pestaña de WhatsApp Web, sin pedir otro QR. Solo si esa conexión no está, levanta un Chrome con Playwright y lo avisa. Fuera del navegador, nada de manejar su PC (computer use o escritorio remoto), y se le avisa de cualquier efecto visible en su pantalla. Ninguna clave real pasa por un agente: la pega él en la pantalla de configuración. Para decidir: pocas opciones, la recomendada primero y una captura o un tablero antes. Las corridas largas, con la PC despierta: Docker no se recupera de una suspensión. Los videos que manda se miran por cuadros y con una transcripción local. Pierde el hilo de lo pendiente: se le recuerda desde la [hoja de ruta](docs/plans/plan-de-desarrollo.md).
- **Sesiones y cupo** (traspaso 15). Un chat por tarea grande, que abre el chat que coordina, con tres o cuatro programando a la vez. Un chat quieto se archiva solo con el visto bueno del usuario. Una tarea de más de unos 80 pasos sigue con un subagente nuevo, porque cada paso relee todo y uno corto gasta mucho menos ([ADR 0071](docs/decisions/0071-conductor-en-carriles.md)), y las correcciones de una revisión van a uno nuevo, no al que programó. **El cupo de la semana** se mira antes de empezar: con 85 % se escribe lo que falta, tarea por tarea, y con 95 % no se empieza nada nuevo; una revisión se planifica con su costo medido.
- **Un «terminado» se comprueba contra el código,** no contra los commits ni el reporte de un chat. Al listar lo que falta, se separa lo que el usuario decidió de lo que solo propone un plan.
- **Advertencias** (traspaso 15): la PC cargada parece un bug (tests que vencen, timeouts de Redis): antes de culpar al código se miran los procesos y las corridas de otras sesiones. Una corrida con un proveedor real (IA, Meta) pide el visto bueno del usuario y la máquina sin suites del back. Si la app de Claude o Windows se reinician (una actualización, a la noche), las corridas en segundo plano mueren sin avisar y hay que retomarlas. **Con varias sesiones a la vez**, usá [los turnos de `carril.mjs`](scripts/arneses/README.md#turnos-de-pruebas) desde el back principal. En copias distintas pueden coincidir una compilación o suite pesada, un recorrido sin build, dos capturas aisladas y cuatro pasos rápidos (pruebas dirigidas, tipos y lint). Conservá la exclusión por entorno y puertos, usá comandos sin interacción (`npx --yes`) y distinguí una espera de una prueba detenida con `estado-fila`. Si una corrida propia queda quieta, comprobá su proceso antes de cortarla. Además, dos desarrollos que generan migraciones las regeneran una encima de la otra, en el orden en que entran, y corren el test que compara el modelo con el snapshot; sacar una clave de `appsettings` y reconstruir la app van juntos, igual que un campo nuevo del contrato y su lector en el front.
- **Código primero.** TDD donde hay lógica (rojo → verde). Cada tarea termina solo con su test dirigido, aunque sea de integración, y el build de la solución (front, `tsc -b` y lint de lo tocado). Quien corrige un hallazgo corre solo su prueba y el build. Antes de cada commit, quien programa revisa su cambio con las listas de los tres cazadores de bugs. **Antes de subir**, `node scripts/tocado.mjs` en cada repo, [con su turno](scripts/arneses/README.md#turnos-de-pruebas), prueba solo lo que cambió, en unos 3 minutos. En el PR, GitHub corre esa selección completa y en paralelo; al integrar no repite un contenido que ya pasó. **Todo entero** corre de noche sobre `main`, y a mano (`gh workflow run ci.yml`) al cerrar un grupo o antes de desplegar; en una etapa, además, en la revisión de «Código listo» ([qué corre](docs/architecture/backend-hosting.md#22-qué-corre-el-ci)). Si levantaste Aspire, apagalo con `aspire stop`.
- Dibujá cada pantalla nueva antes de programarla. El usuario aprueba el tablero en el lienzo. Desde E7 programá directo, con tests donde importan, sin visto bueno por pantalla ni capturas en cada avance. Desde E8, contrato primero y [back y front en paralelo](docs/guides/etapa-en-paralelo.md).
- Además de los dos hitos por etapa («Código listo» y «Verificada»), hay **una prueba integral con el usuario al cerrar E12–E25**. Cada chat termina todo lo pedido en back y front. Al final el agente recorre todo de punta a punta con Playwright y hace cada clic. El usuario mira y manda capturas. Arreglá en el momento solo los bloqueos y listá el resto para después.
- **Velocidad y cierre liviano.** Priorizá programar y cuidar la calidad con reglas y tests, sin actas.
  - **Cada verificación completa va una sola vez.** Las suites de cada repo van en la revisión de «Código listo». El contrato, el E2E real, la galería y el recorrido de la etapa (`--etapa=<clave>`) van en su verificación y otra vez en la prueba integral del bloque, con el recorrido entero en ambos anchos. Cada arreglo corre solo su test dirigido y el build. No repitas todo al final ni hagas un corte nuevo por arreglo.
  - **Planes cortos.** Un plan de etapa tiene unas 4.000 palabras como mucho: contrato, tareas con sus archivos y tests, y el texto para cada chat. No lleva historial.
  - **Sin actas.** El estado de un plan es una tabla de tareas (hecha o pendiente), y el del cierre, otra tabla corta. No se registra cada corrida ni se commitea documentación por cada paso. La documentación se toca cuando cambia una regla, un contrato o una decisión, y el manual, con lo que nota una persona.
  - **Lo técnico lo decide quien programa, y lo avisa después.** Entran ahí los cambios de contrato que no cambian lo que una persona ve o puede hacer, y los arreglos de scripts y de datos de prueba. Al usuario se le pregunta solo lo de producto.
  - **Lo que no se hace** (en la puerta de la 8 hubo 177 corridas y 558 archivos de evidencia):
    - revisiones por tarea o por arreglo, ni verificadores aparte: va una por PR, antes de pedir el visto bueno, o una por etapa, en el código listo (abajo);
    - repetir un test que ya pasó, ni corridas «de estabilidad»: un test que se pasó de tiempo se corre solo una vez más, aislado;
    - guardar evidencia (recibos, hashes, logs de diagnóstico): las salidas quedan en `.local/` y en el plan va solo la tabla final;
    - recapturar pantallas de antes: la galería es solo de las nuevas o cambiadas en la etapa;
    - probar el retiro de un módulo en varias variantes: va una vez, en la etapa de ese módulo, con la base vacía (build, tests e ingreso).
  - **Una etapa tiene dos hitos,** que se avisan por separado (pedido del usuario del 2026-11-27; cambia la puerta y la revisión del 2026-11-26). **«Código listo»** lo deja el conductor (`etapa.js`) con todo el código terminado, en cuatro pasos:
    - **revisión, todo a la vez, con unos 10 agentes:** un revisor de reglas por repo tocado, con las fichas de `docs/rules/` que tocan sus archivos (salvo las que controla entera un test), que busca solo lo que tiene efecto; tres cazadores de bugs que siempre corren («Lo que se rompe al usarlo», «Entradas hostiles e ingreso» y «Volumen y escala»), cada hallazgo con los pasos de una persona; «Arquitectura, clean code y SOLID» y «Lo que no está en la spec»; uno adversarial por cada tema de riesgo tocado (datos; permisos; efectos: Meta, correo, archivos o IA; aislamiento: RLS, `ITenantScope`, trabajos de fondo, caché y cuotas); y los tests enteros con los detectores;
    - **arreglos:** un agente por repo comprueba cada hallazgo, sin repetidos, descarta lo que no es real y arregla lo demás con su test;
    - **una última revisión** del diff entero: lo chico lo arregla, lo demás va al backlog, sin otra ronda;
    - **cierre y commit:** la spec cerrada, el plan retirado, la hoja de ruta y su sección de verificación al backlog.

    **«Verificada»** lo da `verificar-etapa.js`: el contrato, el E2E real, la galería contra los tableros y el recorrido de esa etapa, sobre una copia de su corte, mientras se programa la siguiente; los arreglos entran por PR, con su dueño. Así se encadenan: E12 código → (verificación E12 ∥ código E13) → (verificación E13 ∥ código E14)… Ningún revisor recibe la conclusión de quien programó. Las etapas que salen juntas se revisan y cierran una vez.

## Reglas que no se negocian
1. **Capas.** Domain ← Application ← Infrastructure. Api compone. El recorrido es `Controllers → I<X>Service → <X>Service → I<X>Repository/I<X>Reader/Integrations → Infrastructure`. Un `I<X>Service` con `IQueuedMessageConsumer<T>` consume el mensaje. El transporte queda en Infrastructure ([ADR 0083](docs/decisions/0083-transporte-rabbitmq.md)). Sin handlers ni CQRS con `ICommand`, sin repositorio genérico, sin Minimal APIs de negocio, sin Scrutor ni AutoMapper.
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
| Receta paso a paso | `docs/guides/`: [área](docs/guides/agregar-un-area.md), [permiso](docs/guides/permiso-nuevo.md), [migración](docs/guides/migracion.md), [prefijo de backend](docs/guides/prefijo-de-backend.md), [quitar WhatsApp](docs/guides/quitar-whatsapp.md) |
| Registro DI | `DependencyInjection.cs` o `*Registration.cs` de la capa dueña |
| Tests | `tests/<Proyecto>/<Área>/`; los de aislamiento, en `Api.IntegrationTests/Tenancy/` |
| Decisión | `docs/decisions/NNNN-*.md` + índice |

## Comandos
- `dotnet build ArquitecturaBaseMultitenant.slnx`
- `dotnet test`, o `dotnet test --project tests/<P>/<P>.csproj -- --filter-class "<Clase>"`
- `aspire run` / `aspire stop`
- `node scripts/arneses/arnes.mjs realinear-docs --detectar` (0 tokens). Sin `--detectar`, el arnés completo trabaja en una copia aparte y `--fusionar` trae su commit a tu rama con `--ff-only`. Tests: `node --test "scripts/arneses/**/*.test.mjs"`.
- `node scripts/arneses/arnes.mjs reglas --detectar` revisa el cambio preparado antes del commit. El hook lo hace automáticamente. [Errores y avisos](scripts/arneses/README.md#reglas-del-cambio).
- Con el mismo comando, cambiá `reglas` por `alinear-etapas` para detectar etapas pendientes incompletas o desalineadas, por `estado-docs` para detectar documentos viejos, terminados o fuera de formato, o por `conformidad` y agregá `--plan <plan>` para detectar cambios de la etapa que su spec no nombra. Todos usan 0 tokens.
- Migración: ver [backend.md §9](docs/architecture/backend.md#9-persistencia).

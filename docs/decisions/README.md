# Decisiones

Cada decisión de arquitectura, con su estado y si ya está programada. Las que entran en una línea viven solo en esta página; las que necesitan contexto y alternativas tienen además su archivo. Lo que hay que **hacer** al programar no está acá, sino en las [reglas](../rules/README.md).

## Por dónde empezar

Estas diez explican casi todo el sistema:

1. **0030** · Una cuenta, dos accesos que no se mezclan: como persona y como empresa.
2. **0008** y **0032** · Una base compartida con aislamiento por organización (RLS), y tres clases de datos: privado, público y compartido.
3. **0021** · Cada ruta declara quién entra; la organización sale solo del token.
4. **0012** y **0034** · Empresas dentro de la organización, y roles que valen en todas o en una.
5. **[0061](0061-nadie-da-lo-que-no-tiene.md)** · Nadie da un permiso que no tiene.
6. **[0042](0042-operadores-de-plataforma.md)** y **[0044](0044-sesion-de-plataforma-aparte.md)** · Los operadores de Plataforma, con cuenta y sesión aparte.
7. **0001** y **[0060](0060-dos-versiones-conviven.md)** · Una sola forma de guardar, y dos versiones que conviven en cada despliegue.
8. **0028** y **[0069](0069-modulos-y-suscripciones.md)** · Los módulos se habilitan por organización.
9. **[0076](0076-mensajeria-y-trabajos-programados.md)**, **[0080](0080-turno-por-organizacion-en-las-colas.md)** y **[0083](0083-transporte-rabbitmq.md)** · Mensajes con RabbitMQ, trabajos con Hangfire y un turno por organización.
10. **[0068](0068-acciones-del-asistente.md)** y **[0074](0074-ia-integral-reportes-y-mcp.md)** · La IA prepara y una persona confirma; lo mismo por la web, el asistente y MCP.

**De un pedido a sus decisiones:** entra con un token (0013, 0030), la ruta pide su acceso (0021), se autoriza por permiso (0012, 0061), se guarda en una transacción con RLS (0001, 0008), avisa por la cola (0076) y la caché se renueva después de guardar (0052).

**Cómo leer el estado:**
- **vigente:** rige tal cual; **enmendada:** rige con los cambios de su sección «Enmiendas»;
- **reemplazada por NNNN:** ya no rige; **heredada:** viene de ArquitecturaBase, la plantilla de una sola organización.
- **Programada:** `sí`, `parcial (E#)` o `no (E#)`, con la etapa que la trae.

**Antes de numerar una nueva,** mirá esta página y los archivos de la carpeta: dos sesiones ya tomaron el mismo número el mismo día.

**Lo que no hacemos:**
- un marketplace de productos con catálogo, carrito y compras (solo la mecánica genérica, en la 0032);
- una base obligatoria por organización (la [0081](0081-almacenamiento-hibrido.md) admite dedicadas optativas);
- resolver la organización de la sesión por subdominio: el subdominio resuelve solo lo público (0031);
- nueve roles de base de datos y una clase de transacción por caso de uso;
- un proveedor de identidad externo para los operadores: tienen TOTP propio.

## Identidad y cuentas

| Nº | Decisión | Estado | Programada |
|---|---|---|---|
| 0020 | Las personas se registran solas; las empresas, aparte, desde «Registrá tu empresa» y nunca desde el acceso de persona. Plataforma puede cerrar cada registro (`ConsumerSignup`, `BusinessSignup`). | vigente | sí |
| 0030 | **Una cuenta, dos accesos que no se mezclan:** como persona (espacio personal) y como empresa (organizaciones). Se elige al entrar y se cambia sin volver a entrar. Una persona no crea empresas. | vigente | sí |
| [0033](0033-metodos-de-ingreso.md) | Varios métodos de ingreso por cuenta (correos, teléfonos, Google), verificados, únicos y con uno principal. Un correo del dominio de una organización deja de servir cuando termina la membresía. | enmendada | sí |
| [0035](0035-baja-de-cuenta.md) | La baja da 30 días de gracia y cierra las sesiones. Al final anonimiza la identidad, borra los métodos y el espacio personal, y conserva la auditoría. El único Dueño de una organización no puede darse de baja. | enmendada | sí |
| [0043](0043-las-pantallas-dicen-si-hay-cuenta.md) | Las pantallas dicen si un correo o un teléfono tiene cuenta: el ingreso ofrece crearla y el registro ofrece entrar. Siguen los topes de intentos. | enmendada | sí |
| [0045](0045-mi-cuenta-sin-codigo-de-confirmacion.md) | Mi cuenta no pide un código de confirmación: con la sesión iniciada alcanza para cambiar los métodos o darse de baja. Un correo nuevo sigue verificándose con su código. | vigente | sí |
| [0046](0046-nombre-y-apellido.md) | Nombre y apellido en dos campos; Google los completa solo si están vacíos. | vigente | sí |
| [0047](0047-el-ingreso-acepta-la-invitacion.md) | Entrar con código acepta una invitación pendiente, por correo o por teléfono: se crea la cuenta, se acepta la invitación y se entra. Vencida o revocada, no cuenta. | enmendada | sí |
| [0062](0062-retencion-de-los-datos-del-ingreso.md) | Los datos del ingreso se borran solos: códigos a los 30 días, ingresos a los 12 meses e invitaciones a los 30 de cerradas o vencidas, salvo la vencida de quien tiene datos cargados. Plazos en Plataforma, sin saltear RLS. | enmendada | sí |

**Reemplazadas:**

| Nº | Decisión | Estado |
|---|---|---|
| 0009 | Una cuenta pertenece a una organización (la reemplazó la 0018 el mismo día). Sigue vigente que la organización sale solo del claim `tenant_id`. | reemplazada por 0030 |
| 0018 | Perfiles con un selector: uno Personal y uno por cada organización. | reemplazada por 0030 |
| [0041](0041-no-revelar-cuentas.md) | Nada revela si un correo tiene cuenta. | reemplazada por 0043 |

## Organizaciones, aislamiento y accesos

| Nº | Decisión | Estado | Programada |
|---|---|---|---|
| 0008 | Una base compartida: cada dato privado lleva `TenantId`, el filtro de EF `"Tenant"` y RLS forzado en el esquema `tenant`. La [0081](0081-almacenamiento-hibrido.md) suma bases dedicadas optativas, todavía sin programar. | enmendada | sí |
| 0010 | Dos roles de base de datos: `mt_owner` para las migraciones y `mt_app`, sin privilegios, para la app. Se validan al arrancar. | vigente | sí |
| 0011 | Las cuentas (`identity.AspNetUsers`) son globales, sin RLS. Los listados de negocio parten de `tenant.Members`, y la búsqueda global vive solo en `Infrastructure/Identity`. Excepciones: «Cuentas» de Plataforma y el nombre de quien actuó en la auditoría. | enmendada | sí |
| 0012 | Las empresas viven dentro de la organización; `companyId` va en la URL, nunca en el token. Los roles valen en la organización o en sus empresas (los alcances, en la 0034). | vigente | sí |
| 0013 | Un solo cliente OIDC, `web`, para las personas: el claim `access` (`consumer`, `business` o `platform`) decide el área, y los permisos no viajan en el token. Las integraciones usan credenciales por organización ([0074](0074-ia-integral-reportes-y-mcp.md)). | enmendada | sí |
| 0021 | Cada ruta declara quién entra: `[Access(...)]` o `[PublicSite]`; las anónimas del dominio principal, solo `[AllowAnonymous]`, en la lista de `AccessDeclarationTests`. La persona no tiene roles: tiene los permisos `personal.*`. La organización sale del claim, nunca del cuerpo. | enmendada | sí |
| 0031 | Cada organización publicada tiene su página en un subdominio, con un solo SPA. El subdominio resuelve solo datos públicos; las redirecciones se validan contra los publicados. SPA y Api en el mismo origen, sin CORS; el dominio propio, más adelante. | vigente | sí |
| 0032 | Tres clases de datos, cada una con su interfaz, filtro y política RLS: privado (`tenant`), público (`public_site`) y compartido entre persona y empresa (`engagement`). La plantilla trae solo la mecánica. | vigente | sí |
| 0034 | Empresas planas, sin matriz ni herencia. Roles con tres alcances: toda la organización, cada empresa o una empresa puntual; en pantalla se elige toda la organización o una empresa. Permisos finos: ver, invitar, administrar y asignar por separado. | enmendada | sí |

## Permisos y Plataforma

| Nº | Decisión | Estado | Programada |
|---|---|---|---|
| [0042](0042-operadores-de-plataforma.md) | Cada operador de Plataforma tiene sus permisos elegidos uno por uno, sin roles, y una cuenta exclusiva: no es persona ni entra a una organización. Se lo invita por correo, y la invitación vence a los 7 días. | enmendada | sí |
| [0044](0044-sesion-de-plataforma-aparte.md) | La sesión de Plataforma va en su propia cookie, aparte de la de persona y empresa, y las dos conviven. Salir cierra solo su lado; cerrar las sesiones y la baja cierran las dos. | vigente | sí |
| [0050](0050-auditoria-global-de-modulos.md) | Una entidad global de un módulo (`IGlobalSecurityAudited`) conserva su sello de auditoría y exige un `SecurityEvent` con motivo en la misma transacción, sin que el núcleo conozca el módulo. | vigente | sí |
| [0061](0061-nadie-da-lo-que-no-tiene.md) | Nadie da lo que no tiene: quien administra roles, personas u operadores solo da o quita permisos y roles que tiene, y solo actúa sobre alguien cuyos permisos tiene todos, en la organización, en cada empresa y en Plataforma. | vigente | sí |

## Datos y persistencia

| Nº | Decisión | Estado | Programada |
|---|---|---|---|
| 0001 | Una sola forma de guardar: cada caso de uso escribe con `IUnitOfWork.ExecuteInTransactionAsync(work, CommitPolicy, ct)`, en una transacción explícita. | heredada | sí |
| 0006 | El seed es idempotente siempre. Fuera de Development, las migraciones se aplican con un migration bundle; hasta la E10 las aplica el arranque, solo en Development y en los tests. | heredada | parcial (E10) |
| 0015 | La auditoría de cambios es automática (`AuditTrailInterceptor`) y se suma a los eventos explícitos, en la misma transacción que el cambio. | vigente | sí |
| 0019 | Un solo formato de datos: la API usa UTC con `Z`, `DateOnly`, `decimal`, `Money` con moneda ISO, porcentajes como fracción y `null` para vacío; se formatea solo en `shared/format` y `DisplayFormatter`, contra `format-cases.json`. | vigente | sí |
| 0023 | Concurrencia optimista: `IVersioned` sobre `xmin`, `version` obligatoria al editar o borrar, y 409 `General.ConcurrencyConflict` si otro guardó antes. | vigente | sí |
| 0024 | Toda la base usa la collation ICU `es-AR`, verificada al arrancar. | vigente | sí |
| 0025 | Los datos de entrada llegan normalizados: textos limpios por un conversor global y con los topes de `TextLimits`; `Email`, `PhoneNumber` y `TaxId` son value objects. | vigente | sí |
| 0026 | Los `POST` que crean o envían son idempotentes: `[Idempotent]` con el encabezado `Idempotency-Key` y una reserva por índice único. | vigente | sí |
| 0036 | Monedas, países, zonas horarias, culturas y tipos de identificación fiscal viven en tablas, cargadas de los estándares (ISO 4217, ISO 3166, IANA y CLDR) por un seed idempotente; nunca en listas del código. | vigente | sí |
| 0053 | Nada que escriba una persona o un modelo se ejecuta como SQL: los catálogos filtran con columnas y operadores de una lista cerrada, y los reportes de la IA usan fuentes tipadas de solo lectura (0074). | enmendada | sí |
| [0060](0060-dos-versiones-conviven.md) | Dos versiones conviven en cada despliegue: se agrega antes de borrar, un valor nuevo se lee un despliegue antes de escribirse y las colas no pierden lo que una copia no entiende. | enmendada | parcial (E10) |
| [0075](0075-archivos-en-el-nucleo.md) | Un archivo vive solo en `StoredFiles` (de la organización, con RLS, o de Plataforma); cada módulo declara sus usos y guarda solo el vínculo. Se sube, se descarga y se borra por un solo camino. | enmendada | sí |
| [0081](0081-almacenamiento-hibrido.md) | Almacenamiento híbrido por organización: destinos compartidos o dedicados para los datos operativos, con compatibilidad entre los dos, mantenimiento por organización y una herramienta administrativa. En pausa hasta que un cliente lo necesite: hoy hay una sola base. | enmendada | parcial (E10-H) |
| [0084](0084-ciclo-de-vida.md) | Evaluar el ciclo de vida a diez años desde el plan. Separar estado e historial, preservar la integridad y activar almacenamiento adicional solo por medición. | vigente | parcial (E10-R) |

## Mensajería, colas y trabajos

| Nº | Decisión | Estado | Programada |
|---|---|---|---|
| 0014 | Correo y WhatsApp salen por un outbox persistente (`OutboxMessages`). Un mensaje de RabbitMQ (0083) despierta el drenaje. La 0066 explica los envíos de resultado incierto. | vigente | sí |
| [0063](0063-topes-de-correo-de-la-plataforma.md) | Topes de correo en 24 horas: uno global por debajo del cupo de la cuenta, con aviso al 80 % y reserva para invitaciones, y uno de invitaciones por persona y otro por organización, compartidos entre copias. | enmendada | sí |
| [0066](0066-lo-que-no-se-sabe-si-salio.md) | Lo que no se sabe si salió queda «Sin confirmar» y no se repite solo: lo revisa una persona. Lo que seguro no salió se reintenta, cada falla tiene un código estable y todo envío vence. | enmendada | sí |
| [0076](0076-mensajeria-y-trabajos-programados.md) | Los eventos se guardan en la misma transacción para RabbitMQ (0083). Hangfire revisa el calendario cada minuto por defecto y ejecuta cada trabajo una vez entre copias. Un operador va a poder cambiar un horario o correr uno a pedido (sin programar). | enmendada | parcial |
| [0083](0083-transporte-rabbitmq.md) | Las diez familias de mensajes usan RabbitMQ con outbox local a cada base y señal transaccional. El mantenimiento por calendario sigue en Hangfire. | vigente | parcial (E10) |
| [0077](0077-patrones-transversales-pre-e18.md) | Costuras comunes: el turno del Asistente despierta por señal, los trabajos recurrentes descubren antes qué organizaciones tienen trabajo, una sola pieza de idempotencia durable y un solo registro de clientes HTTP externos. | enmendada | parcial (E10) |
| [0080](0080-turno-por-organizacion-en-las-colas.md) | Lo que una organización puede mandar en ráfaga se encola como un turno por organización, con lo pendiente en la tabla del módulo, así ninguna frena a las demás. Cada mensaje declara su reparto. | enmendada | parcial |

## Caché, resiliencia y avisos en vivo

| Nº | Decisión | Estado | Programada |
|---|---|---|---|
| [0052](0052-cache-compartida-redis.md) | Redis es la única caché, sin copia en memoria: claves con ambiente, alcance y generaciones durables en PostgreSQL, que se renuevan después del commit, con un inventario cerrado. Sin Redis, cada lectura va a PostgreSQL. | enmendada | sí |
| [0058](0058-sin-redis-la-copia-sigue-en-el-trafico.md) | Sin Redis la copia sigue en el tráfico: su chequeo de salud da Degraded, que responde 200, y las lecturas y las cuotas caen a PostgreSQL. `/alive` no lo mira. | enmendada | sí |
| [0078](0078-avisos-en-vivo-por-sse.md) | Los avisos en vivo viajan por SSE autenticado: se publican después del commit por Redis, sin datos personales, y se filtran con los permisos vigentes. Sin Redis, `resync` cada 30 s. El front no sondea por reloj. | vigente | sí |

## Módulos y WhatsApp

| Nº | Decisión | Estado | Programada |
|---|---|---|---|
| 0007 | WhatsApp es un módulo opcional y quitable: vive en `Modules/WhatsApp` de cada capa, se registra con `AddWhatsAppModule()` y el núcleo lo usa solo por puertos (`ILoginCodeChannel`, `IInvitationChannel`, `IPhoneLinkObserver`). | heredada | sí |
| 0027 | Términos y privacidad versionados, con la aceptación de cada persona registrada, y exportar los datos propios. La baja de la cuenta está en la 0035. | vigente | parcial (E10) |
| 0028 | Módulos por organización con `Microsoft.FeatureManagement` y un filtro por organización que lee `TenantFeatures` (0069). Un módulo no es un permiso, y uno apagado responde 404. | vigente | sí |
| [0038](0038-whatsapp-de-atencion.md) | WhatsApp de atención: Plataforma y cada organización atienden con el mismo módulo. Cada organización conecta sus números con el alta embebida de Meta y le paga directo; empleado o cliente se reconoce por la cuenta. | enmendada | sí |
| [0040](0040-para-resolver.md) | «Para resolver» en el inicio se calcula al abrirlo, sin guardar: cada área y cada módulo aportan sus pendientes por un puerto, los ve solo quien puede resolverlos y se van solos al cambiar el estado. | vigente | sí |
| [0049](0049-precisiones-whatsapp-y-asistente.md) | El bot le contesta a una persona con un botón a `/login`, sin enlaces de ingreso; a un operador, una respuesta neutra. Los avisos de organización también salen por WhatsApp, y las alertas con clave propia van a los Dueños. | enmendada | sí |
| [0065](0065-contenido-del-chat-cifrado.md) | El contenido de los chats de WhatsApp se guarda cifrado con Data Protection y una clave atada a cada organización; quedan en claro el nombre y el número del contacto. | enmendada | sí |
| [0069](0069-modulos-y-suscripciones.md) | Habilitación por origen y topes por organización. D1–D7 separan cortesías, salida, cobro, avisos, reversiones, purga y consultas del Asistente, WhatsApp y MCP. Pedir va con un botón; por MCP solo se consulta. | enmendada | parcial |
| [0070](0070-motor-que-contesta-whatsapp.md) | El turno que contesta WhatsApp tiene pasos fijos, un helper por paso, y las acciones son estrategias declaradas en un registro que filtra por bandeja. El Asistente recibe las acciones como datos y no conoce WhatsApp. | enmendada | sí |
| [0082](0082-decisiones-tecnicas-de-formularios.md) | Las decisiones técnicas de Formularios que cita el código: C1–C14 de los catálogos (guardado por diferencia, restricciones diferidas, barrera en PostgreSQL) y T1–T27 de los formularios por WhatsApp (puertos neutrales, fila de estado aparte, oferta cifrada). | vigente | sí |

## IA, asistente y MCP

| Nº | Decisión | Estado | Programada |
|---|---|---|---|
| [0048](0048-asistente.md) | Un chat con IA en el inicio de los tres lados, como módulo quitable, que responde en nombre de quien pregunta, con `IChatClient` y el SDK de Anthropic. Las conversaciones son privadas y vencen a los 30 días. | enmendada | sí |
| [0051](0051-precision-tecnica-de-costos-ia.md) | Los costos de IA no se redondean por llamada: las tarifas por millón llevan seis decimales, y los costos y las reservas, doce. Vale solo para las estimaciones de IA; el contrato HTTP no cambia. | vigente | sí |
| [0054](0054-respuestas-redactadas-por-el-asistente.md) | El asistente de WhatsApp redacta sus respuestas dentro de límites: solo hechos que cargó la organización, sin enlaces, teléfonos, precios ni compromisos que no estén cargados. Lo que no sabe lo deriva a una persona y lo anota. | enmendada | sí |
| [0055](0055-transcripcion-de-audios.md) | Los audios se transcriben con OpenAI (`gpt-4o-mini-transcribe`) detrás del puerto `ISpeechTranscriber` del núcleo, y el costo entra en el tope de IA de la organización. | enmendada | sí |
| [0056](0056-lectura-de-documentos-con-ia.md) | La IA lee las fotos, los PDF y los archivos de Word y Excel que llegan por WhatsApp para proponer un formulario prellenado. Las validaciones son fijas, sin IA, y siempre confirma una persona. | enmendada | sí |
| [0057](0057-la-ia-propone-y-una-persona-crea.md) | La IA propone formularios y catálogos, y una persona los crea con un botón. La IA nunca publica, activa ni cambia lo que existe. | enmendada | sí |
| [0064](0064-reglas-de-toda-la-ia.md) | Reglas de toda la IA con varias copias y organizaciones: el cupo vuelve solo si el pedido no llegó al proveedor, sin cupo no se lee el archivo y cada falla del proveedor tiene su código. | enmendada | sí |
| [0068](0068-acciones-del-asistente.md) | La IA prepara una acción que declara el área y una persona la confirma: lo delicado, en la pantalla de siempre; lo simple, con un botón en el chat (sin programar). Por MCP, una credencial autorizada guarda directo. | enmendada | parcial |
| [0074](0074-ia-integral-reportes-y-mcp.md) | Un solo núcleo para tres canales: la web, el asistente y el servidor MCP usan el catálogo de capacidades de cada área (lecturas, reportes sin SQL libre y acciones). Las credenciales de integración llevan roles y vencen. Los operadores van a poder preguntar por WhatsApp y MCP, solo consultas (sin programar). | enmendada | parcial |
| [0079](0079-conexiones-mcp-salientes-del-asistente.md) | El asistente se conecta a servidores MCP externos con el módulo quitable `mcp-client`, que administra la organización: solo `https://` públicos, definiciones selladas y sin mezclar en el mismo turno datos internos sensibles. | vigente | no |

## API, contrato y front

| Nº | Decisión | Estado | Programada |
|---|---|---|---|
| 0002 | Cada body o query de entrada tiene su contrato en `Api/Contracts/<Área>`, con mapeo manual. Las respuestas son los `*Response` de Application, o un `*HttpResponse` si llevan value objects o son de protocolo. | heredada, enmendada | sí |
| 0003 | Sin eventos de dominio. | heredada | sí |
| 0004 | Roles es el área de referencia para copiar. | heredada | sí |
| 0005 | Sin versionado de API: el primer cambio incompatible trae `Asp.Versioning`. | heredada | sí |
| 0016 | El front genera sus tipos desde `docs/contracts/openapi.json`, y el CI de cada repo verifica que no haya diferencias; el del front, contra la rama del back con el mismo nombre. | vigente | sí |
| 0022 | Las integraciones usan las mismas claves de configuración que ArquitecturaBase (`Authentication:Google:*`, `Email:Smtp:*`, `WhatsApp:*`). Gmail por SMTP también en desarrollo; los secretos, solo en user-secrets o variables de entorno (`scripts/secretos/`). | vigente | sí |
| 0029 | Accesibilidad WCAG 2.2 AA, con `vitest-axe` en cada test de pantalla, y diseño adaptable a 390, 768 y 1440 px, declarado por columna. | vigente | sí |

## Cómo trabajamos

| Nº | Decisión | Estado | Programada |
|---|---|---|---|
| 0017 | Sin carpeta `tools/` para operar: el operador inicial sale del seed, y los roles de base, del bootstrap o del DBA. `tools/` admite solo el soporte del E2E real (`RealE2ESetup`). | enmendada | sí |
| [0037](0037-arneses-ejecutables.md) | Arneses ejecutables (`scripts/arneses/`): detectan con un script, sin tokens, arreglan lo mecánico y le pasan a un modelo barato solo lo que pide criterio. Trabajan en una copia de `HEAD`, sin ramas, y nunca tocan código. | enmendada | sí |
| [0039](0039-tope-de-dependencias-de-negocio.md) | El tope de 8 dependencias por clase cuenta solo las de negocio. Una clase que se pasa se parte por responsabilidad, nunca con una que solo reenvía, y los helpers no reciben `IUnitOfWork`. | vigente | sí |
| [0059](0059-revision-de-arquitectura.md) | Cada desarrollo terminado pasa por una revisión de arquitectura de solo lectura: los 30 criterios de ArquitecturaBase más «Que no se mezclen las organizaciones», hoy y a gran escala. El registro va a `docs/reviews/`. | vigente | parcial (E10) |
| [0067](0067-un-conductor-por-etapa.md) | Un conductor (`.agents/workflows/etapa.js`) programa cada etapa desde su plan, con un agente nuevo por tarea y un commit con `Tarea:` para retomar. Al usuario vuelven solo lo de producto, los secretos y Meta. | enmendada | sí |
| [0071](0071-conductor-en-carriles.md) | El conductor programa el back en carriles, cada uno en su copia de `main`, con agentes cortos. Cada etapa tiene dos hitos: «Código listo», tras revisar y arreglar todo a la vez, y «Verificada», sobre una copia del corte. | enmendada | sí |
| [0072](0072-detector-de-copias.md) | Una copia de 100 tokens o más rompe los tests, en el back (`DuplicateCodeTests`) y en el front. Las dos líneas base quedaron en 0 y solo pueden bajar. | enmendada | sí |
| [0073](0073-bot-de-desarrollo-en-github-actions.md) | Un bot en GitHub Actions lleva un ticket suelto de Jira a sus PR: agentes que empiezan de cero planifican, programan, revisan y verifican; una persona aprueba el plan, prueba la rama y une el PR. | vigente | sí |
| 0084 | Cada cambio se hace en una copia, en su rama, y entra a `main` por PR con la aprobación del usuario. Con varios chats commiteando directo en `main` se pisaban el trabajo y lo dejaban en rojo. | vigente | sí |

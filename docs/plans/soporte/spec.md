# Soporte de la app · Especificación

**Estado:** en curso · S1. [Plan](plan.md) · clave `soporte`.

Alguien de una organización cuenta que algo no anda o pide una mejora, y después sabe en qué quedó. Lo recibe el equipo que mantiene la aplicación. No es la atención de los clientes de cada organización: eso es WhatsApp.

| Parte | Qué contiene |
|---|---|
| Esta página | las entregas y qué espera cada una, y la primera completa: reglas, pantallas, contrato y datos |
| [Casos de la primera entrega](spec-parte-casos.md) | qué se prueba y qué tiene que pasar, SP-01 a SP-15 |
| [Canales y preguntas](spec-parte-matriz-y-auditoria.md) | la matriz por operación, cómo ayuda primero el Asistente y las preguntas con su respuesta |
| [Contratos y pruebas de lo que sigue](spec-parte-contratos-y-pruebas.md) | S2 a S7: rutas, datos, H1 a H9 y X1 a X5 |
| [Diseño](diseno-v3f.md) | qué tablero manda en cada pantalla y qué cambia |

## Qué leer ✓

1. **Decisiones:** [304 y 305](../formularios/hoja-de-ruta.md#5-decisiones-de-producto), [D1 a D5](../formularios/hoja-de-ruta.md#decisiones-de-soporte-d1-a-d5), [0068](../../decisions/0068-acciones-del-asistente.md), [0074](../../decisions/0074-ia-integral-reportes-y-mcp.md), [0080](../../decisions/0080-turno-por-organizacion-en-las-colas.md), [0081](../../decisions/0081-almacenamiento-hibrido.md), [0083](../../decisions/0083-transporte-rabbitmq.md) y [0066](../../decisions/0066-lo-que-no-se-sabe-si-salio.md).
2. **Reglas:** [módulos](../../rules/modulos.md) y su [habilitación](../../rules/modulos-habilitados.md), [permisos](../../rules/permisos.md), [multitenancy](../../rules/multitenancy.md), [guardado](../../rules/guardado.md), [idempotencia](../../rules/idempotencia.md), [archivos](../../rules/archivos.md), [cuotas](../../rules/cuotas.md), [auditoría](../../rules/auditoria.md), [trabajos de fondo](../../rules/trabajos-de-fondo.md), [datos personales](../../rules/datos-personales.md) y [paginado](../../rules/paginado-y-busqueda.md).
3. **Fichas:** [avisos para un área nueva](../../features/notificaciones-integracion.md), [MCP](../../features/mcp.md), [reportes](../../features/reportes.md) y [WhatsApp de Plataforma](../../features/whatsapp-atencion.md). El período de membresía es [N0 de Notificaciones](../notificaciones/etapas/n00-cimientos/spec.md). Cómo declara un área lo suyo para la IA lo define la Base común de IA (`ia-base-comun`, parte de declaración).
4. **Código para copiar:** `BusinessFormEntryController` (alta con fotos que no se duplica), `FormsFileUseContributor`, `FormsQueuedMessageContributor`, `PlatformRecoveriesController`, `PlatformFormSettingsController`, `WhatsAppWebhookController`, `FormReadSource` y `FormCatalogDatasetSource`.
5. **Referencia de producto:** ArquitecturaBase ya tiene las siete fases. Qué hace cada una está en el [traspaso](traspaso.md) y qué no copiar, en la [revisión](revision.md).

## Qué está decidido

Lo decidió Ezequiel. No se vuelve a preguntar.

- **Antes del 26/12:** 304 (un solo Jira del proveedor, SOP), 305 (los avisos salen del número de la plataforma) y D1 a D5, sin cambios.
- **Cuándo y por dónde.** Soporte no espera la etapa 10 ni a todo Notificaciones. Anda por pantalla, Asistente, WhatsApp y MCP. Lo simple se confirma con un botón en el chat. Primero va la pantalla de S1.
- **Quién pide.** Toda persona de la organización, sin que nadie le dé un permiso ni haya que tocar un rol. No se le puede sacar a una en particular.
- **Un sistema externo** conectado por MCP, solo si el Dueño le da el permiso. Solo abre, con su nombre, nunca privado y a la vista de la organización. Lo sigue una persona que puede ver los de todos.
- **Desde qué WhatsApp.** También desde el de la organización, que es el mismo Asistente de la app. El número de la plataforma (D3) queda para quien no puede entrar o no tiene WhatsApp en su organización.
- **Qué se guarda.** Quién pidió y las capturas no van pegados al ticket de Jira, que lleva un enlace. Un pedido que nadie movió en un año se borra, aunque siga abierto. En ArquitecturaBase las dos son distintas.
- **Diseño.** Los cuatro tableros que faltaban, además de los 36.

## Las entregas y qué espera cada una

«Espera» se comprobó en el código del 26/12.

| Entrega | Qué puede hacer la gente | Espera | Con qué arranca, sin rehacer después |
|---|---|---|---|
| **S1 · Pedir y ver** | Mandar un pedido con capturas, ver los suyos y en qué están, y reportar una falla desde el aviso. Plataforma los ve | **La pantalla:** solo el período de membresía (N0, chica y sin esperas). **Los canales:** la parte de la Base de IA que trae cada uno | Jira simulado con el adaptador de verdad. El módulo se prende a mano, como hoy |
| **S2 · Conversar** | Leer lo que contesta Soporte, responder, decir si se arregló y borrar lo cerrado, con aviso en la campana | S1 | Cada respuesta, resolución y reapertura se guarda con id, episodio y fecha. Si N1 ya está, van a su historial; si no, la campana de hoy las arma al leer |
| **S4 · Parecidos** | Encontrar un pedido igual y sumarse | S2, porque sumarse deja un mensaje | Búsqueda en PostgreSQL y D1. Nada de terceros |
| **S2b · Avisos por WhatsApp** | Enterarse sin abrir la app y elegir de qué | S2. **Meta, solo para avisar pasadas las 24 horas** | Un interruptor propio detrás de un puerto del núcleo, que después implementan N8 y N11 |
| **S6 · Fallas automáticas** | Ver las fallas de su organización que el sistema reporta solo | S2 | La captura y sus topes son del módulo |
| **S7 · Por el WhatsApp de la plataforma** | Pedir ayuda sin poder entrar a la app | S1 y ser el único que toca la entrada de WhatsApp | Guiado con botones. Ese número hoy es un menú sin IA, y así alcanza |
| **S3 · Video** | Grabar la pantalla o mandar un video, con permiso explícito | S1; va después por prioridad. **Azure, solo para subir directo en producción** | La subida por partes pasa por nuestra Api. Después cambia el destino y no la pantalla |
| **S5 · Clasificación** | Nada nuevo a la vista: el pedido le llega ordenado al equipo | S1 y permiso para gastar en probarla | Un puerto como `IStructuredDocumentReader`, con su versión apagada. Sin IA, el pedido sale igual |

**S1 sale en dos partes:** primero la pantalla, completa; después los canales, cada uno con su parte de la Base de IA ([cuándo anda cada uno](spec-parte-matriz-y-auditoria.md#cuándo-anda-cada-canal)). Se da por terminada con las dos.

**Con gente de verdad, junto con S2.** En S1 la persona ve en qué está su pedido, pero no lo que le contestan: alcanza para probarlo con el simulado.

**Orden:** S1 → S2 → S4 y S2b a la par → S6 y S7 a la par → S3 → S5. S2b y S7 tocan el WhatsApp de la plataforma: las hace quien programa Soporte, una detrás de la otra.

**Qué espera a un tercero.** Usarlo en serio, a Jira; avisar por WhatsApp pasadas las 24 horas, a Meta ([lo que hay que hacer](plan.md#para-usarlo-en-serio)). Antes, todo se prueba con el simulado.

## Qué se construye en S1

### Quién ve qué (D1)

| Quién | Ve | Puede |
|---|---|---|
| Quien lo pidió, en su período actual | Los suyos, en cualquier estado | Pedir y seguirlo |
| Un compañero | Uno compartido y abierto, si llega por el enlace. Encontrarlos es S4 | Leer |
| `helpdesk.readall` | «De todos», también los privados y los cerrados | Leer y filtrar por persona. Contar y bajar la planilla, desde el Asistente |
| Un operador con `platform.helpdesk.read` | Lo que cada organización le mandó a la plataforma | Leer. Contesta en Jira |
| Un cliente, una persona en su acceso personal o la página pública | Nada | — |

- **`helpdesk.request` lo tiene toda persona activa de la organización.** Es el «permiso» de los compañeros en D1. Una integración lo tiene solo si el Dueño lo suma a su rol. `helpdesk.readall` no lo incluye, así ninguna que ya exista gana nada.
- **«Privado»** se elige al pedir y después no cambia. Deja al compañero afuera. No esconde el pedido a quien tiene `helpdesk.readall` ni al equipo de soporte, y la pantalla lo dice antes de enviar.
- **Lo que no se ve no existe:** 404 por identificador, por captura y por enlace. No suma en los totales, no llega en un aviso en vivo y no queda en la auditoría, que la lee otra gente.
- **La organización sale de la sesión.** Con dos empresas adentro, el pedido es de la organización, no de una empresa.
- **Quien vuelve no recupera lo de antes (D5).** La autoría se guarda con el período de membresía. Si la quitan y vuelve a entrar, «Míos» empieza vacío y sus privados viejos dan 404. La pantalla y el Asistente se lo explican igual. Una suspensión conserva el período.

### En qué está un pedido

La persona ve cuatro estados: **Recibido**, **En curso**, **Resuelto** y **Borrado**. Los dos primeros son «abiertos». Está recibido apenas se guarda, porque ya es de la plataforma aunque Jira esté caído: quiere decir que llegó, no que alguien lo leyó. Si no se pudo pasar a Jira se entera Plataforma, no quien pidió. El número (SOP-284) se agrega solo.

**Después de enviarlo no se cambia ni se borra,** y se dice antes. Responder, avisar que ya anda y borrar llegan con S2.

### Cómo llega

```text
Pedido (base de la organización, con su turno en el mismo guardado)
  └─► turno de esa organización
        ├─► bandeja de Plataforma, en segundos, aunque Jira no conteste
        └─► Jira: crear el ticket, con el enlace a la bandeja
Jira cambia el estado ─► señal firmada ─► el mismo turno relee ─► pedido, bandeja y aviso en vivo
```

- **Un corte de Jira no gasta intentos.** Se vuelve a probar entre un minuto y una hora después, o cuando Jira diga. Los intentos los gasta solo el rechazo de ese pedido: al quinto queda frenado, Plataforma lo ve y se destraba en S2.
- La salida a Jira anota cada paso antes de seguir. Si se corta sin respuesta, primero busca el ticket por su etiqueta y recién lo crea de nuevo tras dos búsquedas vacías separadas por cinco minutos.
- La señal no trae el dato: solo dice qué ticket mirar. Una que no es nuestra se descarta. **Si una se pierde, se recupera:** una vez por día se compara lo que cambió en Jira en los últimos 35 días con lo que hay acá, y se relee solo lo distinto.
- A Jira van el título, el detalle, el tipo, la organización, la pantalla y su ruta sin identificadores, la versión de la Api, el código de la falla y el enlace a la bandeja. **Quién pidió y las capturas se ven solo en la bandeja:** un archivo privado sale solo por la Api, con su permiso. Antes de enviar, la pantalla muestra todo lo que recibe soporte.
- **La pantalla, la ruta y el código los revisa el servidor.** La ruta tiene que ser de la app, va sin consulta y con los identificadores reemplazados; el código, con su forma. Lo que no cumple se descarta.
- **Las capturas se limpian al entrar:** se enderezan y se guardan sin los datos de la cámara ni la ubicación. Se usa la limpieza optativa del núcleo. Como pueden mostrar a otra persona, la pantalla lo avisa antes de subirlas.
- **Si quien pidió borra su cuenta antes de que salga, no va a Jira.** La bandeja dice por qué.

### Reportar una falla

Hoy, ante un error del servidor, el aviso ofrece «Copiar código». Con Soporte prendido suma «Reportar el problema». Abre el pedido **encima de la pantalla, sin salir**: al costado en la compu y a pantalla completa en el teléfono, como problema y con la pantalla y el código ya puestos. Al enviar o cancelar, lo que la persona estaba cargando sigue ahí. No aparece en un error de validación ni con un diálogo abierto, donde queda «Copiar código».

### Topes

Los fija Plataforma en su pantalla:

| Tope | De entrada | Mínimo y máximo |
|---|---|---|
| Pedidos por hora, por persona o integración | 10 | 1 a 100 |
| Capturas por pedido, PNG o JPEG | 5 | 0 a 10 |
| Tamaño de cada captura | 5 MB | 1 a 10 |
| Conservación después de cerrado | 90 días | 30 a 365 |
| Conservación sin cambios, en cualquier estado | 365 días | 180 a 730 |

El tope por hora es uno solo para todos los canales y se mira antes de abrir las capturas. «Sin cambios» nunca es menor que «después de cerrado» y cuenta desde el alta, el último cambio de estado o, con S2, la última respuesta. Un intento de envío o una relectura no son un cambio.

## Pantallas ✓

Mandan los 36 tableros V3F aprobados, los cuatro del 26/12/2026, en negrita, y, en las listas, los LC3 de la decisión 327. El [diseño](diseno-v3f.md#qué-tablero-manda-hoy) dice qué cambia en cada uno para quedar como la app de hoy.

| Tablero | Qué se toma en S1 |
|---|---|
| `LC3-V3F-Pedidos` · `V3F-Pedidos` | La lista, «Míos / De todos», filtros y vacío inicial y tras el reingreso |
| `V3F-Nuevo` | El alta con «Privado», capturas y lo que recibe soporte. Sin video |
| `V3F-Detalle` | El panel con el pedido y sus capturas. Sin respuestas ni «Avisos del pedido» |
| **`Plat-SO-Limites`** | `V3F-Limites` puesta al día: «Pedidos», «Capturas» y «Conservación», con el plazo sin cambios |
| **`SO-Reporte`** | `V3F-Falla` puesta al día: el aviso de hoy, con «Reportar el problema» encima de lo que se estaba cargando |
| **`SO-Ayuda`** | El Asistente ayuda, ofrece el pedido y contesta en qué quedó, en la app y por WhatsApp. Reemplaza a `V3F-Inicio` |
| **`Plat-SO-Pedidos`** | Lo que ve un operador: la lista y un pedido |

Cada uno con su par `M-`, en es y en, con carga, vacío, error, sin permiso y módulo apagado.

## Contrato ✓

**Aceptación S1/S2 del 28/12/2026.** AB-406 era el borrador de Soporte. Probar que el error sugerido, adjunto y contexto no se hereden al cambiar de cuenta, acceso, organización o empresa en el mismo navegador, incluso con Atrás o una respuesta tardía. Simular páginas de Jira cortas con total mayor, desplazamiento repetido, salto, error intermedio y comentario interno entre dos públicos. No reemplazar historial ni avanzar marca hasta validar continuidad y completitud. Reintento idempotente sin retirar comentarios previos por una página parcial.

Lo de S2 a S7 está en [su parte](spec-parte-contratos-y-pruebas.md#contrato-de-las-entregas-siguientes).

**De la organización:** `/api/organization/helpdesk`, con `[Access(Access.Business)]` y `[FeatureGate("helpdesk")]`. Todo con `no-store`. Lo mío y lo de todos van en dos rutas, como en Formularios: cada una lleva su permiso y de ahí lo toma la IA.

| Método y ruta | Permiso | Entra | Sale |
|---|---|---|---|
| `GET limits` | `helpdesk.request` | — | 200 · topes, tipos de captura y si hay dónde guardarlas |
| `GET own-requests` | `helpdesk.request` | `search` (título, descripción o número), `type`, `status` (también `Open`) o `statuses` (varios), `createdFromUtc`, `createdToUtc`, `sort`, `after` y `limit` (10 de entrada, máximo 100) | 200 · tanda con id, número, tipo, título, estado y su fecha, alta y si es privado |
| `GET requests` | `helpdesk.readall` | lo mismo y `requestedByUserId` | 200 · igual, con quién lo pidió |
| `GET requests/{id}` | `helpdesk.request` o `helpdesk.readall`, y la regla D1 | — | 200 · lo anterior más detalle, origen, pantalla, capturas y `can` |
| `POST requests` | `helpdesk.request` | multipart: `type`, `title` (120), `description` (4.000), `visibility`, `screen?`, `screenPath?`, `lastTraceId?`, `files[]`, con `Idempotency-Key` | 202 · id, título y estado |
| `GET requests/{id}/captures/{fileId}` | igual que el pedido | `variant` | 200 · la imagen |

**Organización · 29/12 y 1/1.** Las dos listas parten de la fecha de alta e identificador descendentes y aceptan `sort` con `createdAt`, `title`, `type`, `status` o `number`, con un guion adelante para invertirlo, como pide el [diseño](diseno-v3f.md). Con el mismo valor sigue la fecha. Quien pidió no ordena porque su nombre sale de la cuenta ([regla](../../rules/paginado-y-busqueda.md#el-orden)). El cursor lleva la fecha y el identificador de la última fila, nunca su texto, y sigue valiendo si esa fila deja de cumplir un filtro. `items` es la tanda actual. Si `hasMore` está activo, «Ver más» envía `nextCursor` como `after`. Se muestra `totalCount` hasta 1.000 inclusive. Si `totalCapped` es verdadero se indica «más de 1.000». El cursor continúa hasta el último pedido, aunque se supere esa cantidad. Los filtros y la búsqueda se aplican en el servidor a todos los pedidos visibles antes de contar o recorrer. Al cambiar de filtro, de orden o de acceso se descarta el cursor.

**De Plataforma:** `/api/platform/helpdesk`, con `[Access(Access.Platform)]` e `[InstalledModuleRoute]`.

| Método y ruta | Permiso | Sale |
|---|---|---|
| `GET requests` | `platform.helpdesk.read` | 200 · tanda con organización, título, tipo, estado, número, llegada, si es privado, su salida a Jira y el enlace, más los totales de abiertos y de los que falta pasar. Acepta `search` (título o número), `sort`, organización, tipo, estado o varios estados, salida, fecha, `after` y `limit`. El orden inicial es por alta descendente. «Ver más» conserva el orden elegido y la búsqueda recorre la bandeja completa. Los tres contadores indican si superan 1.000 con `requests.totalCapped`, `openCapped` y `pendingDeliveryCapped` |
| `GET requests/{id}`, `GET requests/{id}/captures/{fileId}` | `platform.helpdesk.read` | 200 · entra a la organización con `PlatformActionGuard`, que antes deja un `SecurityEvent` con el identificador del pedido y si era privado, nunca el título. Las capturas se abren de a una y cada una deja el suyo |
| `GET settings`, `PUT settings` | `platform.settings.manage`; el `PUT`, con segundo factor reciente, `version` y `reason` | 200 · los cinco topes y su versión |

**De Jira:** `POST /webhooks/helpdesk/jira`, anónima, firmada y con `[InstalledModuleRoute]` y `[RateLimit(RateLimitProfile.Ip)]`. 204 al guardar la señal o al descartar una ajena o repetida, 401 con firma inválida, 404 si todavía no se cargó el secreto (uno vacío nunca valida), 413 si es grande, 429 si se pasó de la cuota y 503 si no se pudo guardar.

**Errores.** `Helpdesk.Request.NotFound` (404), `Helpdesk.Request.HourlyLimitReached`, `Helpdesk.Request.UploadBusy` y `Helpdesk.Request.UploadQueueFull` (429, con `Retry-After`), `Helpdesk.Request.TooManyFiles` y `Helpdesk.Request.FileTypeNotAllowed` (400, en su campo), `Helpdesk.Request.FileTooLarge` (413), `Helpdesk.Request.FilesUnavailable` (409) y `Helpdesk.Webhook.InvalidSignature` (401). Módulo apagado, 404. Sin permiso, 403.

**Repetición.** `POST requests` usa `DurableReference`, como la carga de un formulario: la misma clave devuelve el mismo pedido y, si la persona perdió el acceso o cambió de período, 404. Los topes se editan con versión.

## Datos ✓

| Tabla | Base (H01) | Qué guarda |
|---|---|---|
| `tenant.HelpdeskRequests` | operativa | El pedido: autor, período y credencial como identificadores sueltos, origen, tipo, título, detalle, visibilidad, contexto, estado con su fecha, último cambio, número e id de Jira, revisión, y la salida (`DeliveryState`, `Attempts`, `NextAttemptAtUtc`, `FirstMissingAtUtc` para separar las dos búsquedas y `RefreshPendingSinceUtc`) |
| `tenant.HelpdeskRequestFiles` | operativa | El vínculo con `StoredFiles` y su posición |
| `tenant.HelpdeskParticipants` | operativa | Quién participa y en qué período. En S1, solo el autor. «Míos» sale de acá y S4 suma a quienes siguen |
| `platform.HelpdeskTickets` | central | Lo que ve Plataforma y con qué se ubica una señal: pedido, organización, título, tipo, origen, si es privado, estado, alta, cambio de estado, cierre, revisión, salida, y número, id y último cambio en Jira. **Sin el detalle, las capturas ni quién lo pidió** |
| `platform.HelpdeskSettings` | central | Los cinco topes |

- **Aislamiento.** Las de `tenant`, con `ITenantOwned`, `FORCE RLS` y claves foráneas compuestas por organización. Un `mt_app` sin organización fijada no lee ninguna.
- **Ubicación.** Ninguna clave foránea une las dos bases, y la bandeja se escribe en su propia transacción. Quedan dos cruces, con el corte que ya prevé el [inventario](../almacenamiento/10-almacenamiento-hibrido/inventario.md#tablas): `guarda-de-cuenta` al crear y `baja-de-cuenta` al limpiar una baja. Las cinco tablas se suman ahí.
- **Índices.** `(TenantId, PeriodId, RequestId)` en participantes; `(TenantId, <campo>, Id)` por cada orden; `(TenantId, <autor o credencial>, CreatedAtUtc)` para el filtro, el tope por hora y la baja; trigramas de título y número; parciales para lo que falta mandar, releer o borrar; en la central, los de su lista y único por id de Jira.
- **Cola.** Una propia, `helpdesk`, porque espera a un proveedor, y **un solo turno por organización,** `helpdesk.sync-requests`. De cada pedido lo publica en la bandeja, manda a Jira lo que falte y relee si una señal lo pidió. Dos turnos sobre la misma fila se pisarían la hora y los intentos. Se retoma solo al arrancar y al prender el módulo, sin recorridos. La cola se da de alta en la base y en `scripts/despliegue/recuperar-colas.sql` en la misma entrega.
- **Avisos en vivo.** Van a la cuenta de quien participa y a quien puede ver los de todos. Nunca a toda la organización: el navegador recibe el identificador, y así se sabría de un privado.
- **Auditoría.** Ninguna tabla de Soporte es `IAuditable`: autor, canal y fecha están en el pedido, y una entrada con su texto la leería otra gente y no se podría borrar. Lo que abre una integración deja una, sin título ni texto.
- **Datos personales.** El pedido y sus capturas son de la organización y no van en la exportación personal. **Ninguno queda para siempre:** se borra entero al vencer el plazo desde que se cerró o el de sin cambios, que alcanza también al que nadie cerró, al dudoso (H1) y al que quedó con el módulo apagado. Las capturas las abre solo quien ve el pedido, con su sesión: nunca van a la IA, a MCP, a Jira ni por una dirección pública. Al darse de baja la cuenta se quita el autor y queda el pedido. El texto que ya fue a Jira queda en Jira: la pantalla avisa que no se puede borrar, y lo suman la privacidad y el [procedimiento de datos personales](../../operations/runbook.md).
- **Limpieza.** `helpdesk.daily`, una vez por día: lee qué cambió en Jira y después borra. Lo que quedó anotado para releer no se borra: pudo reabrirse. Si esa lectura falló, lo cerrado y vinculado espera al otro día. Ninguna de las dos esperas pasa del plazo sin cambios. Una función de la base dice qué organizaciones tienen algo vencido, como con los documentos de Formularios, y entra solo a esas, también suspendidas, cerradas o con el módulo apagado. Borra primero la fila de la bandeja y después el pedido: si se corta, lo vuelve a encontrar.
- **Dos versiones.** Todo es nuevo y el módulo nace apagado: se prende cuando ya no quedan copias viejas. El período entra un despliegue antes. Si N1 no lo hizo, la migración de S1 repite el reparto y agrega la restricción de N0. `Helpdesk` va al final de `LiveNoticeKind` y se emite un despliegue después de saber leerlo. Para volver atrás se apaga el módulo: las tablas quedan sin uso y ningún turno corre.
- **Fechas.** UTC con `Z`. La lista y sus filtros usan la zona de la persona; el reporte, la de la organización; la bandeja, la del operador.
- **Volumen.** Unos pocos pedidos por persona y miles por organización grande. Lista y totales salen de una consulta con índice. Si una organización manda mil, espera ella y no las demás. Cada envío toma un lugar de `UploadQueue` antes de leerse y sus capturas se limpian de a una. En reposo, una sola consulta por día a Jira, y ninguna si no hay pedidos.

## Pasos ✓

Están en el [plan](plan.md), con sus archivos y su prueba. Primero el contrato (K1). Después, a la par, el back (pedido, capturas y topes; bandeja, Jira y señal) y el front (lista, alta, aviso de error, bandeja y topes). Al final, los canales.

## Acciones del asistente ✓

| Acción | Se confirma | Entrega |
|---|---|---|
| `helpdesk.create@1` · Enviar un pedido a soporte | botón. Sube a pantalla si es privado o el detalle no entra en la tarjeta | S1 |
| `helpdesk.settings.edit@1` · Cambiar un tope | pantalla, con segundo factor | S1, con los cambios preparados de Plataforma (E4 de la Base de IA) |
| `helpdesk.reply@1`, `helpdesk.confirm@1` · Responder y decir si se arregló | botón | S2 |
| `helpdesk.remove@1` · Borrar un pedido cerrado | pantalla, porque borra | S2 |
| `helpdesk.join@1` · Sumarse a un pedido | botón | S4 |

Lecturas, reporte, exclusiones y sus pruebas: [matriz](spec-parte-matriz-y-auditoria.md#matriz-por-operación).

## Qué verificar al arrancar ✓

| Qué | Qué asume esta spec |
|---|---|
| Período de membresía (N0) | `Member.PeriodId`, que se lee con `IMemberReader.FindByUserIdAsync` y nunca sale por la Api. Cambia al volver a entrar, sigue al suspender y ya lo tienen los miembros de hoy. Trae también que el chat del Asistente se borre con quien deja la organización (AV-00J): ahí podría quedar un privado viejo |
| Base común de IA, para consultar (E1a) | `Exposure`, `Routes`, `Screen` y los textos en el módulo |
| Base común de IA, para mandar (E2 y E3) | `ConfirmIn` e `IAssistantActionWriter`. Que por WhatsApp «no me anda…» y «avisale a soporte…» vayan al Asistente de la persona y no a quien atiende |
| Base común de IA, para los topes (E4) | La enmienda de la 0068 que deja preparar en el chat un cambio que pide segundo factor |
| Contrato de almacenamiento (K1 de la etapa 10) | Ya entró: las rutas de Soporte declaran sus tres respuestas 503 y los avisos en vivo siguen su forma |
| Carpetas | El menú y el marco ya integrados. Soporte suma un lugar al pie, sobre Administración |
| Nombre del módulo | Si Módulos ya entró, `helpdesk` trae su nombre y su descripción para la oferta |
| Jira | Que SOP acepte Error y Tarea, la firma de sus señales y el filtro por etiqueta. Antes de usarlo en serio, no antes de programar |

## Decisiones tomadas

- **La bandeja de Plataforma no depende de Jira.** Así un corte no esconde lo que ya se pidió.
- **El detalle no se copia a la central.** Para leerlo, el operador entra a la organización y queda registrado, igual que con dominios e integraciones.
- **Pedir ayuda no pasa por los roles.** Una sola función suma `helpdesk.request` a lo efectivo de un miembro activo, no a lo asignado, que decide qué Inicio se ve. Sumarlo a cada rol rompería los de una sola empresa, que no admiten permisos de organización, y le daría escritura a integraciones que hoy solo leen.
- **El Jira simulado es un servidor chico aparte,** que levantan `aspire run`, el E2E y el recorrido. La app le habla con el mismo cliente que a Jira.
- **Sin Jira, ni siquiera el simulado, el módulo no se ofrece.** A medio configurar, la Api no arranca. El secreto de la señal es aparte y se puede cargar después.
- **Un operador se entera por Jira,** que es donde trabaja. La campana le avisa solo si algo lleva más de una hora sin pasar.

## Fuera de esta etapa

Atención de clientes finales, un Jira por organización, dejar de seguir, adjuntar en una respuesta, varios videos, audio en la grabación, contestar desde la bandeja de Plataforma, avisos por correo (D4 no los aprobó) y borrar en Jira.

## Cómo se cierra ✓

Cada entrega cierra con sus casos, sus preguntas por canal y su documentación: ficha con la matriz vigente, manual con «Para probar», ayuda, guía para quitarlo, configuración de Jira y privacidad. S1 suma: otra organización en cada ruta, dos versiones a la vez, Redis cortado en una sola copia, RabbitMQ perdido y el módulo quitado una vez. Los [límites de la auditoría](spec-parte-matriz-y-auditoria.md#auditoría) se miden en la verificación. Jira, Meta y Azure reales se prueban aparte, con autorización.

## Requisitos previos

Para la pantalla: el período de membresía (N0) en `main`. El menú que dejó Carpetas ya está en `main`. Para los canales: la Base común de IA. Los tableros ya están aprobados. No espera la etapa 10, Módulos, N1 a N12, Jira ni Meta.

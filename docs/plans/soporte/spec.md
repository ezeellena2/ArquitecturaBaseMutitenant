# Soporte de la app · Especificación

**Estado:** pendiente · puesta al día el 26/12/2026, sin programar. [Plan](plan.md) · clave `soporte`.

Alguien de una organización cuenta que algo no anda o pide una mejora, y después sabe en qué quedó. Lo recibe el equipo que mantiene la aplicación. No es la atención de los clientes de cada organización: eso es WhatsApp.

| Parte | Qué contiene |
|---|---|
| Esta página | las entregas y qué espera cada una, y la primera completa: reglas, pantallas, contrato, datos y casos |
| [Canales y preguntas](spec-parte-matriz-y-auditoria.md) | la matriz por operación, cómo ayuda primero el Asistente y las preguntas con su respuesta |
| [Contratos y pruebas de lo que sigue](spec-parte-contratos-y-pruebas.md) | S2 a S7: rutas, datos, H1 a H9 y X1 a X5 |
| [Diseño](diseno-v3f.md) | qué tablero manda en cada pantalla, qué cambia y qué falta aprobar |

## Qué leer ✓

1. **Decisiones:** [304 y 305](../formularios/hoja-de-ruta.md#5-decisiones-de-producto), [D1 a D5](../formularios/hoja-de-ruta.md#decisiones-de-soporte-d1-a-d5), [0068](../../decisions/0068-acciones-del-asistente.md), [0074](../../decisions/0074-ia-integral-reportes-y-mcp.md), [0080](../../decisions/0080-turno-por-organizacion-en-las-colas.md), [0081](../../decisions/0081-almacenamiento-hibrido.md), [0083](../../decisions/0083-transporte-rabbitmq.md) y [0066](../../decisions/0066-lo-que-no-se-sabe-si-salio.md).
2. **Reglas:** [módulos](../../rules/modulos.md) y su [habilitación](../../rules/modulos-habilitados.md), [permisos](../../rules/permisos.md), [multitenancy](../../rules/multitenancy.md), [guardado](../../rules/guardado.md), [idempotencia](../../rules/idempotencia.md), [archivos](../../rules/archivos.md), [trabajos de fondo](../../rules/trabajos-de-fondo.md), [datos personales](../../rules/datos-personales.md) y [paginado](../../rules/paginado-y-busqueda.md).
3. **Fichas:** [avisos para un área nueva](../../features/notificaciones-integracion.md), [MCP](../../features/mcp.md), [reportes](../../features/reportes.md) y [WhatsApp de Plataforma](../../features/whatsapp-atencion.md). El período de membresía es [N0 de Notificaciones](../notificaciones/etapas/n00-cimientos/spec.md). Cómo declara un área lo suyo para la IA lo define la Base común de IA (`ia-base-comun`, parte de declaración).
4. **Código para copiar:** `BusinessFormEntryController` (alta con fotos que no se duplica), `FormsFileUseContributor`, `FormsQueuedMessageContributor`, `PlatformRecoveriesController`, `PlatformFormSettingsController`, `WhatsAppWebhookController`, `FormReadSource` y `FormCatalogDatasetSource`.
5. **Referencia de producto:** ArquitecturaBase ya tiene las siete fases. Qué hace cada una está en el [traspaso](traspaso.md) y qué no copiar, en la [revisión](revision.md). De ahí no se toma código.

## Qué está decidido y qué se propone

**Decidido por Ezequiel.** 304 (un solo Jira del proveedor, SOP), 305 (los avisos salen del número de la plataforma) y D1 a D5, sin cambios. Del 26/12: Soporte no espera la etapa 10 ni a todo Notificaciones; tiene que andar por pantalla, Asistente, WhatsApp y MCP; lo simple se confirma con un botón en el chat; y todavía no se programa.

**Propuesto, por preguntar.** Está escrito con lo recomendado y marcado con su número donde aplica.

| # | Decisión | Ejemplo | Recomendado |
|---|---|---|---|
| 1 | ¿Quién puede pedir ayuda desde el primer día? | Bruno solo carga formularios, con un rol que armó Delta. Ve un error y quiere avisar | Todos los roles traen el permiso, también los que cada organización ya armó. El Dueño se lo puede sacar a quien quiera |
| 2 | ¿Un empleado puede mandar el pedido desde el WhatsApp de su organización? D3 fijó el número de la plataforma | Lucía le escribe al número de Delta «no me anda la planilla» | Sí: es el mismo Asistente de la app y ya sabe quién es. El de la plataforma queda para quien no puede entrar o no tiene WhatsApp en su organización |
| 3 | ¿Un sistema externo conectado por MCP puede abrir pedidos? | El de stock de Delta deja de poder leer respuestas y abre un pedido como «Integración Stock» | Sí, solo abrir. Siempre compartido y con su nombre. Responder y dar por resuelto quedan para personas |

**Propuesto, técnico.** Lo que no figura arriba y no salió de una decisión lo definió este chat; está en [Decisiones tomadas](#decisiones-tomadas).

## Las entregas y qué espera cada una

«Decía» es lo que pedía el plan anterior. «Espera» es lo que de verdad hace falta, comprobado en el código del 26/12.

| Entrega | Qué puede hacer la gente | Decía | Espera | Con qué arranca, sin rehacer después |
|---|---|---|---|---|
| **S1 · Pedir y ver** | Mandar un pedido con capturas, ver los suyos y en qué están, y reportar una falla desde el aviso. Plataforma los ve | N12, etapa 10, Módulos y Jira | **La pantalla:** el período de membresía (N0, chica y sin esperas) y Carpetas. **Los canales:** la parte de la Base de IA que trae cada uno | Jira simulado con el adaptador de verdad. El módulo se prende a mano, como hoy |
| **S2 · Conversar** | Leer lo que contesta Soporte, responder, decir si se arregló y borrar lo cerrado, con aviso en la campana | N1, N8, N11 y N12 | S1 | Cada respuesta, resolución y reapertura se guarda con id, episodio y fecha. Si N1 ya está, van a su historial; si no, la campana de hoy las arma al leer |
| **S4 · Parecidos** | Encontrar un pedido igual y sumarse | S3, N8 y N11 | S2, porque sumarse deja un mensaje | Búsqueda en PostgreSQL y D1. Nada de terceros |
| **S2b · Avisos por WhatsApp** | Enterarse sin abrir la app y elegir de qué | N8, N11 y Meta | S2. **Meta, solo para avisar pasadas las 24 horas** | Un interruptor propio detrás de un puerto del núcleo, que después implementan N8 y N11 |
| **S6 · Fallas automáticas** | Ver las fallas de su organización que el sistema reporta solo | S5 y el Centro | S2 | La captura y sus topes son del módulo |
| **S7 · Por el WhatsApp de la plataforma** | Pedir ayuda sin poder entrar a la app | S6 y el asistente de ese número | S1 y ser el único que toca la entrada de WhatsApp | Guiado con botones. Ese número hoy es un menú sin IA, y así alcanza |
| **S3 · Video** | Grabar la pantalla o mandar un video, con permiso explícito | Azure | S2. **Azure, solo para subir directo en producción** | La subida por partes pasa por nuestra Api. Después cambia el destino y no la pantalla |
| **S5 · Clasificación** | Nada nuevo a la vista: el pedido le llega ordenado al equipo | S4 | S1 y permiso para gastar en probarla | Un puerto como `IStructuredDocumentReader`, con su versión apagada. Sin IA, el pedido sale igual |

**S1 sale en dos partes.** Primero la pantalla, completa y usable. Los canales entran detrás, cada uno con su parte de la Base de IA, sin volver a tocar lo hecho ([cuándo anda cada uno](spec-parte-matriz-y-auditoria.md#cuándo-anda-cada-canal)). S1 se da por terminada con las dos.

**Orden:** S1 → S2 → S4 y S2b a la par → S6 y S7 a la par → S3 → S5. S2b y S7 tocan el WhatsApp de la plataforma: van en el mismo chat, una detrás de la otra.

**Qué espera a Jira de verdad.** Usar S1 en serio. Hace falta el acceso a SOP, que crea y carga Ezequiel; una dirección pública para recibir sus señales; y comprobar que las dos instalaciones que comparten SOP no se ven entre sí. Todo se programa y se prueba antes con el simulado. **Qué espera a Meta:** una sola cosa, que apruebe la plantilla `soporte_novedad`. S7 no la usa, porque ahí la persona escribe primero.

**Mientras tanto** ya existe una atención manual: el menú del número de la plataforma puede pasar a un equipo «Soporte» que atienden los operadores.

## Qué se construye en S1

### Quién ve qué (D1)

| Quién | Ve | Puede |
|---|---|---|
| Quien lo pidió, en su período actual | Los suyos, en cualquier estado | Pedir y seguirlo |
| Un compañero con `helpdesk.request` | Uno compartido y abierto, si llega por el enlace. Encontrarlos es S4 | Leer |
| `helpdesk.readall` | «De todos», también los privados y los cerrados | Leer, contar y exportar |
| Un operador con `platform.helpdesk.read` | Lo que cada organización le mandó a la plataforma | Leer. Contesta en Jira |
| Un cliente, una persona en su acceso personal o la página pública | Nada | — |

- **«Privado»** se elige al pedir y después no cambia. Deja al compañero afuera. No esconde el pedido a quien tiene `helpdesk.readall` ni al equipo de soporte, y la pantalla lo dice antes de enviar.
- **Lo que no se ve no existe:** 404 por identificador, por captura y por enlace, y tampoco suma en los totales.
- **La organización sale de la sesión.** Con dos empresas adentro, el pedido es de la organización, no de una empresa.
- **Quien vuelve no recupera lo de antes (D5).** La autoría se guarda con el período de membresía. Si la quitan y vuelve a entrar, «Míos» empieza vacío y sus privados viejos dan 404. Una suspensión conserva el período.

### En qué está un pedido

La persona ve cuatro estados: **Recibido**, **En curso**, **Resuelto** y **Eliminado**. Está recibido apenas se guarda, porque ya es de la plataforma aunque Jira esté caído. Si no se pudo pasar a Jira se entera Plataforma, no quien pidió. El número (SOP-284) aparece cuando existe.

### Cómo llega

```text
Pedido (base de la organización, con su salida en el mismo guardado)
  ├─► bandeja de Plataforma, en segundos, aunque Jira no conteste
  └─► turno de esa organización ─► Jira: crear el ticket ─► sumar las capturas
Jira cambia el estado ─► señal firmada ─► se relee el ticket ─► pedido, bandeja y aviso en vivo
```

- La salida a Jira anota cada paso antes de seguir. Si se corta sin respuesta, primero busca el ticket por su etiqueta y recién lo crea de nuevo tras dos búsquedas vacías separadas por cinco minutos.
- La señal no trae el dato: solo dice qué ticket mirar. Una que no es nuestra se descarta.
- A Jira van el título, el detalle, el tipo, las capturas, la organización, el nombre y el correo de quien pide, la pantalla y su ruta sin identificadores, la versión y el código de la falla. Nunca el teléfono. La pantalla lo muestra antes de enviar.
- **Las capturas se limpian al entrar:** se guardan sin los datos de la cámara ni la ubicación. Hoy el núcleo no lo hace.

### Reportar una falla

Hoy, ante un error del servidor, el aviso ofrece «Copiar código». Con Soporte prendido suma «Reportar el problema», que abre «Nuevo pedido» como problema, con la pantalla y el código ya puestos. Cancelar vuelve a donde estaba, con lo escrito. No aparece en un error de validación.

### Topes

Los fija Plataforma en su pantalla, con estos valores de entrada: 10 pedidos por hora por persona o integración, 5 capturas por pedido, 5 MB cada una (PNG o JPEG) y 90 días de conservación después de cerrado. El tope por hora es uno solo para todos los canales.

## Pantallas ✓

Mandan los 36 tableros V3F aprobados y, en las listas, los LC3 de la decisión 327. El [diseño](diseno-v3f.md#qué-tablero-manda-hoy) dice qué cambia en cada uno para quedar como la app de hoy.

| Tablero | Qué se toma en S1 |
|---|---|
| `LC3-V3F-Pedidos` · `V3F-Pedidos` | La lista, «Míos / De todos», filtros y vacío inicial y tras el reingreso |
| `V3F-Nuevo` | El alta con «Privado», capturas y lo que recibe el proveedor. Sin video |
| `V3F-Detalle` | El panel con el pedido y sus capturas. Sin respuestas ni «Avisos del pedido» |
| `V3F-Falla` · `SO-Reporte` | El aviso de hoy, con «Reportar el problema» |
| `V3F-Limites` | Las tarjetas «Pedidos», «Capturas» y «Pedidos cerrados» |
| **`SO-Ayuda`** · nuevo, falta aprobar | El Asistente ayuda, ofrece el pedido y contesta en qué quedó, en la app y por WhatsApp. Reemplaza a `V3F-Inicio` |
| **`Plat-SO-Pedidos`** · nuevo, falta aprobar | Lo que ve un operador: la lista y un pedido |

Cada uno con su par `M-`, en es y en, con carga, vacío, error, sin permiso y módulo apagado.

## Contrato ✓

S1 completa. Lo de S2 a S7 está en [su parte](spec-parte-contratos-y-pruebas.md#contrato-de-las-entregas-siguientes).

**De la organización:** `/api/organization/helpdesk`, con `[Access(Access.Business)]`, `[FeatureGate("helpdesk")]` y `helpdesk.request`. Todo con `no-store`.

| Método y ruta | Permiso además | Entra | Sale |
|---|---|---|---|
| `GET limits` | — | — | 200 · topes, tipos de captura y si hay dónde guardarlas |
| `GET requests` | `helpdesk.readall` si `scope=all` | `scope=mine\|all`, `search` (título o número), `type`, `status`, `createdFromUtc`, `createdToUtc`, `sort`, `page`, `pageSize` | 200 · página con id, número, tipo, título, estado y su fecha, alta, si es privado y, en `all`, quién lo pidió |
| `GET requests/{id}` | la regla D1 | — | 200 · lo anterior más detalle, origen, pantalla, capturas y `can` |
| `POST requests` | — | multipart: `type`, `title` (120), `description` (4.000), `visibility`, `screen?`, `screenPath?`, `lastTraceId?`, `files[]`, con `Idempotency-Key` | 202 · id, título y estado |
| `GET requests/{id}/captures/{fileId}` | la regla D1 | `variant` | 200 · la imagen |

**De Plataforma:** `/api/platform/helpdesk`, con `[Access(Access.Platform)]` e `[InstalledModuleRoute]`.

| Método y ruta | Permiso | Sale |
|---|---|---|
| `GET requests` | `platform.helpdesk.read` | 200 · página con organización, título, tipo, estado, si falta pasarlo a Jira y el enlace. Filtra por organización, tipo, estado y salida |
| `GET requests/{id}`, `GET requests/{id}/captures/{fileId}` | `platform.helpdesk.read` | 200 · entra a la organización con `PlatformActionGuard` y deja un `SecurityEvent` por apertura |
| `GET settings`, `PUT settings` | `platform.settings.manage`; el `PUT`, con segundo factor reciente, `version` y `reason` | 200 · los cuatro topes y su versión |

**De Jira:** `POST /webhooks/helpdesk/jira`, anónima, firmada y con cuota por IP. 204 al guardar la señal o al descartar una ajena o repetida, 401 con firma inválida, 413 si es grande y 503 si no se pudo guardar.

**Errores.** `Helpdesk.Request.NotFound` (404), `Helpdesk.Request.HourlyLimitReached` (429, con `Retry-After`), `Helpdesk.Request.TooManyFiles` y `Helpdesk.Request.FileTypeNotAllowed` (400, en su campo), `Helpdesk.Request.FileTooLarge` (413), `Helpdesk.Request.FilesUnavailable` (409) y `Helpdesk.Webhook.InvalidSignature` (401). Módulo apagado, 404. Sin permiso, 403.

**Repetición.** `POST requests` usa `DurableReference`, como la carga de un formulario: la misma clave devuelve el mismo pedido y, si la persona perdió el acceso o cambió de período, 404. Nada de S1 edita un pedido; los topes se editan con versión.

## Datos ✓

| Tabla | Base (H01) | Qué guarda |
|---|---|---|
| `tenant.HelpdeskRequests` | operativa | El pedido: autor, período y credencial como identificadores sueltos, origen, tipo, título, detalle, visibilidad, contexto, estado con su fecha, número e id de Jira, y la salida (`DeliveryState`, `Attempts`, `NextAttemptAtUtc`, `RefreshPendingSinceUtc`) |
| `tenant.HelpdeskRequestFiles` | operativa | El vínculo con `StoredFiles`, su posición y el adjunto en Jira |
| `tenant.HelpdeskParticipants` | operativa | Quién participa y en qué período. En S1, solo el autor. «Míos» sale de acá y S4 suma a quienes siguen |
| `platform.HelpdeskTickets` | central | Lo que ve Plataforma y con qué se ubica una señal: pedido, organización, título, tipo, origen, si es privado, estado, salida, número e id de Jira. **Sin el detalle ni las capturas** |
| `platform.HelpdeskSettings` | central | Los cuatro topes |

- **Aislamiento.** Las de `tenant`, con `ITenantOwned`, `FORCE RLS` y claves foráneas compuestas por organización. Un `mt_app` sin organización fijada no lee ninguna.
- **Ubicación.** Ninguna clave foránea ni transacción une las dos bases: el pedido y la bandeja se hablan por mensajes. Las cinco se suman al [inventario](../almacenamiento/10-almacenamiento-hibrido/inventario.md#tablas).
- **Índices.** `(TenantId, PeriodId, RequestId)` en participantes; `(TenantId, <campo>, Id)` por cada orden; trigramas del título; parciales para lo que falta mandar o releer; y único por id de Jira en la central.
- **Colas.** Una propia, `helpdesk`, porque espera a un proveedor. `helpdesk.deliver-requests` y `helpdesk.refresh-requests` van por turno de cada organización. `helpdesk.publish-request` copia a la bandeja y va en `work`. Al arrancar se retoma lo pendiente, sin recorridos. Las tres entran a `scripts/despliegue/recuperar-colas.sql` en la misma entrega.
- **Datos personales.** El texto es de la organización y se borra a los días que fija el tope, contados desde que se cerró. Al darse de baja la cuenta se quita el autor y queda el pedido. La bandeja borra su fila con el pedido. **Lo que ya fue a Jira queda en Jira:** lo dice la pantalla y lo suma el [procedimiento de baja](../../operations/runbook.md).
- **Limpieza.** `helpdesk.retention`, diaria. La central dice qué organizaciones tienen algo vencido y entra solo a esas.
- **Dos versiones.** Todo es nuevo y el módulo nace apagado: se prende cuando ya no quedan copias viejas. El período entra un despliegue antes. Si N1 no lo hizo, la migración de S1 repite el reparto y agrega la restricción de N0. `Helpdesk` va al final de `LiveNoticeKind` y se emite un despliegue después de saber leerlo.
- **Volumen.** Unos pocos pedidos por persona y miles por organización grande. Lista y totales salen de una sola consulta con índice. Una organización que manda mil no frena a otra: el turno la hace esperar a ella. En reposo no hay ninguna consulta periódica.

## Pasos ✓

El detalle, con archivos, modelo y prueba, está en el [plan](plan.md).

| Orden | Back | Front |
|---|---|---|
| 1 | K1 · contrato, permisos y módulo | Tipos y clientes generados |
| 2 | Pedido, visibilidad, capturas y topes | Lista, detalle y alta |
| 3 | Bandeja de Plataforma, salida a Jira y señal | Reportar una falla, bandeja y topes |
| 4 | Lecturas, reporte, acción, ayuda y preguntas | Contexto del ícono y tarjeta |

## Aceptación de contrato

### SP-01 · Un envío, un pedido

**Prueba.** Tocar «Enviar» dos veces, perder la respuesta y repetir con la misma clave desde otra copia de la Api.

**Resultado exigido.** Un pedido, una fila en la bandeja, un ticket y una sola copia de cada captura.

### SP-02 · Privado

**Prueba.** Lucía crea uno privado y uno compartido. Bruno, con `helpdesk.request`, abre los dos enlaces y una captura de cada uno. Repetir con `helpdesk.readall` y al quitárselo.

**Resultado exigido.** El privado y su captura dan 404 a Bruno, igual que uno inventado. Con lectura total los ve. Al quitarla, dejan de verse también por enlace. Los totales nunca lo delatan.

### SP-03 · Dos organizaciones

**Prueba.** Lucía trabaja en Delta y en Bosque. Abrir en una lo de la otra por lista, búsqueda, enlace y captura, y cambiar de organización con la lista abierta.

**Resultado exigido.** 404 y cero filas ajenas. La pantalla no deja nada de la anterior.

### SP-04 · Vuelve a entrar

**Prueba.** Quitar a Lucía e invitarla de nuevo con el mismo rol. Mirar «Míos», abrir su privado viejo y repetir el envío anterior con su clave. Aparte, suspenderla y reactivarla.

**Resultado exigido.** «Míos» vacío, 404 en el privado y en la repetición, y ningún pedido nuevo. Tras la suspensión conserva lo suyo.

### SP-05 · Jira caído

**Prueba.** Apagar el simulado, crear tres pedidos y prenderlo a los diez minutos.

**Resultado exigido.** La persona ve «Recibido» y Plataforma, los tres con «Falta pasarlo a Jira». Al volver sale un ticket por pedido, sin tocar nada.

### SP-06 · Jira contestó y no nos enteramos

**Prueba.** Cortar después de crear el ticket y después de subir la segunda captura. Repetir con dos copias.

**Resultado exigido.** Se encuentra el ticket y se sube solo lo que faltaba. Dos tickets con la misma etiqueta se frenan y avisan a Plataforma, sin mandar más datos.

### SP-07 · Cambia de estado

**Prueba.** Mover el ticket a En curso y a Resuelto. Mandar la señal repetida, desordenada, con mala firma y de otra instalación.

**Resultado exigido.** La lista y el panel se actualizan solos, sin volver atrás. Mala firma, 401. La ajena no guarda ni consulta nada.

### SP-08 · Plataforma

**Prueba.** Un operador con `platform.helpdesk.read` abre un pedido y una captura. Otro sin el permiso lo intenta por pantalla y por la ruta.

**Resultado exigido.** El primero los ve y queda un evento de seguridad por apertura. El segundo recibe 403. Ninguno puede cambiar nada.

### SP-09 · Capturas

**Prueba.** Subir un ejecutable renombrado, una de 6 MB, seis juntas, la misma dos veces y una foto con ubicación. Repetir sin almacenamiento.

**Resultado exigido.** Cada rechazo en su campo, sin perder lo escrito. La foto se guarda y se manda sin la ubicación. Sin almacenamiento se puede enviar el texto.

### SP-10 · Tope por hora

**Prueba.** Con nueve pedidos hechos, mandar dos a la vez, uno desde la pantalla y otro desde el Asistente, en dos copias.

**Resultado exigido.** Entra uno. El otro dice cuándo puede volver a intentar y conserva el borrador.

### SP-11 · Módulo apagado

**Prueba.** Apagarlo con un pedido por salir a Jira y prenderlo al día siguiente. Repetir con otra organización prendida.

**Resultado exigido.** Todo da 404 y desaparece del menú, del Asistente y de MCP. Nada sale mientras dura. Al volver sale una vez. La otra organización no se entera.

### SP-12 · Reportar una falla

**Prueba.** Provocar un error del servidor con un formulario a medio cargar, reportarlo, cancelar y volver a reportar.

**Resultado exigido.** El pedido lleva la pantalla y el código, sin el diagnóstico. Al cancelar sigue lo cargado. En un error de validación el botón no está.

### SP-13 · El mismo dato por todos los canales

**Prueba.** Hacer las [preguntas](spec-parte-matriz-y-auditoria.md#las-preguntas) por la pantalla, el Asistente, WhatsApp y MCP. Repetirlas sin el permiso y quitándolo a mitad de camino.

**Resultado exigido.** Los mismos pedidos y los mismos números. Lo personal no existe por MCP, tampoco llamándolo por su nombre. Sin permiso, ningún dato ni cantidad.

### SP-14 · Pedir desde el chat

**Prueba.** Contar un problema, seguir la ayuda, decir que sigue igual y tocar «Enviar a soporte» dos veces. Repetir escribiendo «sí», pidiéndolo privado y con una propuesta vieja.

**Resultado exigido.** Un pedido con las palabras de la persona y sin datos inventados. Un «sí» no envía. El privado abre la pantalla. La vieja no envía nada.

### SP-15 · Baja y conservación

**Prueba.** Dar de baja la cuenta de Lucía. Vencer un pedido cerrado y otro que se reabrió ese día.

**Resultado exigido.** Queda el pedido sin su nombre. Se borra solo el cerrado, con sus capturas y su fila de la bandeja. Jira no se toca.

**Dónde quedan D1 a D5.** D1, en SP-02. D2 y D4, en [S6 y S2](spec-parte-contratos-y-pruebas.md). D3, en S7. D5, en SP-04 y sus [reglas](spec-parte-contratos-y-pruebas.md#d5-historial-al-volver-a-la-organización).

## Acciones del asistente ✓

| Acción | Se confirma | Entrega |
|---|---|---|
| `helpdesk.create@1` · Enviar un pedido a soporte | botón. Sube a pantalla si es privado o el detalle no entra en la tarjeta | S1 |
| `helpdesk.settings.edit@1` · Cambiar un tope | pantalla, con segundo factor | S1, con los cambios preparados de Plataforma (E4 de la Base de IA) |
| `helpdesk.reply@1`, `helpdesk.confirm@1` · Responder y decir si se arregló | botón | S2 |
| `helpdesk.remove@1` · Eliminar un pedido cerrado | pantalla, porque borra | S2 |
| `helpdesk.join@1` · Sumarse a un pedido | botón | S4 |

Lecturas, reporte, exclusiones y sus pruebas: [matriz](spec-parte-matriz-y-auditoria.md#matriz-por-operación).

## Qué verificar al arrancar ✓

| Qué | Qué asume esta spec |
|---|---|
| Período de membresía (N0) | `Member.PeriodId`, que se lee con `IMemberReader.FindByUserIdAsync` y nunca sale por la Api. Cambia al volver a entrar, sigue al suspender y ya lo tienen los miembros de hoy |
| Base común de IA | Antes de consultar, E1a: `Exposure`, `Routes`, `Screen` y los textos en el módulo. Antes del botón, E3: `ConfirmIn` e `IAssistantActionWriter` |
| Carpetas | El menú y el marco ya integrados. Soporte suma un lugar al pie, sobre Administración |
| Nombre del módulo | Si Módulos ya entró, `helpdesk` trae su nombre y su descripción para la oferta |
| Jira | Que SOP acepte Error y Tarea, la firma de sus señales y el filtro por etiqueta. Antes de usarlo en serio, no antes de programar |

## Decisiones tomadas

Técnicas, para no volver a preguntarlas:

- **La bandeja de Plataforma no depende de Jira.** Es un mensaje a la plataforma, como una consulta a su número, que hoy ya se guarda en la central. Sin ella, S1 no se podría usar ni probar sin Jira.
- **El detalle no se copia a la central.** Para leerlo, el operador entra a la organización y queda registrado, igual que con dominios e integraciones.
- **El Jira simulado es un servidor aparte,** en `TestFeatures`, que usan las pruebas, el recorrido y `aspire run`. Muestra los tickets y deja moverlos. La app le habla con el mismo adaptador que a Jira.
- **Sin Jira configurado, el módulo no se ofrece.** A medio configurar, la Api no arranca.
- **`helpdesk.delete` entra en S2,** cuando hay algo que borrar. Un permiso sin uso no se crea.
- **«Actualizar» en S1 vuelve a leer la lista.** Pedirle a Jira que se ponga al día es de S2.
- **El chat no lleva las fotos** que la persona le mandó al Asistente: la tarjeta ofrece abrir la pantalla para sumarlas.

## Fuera de esta etapa

Atención de clientes finales, un Jira por organización, dejar de seguir, adjuntar en una respuesta, varios videos, audio en la grabación, contestar desde la bandeja de Plataforma, avisos por correo (D4 no los aprobó) y borrar en Jira.

## Cómo se cierra ✓

Cada entrega cierra con sus casos, sus preguntas por canal y su documentación: ficha `docs/features/soporte.md` con la matriz vigente, manual `docs/manual/soporte/` con «Para probar», artículos de ayuda, guía para quitarlo, configuración de Jira y privacidad. S1 suma: otra organización en cada ruta, dos copias con versiones distintas, Redis cortado en una sola copia, RabbitMQ perdido, el módulo quitado una vez con la base vacía y cero consultas periódicas en reposo. Los [límites de la auditoría](spec-parte-matriz-y-auditoria.md#auditoría) se miden en la verificación. Jira, Meta y Azure reales se prueban aparte, con autorización, y no se dan por probados con un simulado.

## Requisitos previos

Para la pantalla: el período de membresía (N0) y Carpetas en `main`, y `Plat-SO-Pedidos` aprobado. Para los canales: la Base común de IA y `SO-Ayuda` aprobado. No espera la etapa 10, Módulos, N1 a N12, Jira ni Meta.

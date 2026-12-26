# Módulos y suscripciones (spec)

_Fecha de origen · 2026-12-16_

**Estado:** pendiente · puesta al día el 26/12/2026 contra el código del back `34a43b6ec` y del front `cf26824e`. Nada de esto está programado. El trabajo 11, K1 y Carpetas ya están en `main`: la entrega 1 arranca con el aviso del coordinador.

La organización ve qué módulos tiene y hasta cuándo, pide uno, y Plataforma lo aprueba o lo rechaza. Después se suman la prueba gratis, los precios y los topes, y al final el cobro.

| Qué buscás | Dónde |
|---|---|
| La entrega 1 completa: qué se construye, contrato y datos | acá |
| Los casos con que se acepta | [casos](spec-parte-casos.md) |
| Cada operación en cada canal, y las preguntas con que se cierra | [canales](spec-parte-canales.md) |
| Contrato y datos de las entregas 2 a 5 | [datos y contrato](spec-parte-datos-y-contrato.md) |
| Lo que el cobro no puede romper (MS-01 a MS-16) | [invariantes](spec-parte-invariantes.md) |
| Reactivación de WhatsApp y qué comprobar con Mercado Pago | [pasos y verificar](spec-parte-pasos-y-verificar.md) |
| Tareas, archivos y pruebas | [plan](plan.md) |

## Qué está decidido

**Por Ezequiel. No se vuelve a preguntar.**

- **D1 a D7** y las 13 pantallas, el 16/12 ([ADR 0069](../../decisions/0069-modulos-y-suscripciones.md)). Una prueba gratis por módulo, sin tarjeta. Dejar de ofrecer no quita lo que alguien ya tiene. Un pedido aprobado prende el módulo sin cobrar. Por MCP solo se consulta.
- **El 26/12:** no espera la etapa 10. Funciona por pantalla, Asistente, WhatsApp y MCP. Lo simple se confirma con un botón en el chat, y lo delicado abre la pantalla completa. Primero ver y pedir, sin cobrar. Mercado Pago, al final.
- **También el 26/12,** sobre esta spec:

| # | Decisión | Para qué |
|---|---|---|
| P1 | Un permiso aparte, «Ver módulos», que de entrada tiene el Dueño y se lo da a quien quiera. Desde la entrega 2 incluye el precio publicado | Preguntar hasta cuándo se tiene algo no obliga a poder pedirlo, y una integración que solo mira no recibe gestión |
| P2 | Un módulo con fecha de fin se puede volver a pedir antes de que venza | Que no haya un corte en el medio |
| P3 | «Apagar» y «Cambiar la fecha», en la ficha de Plataforma, valen también sobre lo que se prendió al aprobar un pedido | Hoy la ficha solo edita la fila de Plataforma: el módulo seguiría prendido después de tocar «Apagar», y una fecha mal puesta no se podría corregir |
| P4 | Un correo una semana antes de que un módulo se termine, y otro ese día o cuando lo apaga Plataforma. Entra con la entrega 2 | Que no se enteren cuando ya no pueden entrar, y que sepan por qué se cortó |
| — | Las dos listas sin precio, `MS-E1-Modulos` y `MS-E1-Catalogo`, con su `M-`, en Genérico | En la entrega 1 no hay precio que mostrar |
| — | Once frases de pantallas ya aprobadas cambian ([cuáles](diseno.md#frases-que-cambian)) | Confundían al leerlas |

Las técnicas están en [Decisiones tomadas](#decisiones-tomadas).

## Qué leer ✓

1. **El código de hoy:** [`PlatformFeatureWriter.cs`](../../../src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformFeatureWriter.cs), [`TenantFeatureRow.cs`](../../../src/ArquitecturaBaseMultitenant.Application/Models/Features/TenantFeatureRow.cs), [`TenantFeatureRepository.cs`](../../../src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Repositories/TenantFeatureRepository.cs) y [`TenantFeatureMultipleSourcesTests.cs`](../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Features/TenantFeatureMultipleSourcesTests.cs).
2. **Decisiones:** [0069](../../decisions/0069-modulos-y-suscripciones.md), [0060](../../decisions/0060-dos-versiones-conviven.md), [0068](../../decisions/0068-acciones-del-asistente.md) y [0074](../../decisions/0074-ia-integral-reportes-y-mcp.md).
3. **Cómo se declara lo de cada canal:** `ia-base-comun/spec-parte-declaracion.md`, de la Base común de IA.
4. **Fichas:** [módulos habilitados](../../rules/modulos-habilitados.md), [permisos](../../rules/permisos.md), [guardado](../../rules/guardado.md), [concurrencia](../../rules/concurrencia.md), [idempotencia](../../rules/idempotencia.md), [multitenancy](../../rules/multitenancy.md), [fechas y zonas](../../rules/fechas-y-zonas.md) y [migración](../../guides/migracion.md).
5. **Código para copiar:** un pedido que resuelve Plataforma, de `AccountRecoveryRequest.cs`, `PlatformRecoveryDecisionService.cs`, `PlatformRecoveriesController.cs` y, en el front, `src/areas/platform/recoveries/`. Una tabla global que administra cada organización, de `TenantDomain` y su reader.

## Qué se construye

### Entrega 1 · Ver y pedir

**En la organización, Administración → Módulos.** La página es del núcleo: anda con todos los módulos apagados.

- **Qué lista:** lo que Plataforma ofrece, y lo que la organización tiene, tuvo o pidió. Lo que nunca se ofreció ni se prendió no aparece.
- **De cada uno:** nombre, para qué sirve, si está prendido, hasta qué día, por qué vía (Plataforma, cortesía o pedido aprobado) y qué pasa mientras está apagado. «Hasta el 31/01» incluye todo ese día en la zona de la organización.
- **Con dos vías vigentes** vale la que termina más tarde. Si una no vence, no hay fecha de fin.
- **Cuando se termina** dice qué día, y si lo apagó Plataforma. Los datos siguen guardados con sus plazos de siempre.
- **Pedir:** una confirmación, sin texto libre y sin cargo. Un solo pedido pendiente por módulo, que se cancela mientras espera. Volver a pedir después de cancelar reabre el mismo.
- **Pedir para seguir (P2):** el cuadro dice hasta cuándo lo tiene hoy. Aprobar nunca acorta.
- **Seguir el pedido:** enviado, aprobado, rechazado con el motivo que escribió Plataforma, o cancelado. El último queda a la vista en el detalle. Si dejaron de ofrecerlo mientras esperaba, lo dice.
- **Quién:** «Ver módulos» consulta, y se le dice quién puede pedir. «Administrar módulos» lo incluye, y además pide y cancela. Poder pedir un módulo no da permiso para usarlo.
- **Para lo demás,** el correo de soporte que Plataforma ya carga en su configuración.

**En Plataforma, Gestión → Módulos.**

- **Catálogo:** todos los módulos instalados. De cada uno, si se ofrece, cuántas organizaciones lo usan y cuántos pedidos esperan. Al instalar no se ofrece ninguno. **En esta entrega, ofrecer es dejar que lo pidan:** separarlo tiene sentido cuando haya otra forma de tenerlo.
- **Dejar de ofrecer** pide motivo y segundo factor, y avisa cuántas lo usan y cuántos pedidos esperan. Cierra los pedidos nuevos, también para seguir. Lo prendido sigue hasta su fecha. Un pedido que esperaba no se puede aprobar hasta volver a ofrecerlo, pero sí rechazar o cancelar.
- **Pedidos:** los pendientes primero, con búsqueda por organización y filtros por estado y módulo. Cada uno muestra la dirección de la organización, porque dos pueden llamarse igual, qué tiene hoy y la respuesta anterior.
  - Aprobar pide un motivo interno y acepta un último día. Sin fecha, no vence.
  - Rechazar pide un solo texto, el que lee la organización, como en el tablero aprobado.
  - Si alguien tocó ese módulo en la ficha con el pedido abierto, la decisión no se guarda y hay que mirarlo de nuevo.
  - Con la organización suspendida no se aprueba. Al cerrarla, sus pedidos pendientes se cancelan.
- **La ficha de una organización, pestaña Módulos:** cada módulo con sus vías y sus fechas. Prender, cambiar la fecha y apagar siguen acá. Con la organización suspendida o cerrada solo se puede apagar.
- **Quién deshace.** Apagar y cambiar la fecha son de «Administrar organizaciones», como hoy. Quien solo administra módulos aprueba y rechaza.
- **Los pendientes llegan solos:** a la campana y a «Para resolver» de quien puede resolverlos.

**El correo.** Al resolver, le llega a cada persona activa con «Administrar módulos», en su idioma: a su principal verificado si no lo administra otra organización, y si no, a otro verificado. Quien no tiene ninguno lo ve en la página, y el cuadro no le promete un correo. Dice el resultado, la fecha que rige o el motivo público. Con la organización suspendida no sale. Por WhatsApp espera la plantilla de Meta.

**En los canales.** «¿Qué módulos tenemos y hasta cuándo?» y «¿en qué quedó mi pedido?» se contestan igual en el Asistente, en WhatsApp del empleado y por MCP. «Quiero Formularios» arma el pedido y se confirma con un botón. Todo está en [canales](spec-parte-canales.md).

### Las entregas que siguen

| Entrega | Qué suma | Cuándo puede arrancar | Tickets |
|---|---|---|---|
| **2 · Prueba, precios y topes** | Probar gratis una vez, precio publicado, topes incluidos y excepciones por organización, con sus dos plazos en Configuración. Avisar antes de que un módulo se termine, y decirle a Plataforma a quién se le termina | La 1 en `main` | KAN-786, 787, 788 |
| **3 · WhatsApp apagado y de vuelta** | El apagado de emergencia frena también los trabajos sin sesión. Al reactivar, una persona revisa lo que quedó esperando | El apagado, ya: K1 está en `main`. La reactivación, con la 1 en `main` | KAN-497, 825 |
| **4 · Mercado Pago en Prueba** | Suscribirse, cambiar la tarjeta, darse de baja y conciliar | La 2 en `main`. El proveedor simulado no espera. El real necesita la cuenta de prueba | KAN-789, 790 |
| **5 · Exportar y borrar** | Llevarse los datos de un módulo apagado y borrarlos con aviso | Decidir cuánto se guardan | KAN-573, 791 |

**Hasta la entrega 5 no se borra nada** y ninguna pantalla promete una fecha de borrado.

La 1 no se rehace con las que siguen. El derecho ya admite una fila por vía. La respuesta de la organización solo suma campos opcionales. Y qué se puede hacer lo dice el servidor en `can`.

**Antes de la 4 hay que decidir** qué pasa con el cobro de una organización suspendida: hoy seguiría pagando sin poder entrar a darse de baja.

### Qué espera de verdad

| Se decía que esperaba | Queda | Por qué |
|---|---|---|
| Mudar organizaciones de base (H02 a H10) | No espera: está frenado | Todo vive en la central, en un guardado. Alcanza con la fila de cada tabla en el inventario |
| H01 | Hecha | [Inventario](../almacenamiento/10-almacenamiento-hibrido/inventario.md), con 192 tablas ubicadas |
| E10 y RabbitMQ en la nube | No espera | La entrega 1 no suma mensajes. Las diez familias ya andan en local |
| Trabajo 11 | Ya está en `main` | Cambió los mismos dos archivos: `PlatformFeatureWriter.cs` e `IModuleActivationObserver.cs` |
| Carpetas y K1 | Ya están en `main` | Cambiaron el marco del front y los archivos del catálogo: se parte de esa versión |
| **Base de IA, por partes** | **Esperan solo los canales** | Preguntar, con su E1a. WhatsApp, con E2. Pedir con un botón, con E3. La página y Plataforma no la esperan |
| **Mercado Pago** | **Espera la entrega 4** | Cuenta de prueba, claves que carga Ezequiel y dirección pública (KAN-789) |
| **Cobrar de verdad** | **Espera la factura de Plataforma** | KAN-802. Todo lo demás se termina y se prueba sin eso |

### Qué trae un módulo para poder venderse

Lo usan los cuatro de hoy, y después Soporte y Automatizaciones. Sumar uno no toca el núcleo.

1. **Su declaración** en un `IFeatureDefinitionContributor`: clave, alcance de organización y apagado de entrada. Con tres textos en es y en: nombre, para qué sirve y qué pasa mientras está apagado. Con eso aparece en el Catálogo como «No se ofrece».
2. **Qué sigue andando con el módulo apagado.** Eso es del núcleo y no lleva su compuerta.
3. **Si tiene trabajo esperando,** un `IModuleActivationObserver` que solo manda mensajes. Nunca escribe en tablas del módulo dentro del guardado de Plataforma.
4. **Ningún precio, plan ni pregunta por la suscripción.** Solo mira si está prendido.

Desde la entrega 2 declara además qué topes se muestran. Desde la 5, cómo se exportan y se borran sus datos.

## Pantallas ✓

Mandan las 13 parejas MS y las cinco listas compactas LC2-MS aprobadas ([diseño](diseno.md)). La entrega 1 usa siete, sin lo que todavía no existe:

| Tablero aprobado | Qué se programa ahora | Qué no aparece |
|---|---|---|
| `LC2-MS-Modulos` y `MS-Modulos` | Lista, detalle, menú ⋮, pedido enviado, rechazado y cancelado, prendido hasta una fecha, terminado y apagado por Plataforma. Carga, vacío, error y sin permiso | Precio, prueba, suscripción, tarjeta y exportar |
| `MS-Pedir` | Entero: pedir, cancelar, motivo, ya lo pidió otra persona y propuesta del Asistente | — |
| `LC2-MS-Catalogo` y `MS-Catalogo` | Lista, detalle y «Cambiar oferta» con motivo | Precios, pedir aparte, probar, suscribirse y suscripciones activas |
| `MS-Ficha` | Quién cambió la oferta, cuándo y por qué, en el detalle del catálogo | El historial de precios |
| `LC2-MS-Pedidos` y `MS-Pedidos` | Entero, con organización suspendida y cerrada, oferta retirada y pedido ya resuelto por otra persona | — |
| `LC2-MS-Organizacion` y `MS-Organizacion` | Orígenes, con «Apagar» y «Cambiar la fecha» | Topes |
| `MS-Mensajes` | Pedido aprobado y rechazado, por correo | Los otros seis avisos y WhatsApp |

**Dos listas cambian su segunda columna,** porque mostraban el precio: en la organización va hasta cuándo y en el catálogo, cuántas la usan. Las dibujé en `MS-E1-Modulos` y `MS-E1-Catalogo`, con su `M-`. **Aprobadas el 26/12.** Unas pocas frases de las otras cambian, y están en [diseño](diseno.md#frases-que-cambian). **Manda sobre el dibujo:** mientras carga van el encabezado y el aro, como en toda la app, y no renglones grises.

## Contrato ✓

Todas las rutas son del núcleo, sin `[FeatureGate]`. Las de la organización llevan `[Access(Business)]` y sacan la organización del claim. Las de Plataforma llevan `[Access(Platform)]`. Cada una vuelve a mirar permiso y estado al ejecutar.

| Id | Ruta | Permiso | Pide | Devuelve |
|---|---|---|---|---|
| O01 | `GET /api/organization/modules?key=` | `modules.read` | — | 200 `[OrganizationModuleResponse]` |
| O03 | `POST /api/organization/modules/{key}/requests` `[Idempotent]` | `modules.manage` | `{}` | 201 `{id}`, con `Location` a O01 y su `key` |
| O04 | `DELETE /api/organization/modules/requests/{id}?version=` | `modules.manage` | — | 204 |
| P01 | `GET /api/platform/modules` | `platform.modules.read` | — | 200 `[PlatformModuleResponse]` |
| P03 | `PUT /api/platform/modules/{key}` | `platform.modules.manage` | `{offered, version, reason}` | 200 `VersionResponse` |
| P05 | `GET /api/platform/modules/requests/paged` | `platform.modules.read` | `status`, `key`, `search`, página y orden | 200, una página |
| P06 | `GET /api/platform/modules/requests/filter-counts` | `platform.modules.read` | los mismos filtros | 200, conteos |
| P07 | `POST /api/platform/modules/requests/{id}/approve` `[Idempotent]` | `platform.modules.manage` | `{version, reason, expiresOn?}` | 200 `VersionResponse` |
| P08 | `POST /api/platform/modules/requests/{id}/reject` `[Idempotent]` | `platform.modules.manage` | `{version, publicReason}` | 200 `VersionResponse` |
| P12 | `GET /api/platform/tenants/{id}/features` (se amplía) | `platform.tenants.read` | — | suma `name`, `on`, `endsOn?`, `approvedVersion?`, `rows[]` y `can[]` |
| P20 | `PUT /api/platform/tenants/{id}/features/{featureKey}` (se amplía) | `platform.tenants.manage` | suma `approvedVersion?` | 200 `VersionResponse` |

**`OrganizationModuleResponse`:** `{key, name, description, whenOff, offered, state, available, endsOn?, endedOn?, endedBy?, sources[], request?, can[]}`.

- `state`: `Off`, `Requested`, `Rejected` u `On`. Prendido gana siempre, y un rechazo cuenta solo si es posterior al último fin. Es la única cuenta del estado y la usan todos los canales.
- `available`: falso si está prendido pero cortado por emergencia. La pantalla dice «No disponible por ahora», nunca «Apagado».
- `endsOn` es el último día con uso. Sin valor y prendido, no vence. `endedOn`, solo si está apagado y antes lo tuvo, con `endedBy`: `Date` si llegó su fecha, o `Platform` si lo apagaron antes.
- `sources[]`: `{source, endsOn?}`, con `Platform`, `Courtesy` o `Request`.
- `request`: el último de ese módulo, `{id, state, requestedAtUtc, decidedAtUtc?, publicReason?, version}`, también si se canceló. Nunca lleva el motivo interno ni quién decidió. Quién lo pidió está en la Auditoría.
- `can`: `request` y `cancelRequest`. Vacío para quien solo puede ver y para una credencial, aunque tenga «Administrar módulos».

**`PlatformModuleResponse`:** `{key, name, offered, organizationsOn, pendingRequests, version, lastChange?: {atUtc, by, reason}}`. Versión 0 si nunca se tocó.

**Un pedido en la bandeja:** `{id, tenantId, organizationName, organizationSlug, organizationStatus, key, moduleName, offered, state, requestedBy, requestedAtUtc, decidedBy?, decidedAtUtc?, reason?, publicReason?, expiresOn?, on, endsOn?, previous?, version, can[]}`. `requestedBy` y `decidedBy` son `{id, name?}`: sin nombre, la cuenta se dio de baja. `on` y `endsOn` son del módulo hoy. `previous` es la última respuesta a esa organización por ese módulo. Ordena por organización, estado y fecha del pedido.

**`can` en Plataforma:** `approve` y `reject` en un pedido, y `enable`, `changeDate` y `disable` en la ficha. Vacío para quien solo mira. Lo calcula la misma `OrganizationModuleStatePolicy` que usa la organización: la pantalla no deduce nada.

**`rows[]` de P12:** `{source, active, since?, endsOn?}`. Los campos de siempre siguen hablando de la fila de Plataforma, así el cliente anterior no cambia. Con `enabled: false`, o con una fecha, P20 exige `approvedVersion` si hay una aprobada vigente: la termina, y queda solo lo de Plataforma. Sin ese dato, o con otro, responde 409. Prender sin fecha no la toca.

**Errores nuevos,** en `Errors.resx` y su `.en`:

| Código | Tipo | Cuándo |
|---|---|---|
| `Features.Module.NotFound` (ya existe) | 404 | clave que no existe, o que esta organización no puede ver. Gana sobre los demás: no confirma qué módulos hay |
| `Features.Request.NotFound` | 404 | no existe o es de otra organización |
| `Features.Request.NotAllowed` | 409 | no se ofrece. También al aprobar |
| `Features.Request.AlreadyPending` | 409 | ya hay un pedido pendiente de ese módulo |
| `Features.Request.AlreadyOn` | 409 | pedir algo prendido sin fecha de fin |
| `Features.Request.NotPending` | 409 | ya se resolvió o se canceló |
| `Features.Request.ExpiryInPast` | 400 en `expiresOn` | la fecha ya pasó en la zona de la organización |
| `Features.Request.ExpiryShortens` | 400 en `expiresOn` | es anterior a la que ya tiene. El texto la dice |
| `Features.Organization.Unavailable` | 409 | aprobar, prender o cambiar la fecha con la organización suspendida o cerrada |

**Permisos nuevos.** `modules.read` («Ver módulos») y `modules.manage` («Administrar módulos», que incluye el primero), de organización. Administrar una sola empresa no los da: un módulo se prende para toda la organización. `platform.modules.read` y `platform.modules.manage`, este con prueba reciente e incluyendo el primero. El Dueño y los operadores que administran operadores los reciben en la migración.

## Datos ✓

**Dos tablas nuevas, las dos centrales, y dos columnas** en el derecho de uso, que son nulas y también van en la central. `TenantFeatures` ya sabe leer `Approved`: la entrega 1 es la primera que lo escribe.

| Tabla | Columnas | Claves e índices |
|---|---|---|
| `platform.ModuleOffers` | `FeatureKey` (60), `IsOffered`, `Reason` (500), autoría y `xmin` | única por `FeatureKey`. Sin fila, no se ofrece |
| `platform.ModuleRequests` | `Id`, `TenantId`, `FeatureKey`, `State`, `RequestedByUserId`, `RequestedAtUtc`, `DecidedByUserId?`, `DecidedAtUtc?`, `Reason?` (500), `PublicReason?` (500), `ExpiresOn?` y `xmin` | única parcial `(TenantId, FeatureKey)` con `State = 'Pending'`. Índices `(TenantId, FeatureKey, RequestedAtUtc, Id)`, `(State, RequestedAtUtc, Id)`, `(State, Id)` y `(RequestedAtUtc, Id)`: los dos últimos, por el orden de la bandeja |
| `platform.TenantFeatures` (suma) | `EnabledSinceUtc?`, desde cuándo está prendida esa vía sin corte, y `EndedAtUtc?`, cuándo se apagó a mano | — |

- **Por qué las dos columnas.** Cada guardado pisa la fecha de cambio y el vencimiento, así que hoy no se puede saber desde cuándo ni cuándo terminó. Las escribe solo el escritor del derecho. Apagar conserva la fecha que la fila tenía. Las usa también la entrega 3.
- **Aislamiento.** Son globales, sin seguridad por fila en la base, como `TenantDomain`. Por eso hay dos puertos separados: el de la organización, que la toma de `ITenantContext`, y el de Plataforma. Una prueba de arquitectura tiene la lista cerrada de clases que pueden tocarlas. Un id ajeno da 404.
- **Datos personales.** Guardan ids de cuentas, nunca nombres. Esas columnas terminan en `UserId`, así las reconoce `PersonalDataPurgeTests`, donde se declara que se conservan. La baja de una cuenta la anonimiza, y la bandeja y lo que guardó el Asistente pasan a decir «Cuenta borrada». Se conservan como registro de la decisión.
- **No crece con el uso.** Hay una fila por decisión de Plataforma, y pedir y cancelar mil veces reabre la misma.
- **Dos versiones conviven.** Todo es aditivo y la versión anterior no lee lo nuevo. Los valores nuevos de `SecurityEventType` salen en el mismo corte que su lector, como en E23, porque todavía no hay una versión desplegada. Si la hubiera, primero va el lector.
- **Caché:** no hay una nueva. Escribir `TenantFeatures` ya avanza la generación de la organización y `/api/me` trae el módulo.
- **Cuotas.** Son rutas de `/api` y cuentan en las generales, por IP, persona y organización. Ninguna necesita un perfil propio.
- **Registros.** Cada método de un servicio nuevo pasa por `OperationLog`. Van los ids del pedido, la organización y la cuenta, y la clave del módulo. Nunca un motivo, un nombre ni un correo.
- **Si un módulo se saca del producto,** su oferta y sus pedidos quedan guardados y no se ven: el Catálogo, la bandeja, los conteos y la campana miran solo los instalados.
- **Volumen.** La página de la organización hace una cantidad fija de consultas, sin importar cuántos módulos haya. La bandeja pagina con orden estable. El correo lee en una consulta a los destinatarios con sus correos posibles, y los encola juntos. Cuál se usa lo decide una sola regla, la que hoy está adentro de `PlatformTenantNotifier`.

### Dónde va cada dato

Para no rehacer nada cuando una organización tenga su propia base:

| Dato | Base | Regla al programar |
|---|---|---|
| Oferta, pedido y derecho | central | Clave foránea solo a `platform.Tenants`. Ninguna consulta los une con una tabla operativa |
| Auditoría del pedido, correo y clave de repetición | quien confirma: la central | Nacen en el mismo guardado que el pedido |
| Evento de la decisión | central | `platform.SecurityEvents` |
| Lo que despierta el módulo al prenderse | sale de la central y llega a la operativa | Solo un mensaje |
| Precio, prueba, excepción y plazos (entrega 2) | central | — |
| Entrada retenida de WhatsApp (entrega 3) | central. La decisión y su resultado, operativa | Se une por identificador |
| Suscripción, cobros, bandeja y conexión (entrega 4) | central | — |
| Exportación y avance del borrado (entrega 5) | operativa | Intención en la central y recibo en la operativa |

**Un cruce menos.** Hoy prender un módulo escribe `tenant.FormActionExecutions` dentro del guardado de Plataforma. Es el corte `activar-modulo` del inventario. Aprobar sumaría otro igual. En su lugar, Formularios manda su mensaje de siempre y arma la primera página al consumirlo. `StorageCrossings.txt` baja una línea.

### Quién puede escribir el derecho

Un solo escritor, `TenantFeatureWriter`, para la ficha y para el pedido. Toma el bloqueo por organización y módulo que ya existe, escribe la fila de su vía con su evento de seguridad y su motivo, compara cómo estaba y cómo quedó, y avisa con los dos métodos que deja el trabajo 11: `OnModuleChangedAsync` siempre y `OnModuleActivatedAsync` si pasó de apagado a prendido. Las entregas 2 y 4 lo usan para la prueba y la suscripción.

- **Si está vigente se decide en un solo lugar.** El Catálogo cuenta organizaciones con `WithModule`, que ya existe. La bandeja y la ficha usan `OrganizationModuleStatePolicy` con las filas que trajo la consulta.
- **Plataforma sigue con una sola fila,** que puede pasar de cortesía a manual, como hoy.
- **Un cambio en la ficha toca el pedido pendiente** de ese módulo, en el mismo guardado. Así cambia su versión, y quien lo tenía abierto no aprueba sobre algo que ya es otro.
- **El orden de bloqueo** es siempre el mismo: la clave que usa el cierre de una organización y la del módulo, juntas, y el pedido después. Pedir y aprobar releen ahí si la organización sigue activa.

## Pasos ✓

Están una sola vez, en el [plan](plan.md#entrega-1--ver-y-pedir): K0, K1, B1 a B8 y F1 a F6, cada una con sus archivos, de dónde copia y su prueba. Los de las entregas 2 a 5 también.

## Acciones del asistente ✓

| Acción | Quién | Cómo se confirma | Ruta que guarda |
|---|---|---|---|
| `modules.request@1` · Pedir un módulo | `modules.manage` | botón en el chat. Nunca por MCP | O03 |
| `modules.withdraw@1` · Cancelar un pedido | `modules.manage` | pantalla, porque anula | O04 |
| `moduleoffers.edit@1` · Cambiar la oferta | `platform.modules.manage` | pantalla, con segundo factor | P03 |
| `modulerequests.approve@1` y `.reject@1` | `platform.modules.manage` | pantalla, con segundo factor | P07 y P08 |

Consultas: `org_modules`, `platform_modules`, `platform_module_requests` y `platform_organization_modules`. La [matriz completa](spec-parte-canales.md), con los motivos de cada exclusión, está en Canales.

## Qué verificar al arrancar ✓

| Qué | Qué supone esta spec |
|---|---|
| Trabajo 11 en `main` | `OnModuleChangedAsync(tenantId, featureKey, enabled, expiresAtUtc, ct)` se llama en cada escritura y `OnModuleActivatedAsync`, solo al pasar de apagado a prendido |
| Otra migración entró antes | La de este desarrollo se genera de nuevo encima |
| La parte de la Base de IA que se use | `ConfirmIn`, `Exposure`, `Routes` y `Screen` existen con esos nombres |
| No hay versión desplegada | Los valores nuevos se escriben en el mismo corte |

## Decisiones tomadas

Técnicas, para no volver a pensarlas:

- **Una sola marca para la oferta.** El tablero aprobado tiene cuatro. En la 1 solo existe pedir, y ofrecer algo que nadie puede pedir no sirve. Las otras llegan con lo que habilitan.
- **Oferta y pedido son del área `Features`,** junto al derecho de uso. `Billing` nace con el cobro, en la entrega 4. Por eso los códigos empiezan con `Features.`.
- **Los textos de un módulo los da el back,** desde sus recursos. Los usan la página, la ficha, el correo y la IA. El front deja de tener su copia para estas pantallas.
- **La lectura se llama `org_modules`.** No hay reporte `organization_modules@1`: con una fila por módulo, contar no lo necesita. Así desaparece el nombre repetido.
- **El motivo público del rechazo se puede leer por todos los canales.** Lo escribió Plataforma para la organización y ya se ve en la página con el mismo permiso. El interno no sale nunca.
- **La ficha del catálogo (P02) entra con los precios.** Sin ellos, el detalle de la lista alcanza.

## Fuera de la entrega 1

- Prueba, precio, topes, suscripción, exportar y borrar: tienen su entrega.
- **Avisar que un módulo está por terminar, o que terminó.** Va en la 2, con la misma pieza que la prueba gratis (P4). Hasta entonces se ve en la página y lo contesta el Asistente.
- Que la organización suelte un módulo que no usa: por ahora, escribiendo a soporte.
- La campana de la organización cuando Plataforma resuelve: el historial es de Notificaciones. Hasta entonces, el correo y la página.
- Paquetes de varios módulos, prorrateo, otros medios de pago y devolver un cobro desde la pantalla.

## Cómo se cierra ✓

Con los dos hitos de siempre. **«Código listo»:** VP-01 a VP-14 en verde, todo entero una vez en GitHub ([qué corre](../../architecture/backend-hosting.md#22-qué-corre-el-ci)) y la revisión, con foco en permisos, aislamiento entre organizaciones y el escritor del derecho. **«Verificada»:** el contrato, el E2E con dos organizaciones y un operador, la galería de los tableros de la entrega 1 en ambos tamaños, y las preguntas por los tres canales. Cierra con la ficha, los dos manuales y los artículos de ayuda al día.

## Requisitos previos

- El trabajo 11, K1 y Carpetas, que ya están en `main`. Para los canales, la parte de la Base de IA que use cada uno.
- Ningún proveedor real, plantilla de Meta ni gasto de IA.

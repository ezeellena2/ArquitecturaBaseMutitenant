# Módulos y suscripciones (spec)

_Fecha de origen · 2026-12-16_

**Estado:** pendiente · puesta al día el 26/12/2026 contra el código del back `34a43b6ec` y del front `cf26824e`. Nada de esto está programado. La entrega 1 se puede programar apenas el trabajo 11 esté en `main`.

La organización ve qué módulos tiene y hasta cuándo, pide uno, y Plataforma lo aprueba o lo rechaza. Después se suman la prueba gratis, los precios y los topes, y al final el cobro.

| Qué buscás | Dónde |
|---|---|
| La entrega 1 completa: qué se construye, contrato y datos | acá |
| Cada operación en cada canal, y las preguntas con que se cierra | [canales](spec-parte-canales.md) |
| Contrato y datos de las entregas 2 a 5 | [datos y contrato](spec-parte-datos-y-contrato.md) |
| Lo que el cobro no puede romper (MS-01 a MS-16) | [invariantes](spec-parte-invariantes.md) |
| Reactivación de WhatsApp y qué comprobar con Mercado Pago | [pasos y verificar](spec-parte-pasos-y-verificar.md) |
| Tareas, archivos y pruebas | [plan](plan.md) |

## Qué está decidido y qué propongo

**Decidido por Ezequiel. No se vuelve a preguntar.**

- **D1 a D7** y las 13 pantallas, el 16/12 ([ADR 0069](../../decisions/0069-modulos-y-suscripciones.md)). Una prueba gratis por módulo, sin tarjeta. Dejar de ofrecer no quita lo que alguien ya tiene. Un pedido aprobado prende el módulo sin cobrar. Por MCP solo se consulta.
- **El 26/12:** no espera la etapa 10. Funciona por pantalla, Asistente, WhatsApp y MCP. Lo simple se confirma con un botón en el chat, y lo delicado abre la pantalla completa.
- **Primero ver y pedir, sin cobrar. Mercado Pago, al final.**

**Propuesto. Está escrito así y falta que Ezequiel lo confirme.**

| # | Propuesta | Si dice que no |
|---|---|---|
| P1 | Un permiso aparte, «Ver módulos», que de entrada tiene el Dueño. Desde la entrega 2 incluye el precio publicado | La consulta pasa a «Administrar módulos» y una integración que solo mira recibe gestión |
| P2 | Un módulo con fecha de fin se puede volver a pedir antes de que venza | Se pide recién cuando se apagó, y hay un corte en el medio |
| P3 | «Apagar», en la ficha de Plataforma, termina también lo que se prendió al aprobar un pedido | Queda prendido después de tocar «Apagar» |

P1 y P2 son de producto. P3 evita un botón que no hace lo que dice: hoy la ficha solo edita la fila de Plataforma y nadie puede terminar una aprobada.

## Qué leer ✓

1. **El código de hoy:** [`PlatformFeatureWriter.cs`](../../../src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformFeatureWriter.cs), [`TenantFeatureRow.cs`](../../../src/ArquitecturaBaseMultitenant.Application/Models/Features/TenantFeatureRow.cs), [`TenantFeatureRepository.cs`](../../../src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Repositories/TenantFeatureRepository.cs) y [`TenantFeatureMultipleSourcesTests.cs`](../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Features/TenantFeatureMultipleSourcesTests.cs).
2. **Decisiones:** [0069](../../decisions/0069-modulos-y-suscripciones.md), [0060](../../decisions/0060-dos-versiones-conviven.md), [0068](../../decisions/0068-acciones-del-asistente.md) y [0074](../../decisions/0074-ia-integral-reportes-y-mcp.md).
3. **Cómo se declara lo de cada canal:** `ia-base-comun/spec-parte-declaracion.md`, del chat Base de IA.
4. **Fichas:** [módulos habilitados](../../rules/modulos-habilitados.md), [permisos](../../rules/permisos.md), [guardado](../../rules/guardado.md), [concurrencia](../../rules/concurrencia.md), [idempotencia](../../rules/idempotencia.md), [multitenancy](../../rules/multitenancy.md), [fechas y zonas](../../rules/fechas-y-zonas.md) y [migración](../../guides/migracion.md).
5. **Código para copiar:** un pedido que resuelve Plataforma, de `AccountRecoveryRequest.cs`, `PlatformRecoveryDecisionService.cs`, `PlatformRecoveriesController.cs` y, en el front, `src/areas/platform/recoveries/`. Una tabla global que administra cada organización, de `TenantDomain` y su reader.

## Qué se construye

### Entrega 1 · Ver y pedir

**En la organización, Administración → Módulos.** La página es del núcleo: anda con todos los módulos apagados.

- **Qué lista:** lo que Plataforma ofrece y lo que la organización tiene o tuvo. Lo que nunca se ofreció ni se prendió no aparece.
- **De cada uno:** nombre, para qué sirve, si está prendido, hasta qué día y por qué vía (Plataforma, cortesía o pedido aprobado). «Hasta el 31/01» incluye todo ese día en la zona de la organización.
- **Con dos vías vigentes** vale la que termina más tarde. Si una no vence, no hay fecha de fin.
- **Pedir:** una confirmación, sin texto libre y sin cargo. Un solo pedido pendiente por módulo. Se cancela mientras espera.
- **Seguir el pedido:** enviado, aprobado, rechazado con el motivo que escribió Plataforma, o cancelado. Después de un rechazo se puede volver a pedir.
- **Quién:** «Ver módulos» consulta. «Administrar módulos» lo incluye, y además pide y cancela. Poder pedir un módulo no da permiso para usarlo.

**En Plataforma, Gestión → Módulos.**

- **Catálogo:** todos los módulos instalados. De cada uno, si se ofrece y si se puede pedir. Cambiarlo pide motivo y segundo factor. Al instalar no se ofrece ninguno.
- **Dejar de ofrecer** cierra los pedidos nuevos. Lo prendido sigue. Un pedido que esperaba no se puede aprobar hasta volver a ofrecerlo, pero sí rechazar o cancelar.
- **Pedidos:** los pendientes primero, con búsqueda por organización y filtros por estado y módulo.
  - Aprobar pide un motivo interno y acepta una fecha de fin, de hoy en adelante.
  - Rechazar pide un solo texto, el que lee la organización, como en el tablero aprobado.
  - Con la organización suspendida no se aprueba. Al cerrarla, sus pedidos pendientes se cancelan.
- **La ficha de una organización, pestaña Módulos:** cada módulo con todas sus vías y sus fechas. Prender, extender y apagar siguen acá (P3).
- **Los pendientes llegan solos:** a la campana y a «Para resolver» de quien puede resolverlos, como hoy las organizaciones por aprobar.

**El correo.** Al resolver, le llega a cada persona activa con «Administrar módulos» y correo confirmado, en su idioma. Dice el resultado, la fecha de fin o el motivo público. Con la organización suspendida no sale, y lo ven al volver. Por WhatsApp espera la plantilla de Meta.

**En los canales.** «¿Qué módulos tenemos y hasta cuándo?» y «¿en qué quedó mi pedido?» se contestan igual en el Asistente, en WhatsApp del empleado y por MCP. «Quiero Formularios» arma el pedido y se confirma con un botón. Todo está en [canales](spec-parte-canales.md).

### Las entregas que siguen

| Entrega | Qué suma | Cuándo puede arrancar | Tickets |
|---|---|---|---|
| **2 · Prueba, precios y topes** | Probar gratis una vez, precio publicado, topes incluidos y excepciones por organización, con sus dos plazos en Configuración | La 1 en `main` | KAN-786, 787, 788 |
| **3 · WhatsApp apagado y de vuelta** | El apagado de emergencia frena también los trabajos sin sesión. Al reactivar, una persona revisa lo que quedó esperando | El apagado, ya, coordinado con K1. La reactivación, con la 1 en `main` | KAN-497, 825 |
| **4 · Mercado Pago en Prueba** | Suscribirse, cambiar la tarjeta, darse de baja y conciliar | La 2 en `main`. El proveedor simulado no espera. El real necesita la cuenta de prueba | KAN-789, 790 |
| **5 · Exportar y borrar** | Llevarse los datos de un módulo apagado y borrarlos con aviso | Decidir cuánto se guardan | KAN-573, 791 |

**Hasta la entrega 5 no se borra nada** y ninguna pantalla promete una fecha de borrado.

La 1 no se rehace con las que siguen. El derecho ya admite una fila por vía. La respuesta de la organización solo suma campos opcionales. Y qué se puede hacer lo dice el servidor en `can`.

### Qué espera de verdad

| Se decía que esperaba | Queda | Por qué |
|---|---|---|
| H07 y las bases separadas | No espera | Oferta, pedido, derecho y decisión viven en la central, juntos en un guardado. No cruzan ni con dos bases |
| H01 | Hecha | [Inventario](../almacenamiento/10-almacenamiento-hibrido/inventario.md), con 192 tablas ubicadas |
| E10 y RabbitMQ en la nube | No espera | La entrega 1 no suma mensajes. Las diez familias ya andan en local |
| **Trabajo 11 en `main`** | **Espera** | Cambia los mismos dos archivos: `PlatformFeatureWriter.cs` e `IModuleActivationObserver.cs` |
| **Carpetas y K1 en `main`** | **Espera el menú y los canales** | Tocan el marco del front y los archivos del catálogo |
| **Base de IA, por partes** | **Esperan solo los canales** | Preguntar, con su E1a. WhatsApp, con E2. Pedir con un botón, con E3. La página y Plataforma no la esperan |
| **Mercado Pago** | **Espera la entrega 4** | Cuenta de prueba, claves que carga Ezequiel y dirección pública (KAN-789) |
| **Cobrar de verdad** | **Espera la factura de Plataforma** | KAN-802. Todo lo demás se termina y se prueba sin eso |

### Qué trae un módulo para poder venderse

Lo usan los cuatro de hoy, y después Soporte y Automatizaciones. Sumar uno no toca el núcleo.

1. **Su declaración** en un `IFeatureDefinitionContributor`: clave, alcance de organización y apagado de entrada. Con nombre y descripción en es y en. Con eso aparece en el Catálogo como «No se ofrece».
2. **Qué sigue andando con el módulo apagado.** Eso es del núcleo y no lleva su compuerta.
3. **Si tiene trabajo esperando,** un `IModuleActivationObserver` que solo manda mensajes. Nunca escribe en tablas del módulo dentro del guardado de Plataforma.
4. **Ningún precio, plan ni pregunta por la suscripción.** Solo mira si está prendido.

Desde la entrega 2 declara además qué topes se muestran. Desde la 5, cómo se exportan y se borran sus datos.

## Pantallas ✓

Mandan las 13 parejas MS y las cinco listas compactas LC2-MS aprobadas ([diseño](diseno.md)). La entrega 1 usa siete, sin lo que todavía no existe:

| Tablero aprobado | Qué se programa ahora | Qué no aparece |
|---|---|---|
| `LC2-MS-Modulos` y `MS-Modulos` | Lista, detalle, menú ⋮, pedido enviado, rechazado y prendido hasta una fecha. Carga, vacío, error y sin permiso | Precio, prueba, suscripción, tarjeta y exportar |
| `MS-Pedir` | Entero: pedir, cancelar, motivo, ya lo pidió otra persona y propuesta del Asistente | — |
| `LC2-MS-Catalogo` y `MS-Catalogo` | Lista y «Cambiar oferta» con motivo | Precios, probar, suscribirse y suscripciones activas |
| `MS-Ficha` | Quién cambió la oferta, cuándo y por qué, en el detalle del catálogo | El historial de precios |
| `LC2-MS-Pedidos` y `MS-Pedidos` | Entero, con organización suspendida y cerrada, y pedido ya resuelto por otra persona | — |
| `LC2-MS-Organizacion` y `MS-Organizacion` | Orígenes | Topes |
| `MS-Mensajes` | Pedido aprobado y rechazado, por correo | Los otros seis avisos y WhatsApp |

**Dos listas cambian su segunda columna,** porque mostraban el precio: en la organización va la vigencia y en el catálogo, si se puede pedir. Las dibujé en `MS-E1-Modulos` y `MS-E1-Catalogo`, con su `M-`. **Necesitan la aprobación de Ezequiel.** El detalle de un pedido suma un renglón, «Hoy», que dice si el módulo está prendido y hasta cuándo.

## Contrato ✓

Todas las rutas son del núcleo, sin `[FeatureGate]`. Las de la organización llevan `[Access(Business)]` y sacan la organización del claim. Las de Plataforma llevan `[Access(Platform)]`. Cada una vuelve a mirar permiso y estado al ejecutar.

| Id | Ruta | Permiso | Pide | Devuelve |
|---|---|---|---|---|
| O01 | `GET /api/organization/modules?key=` | `modules.read` | — | 200 `[OrganizationModuleResponse]` |
| O03 | `POST /api/organization/modules/{key}/requests` `[Idempotent]` | `modules.manage` | `{}` | 201 `{id}`, con `Location` a O01 y su `key` |
| O04 | `DELETE /api/organization/modules/requests/{id}?version=` | `modules.manage` | — | 204 |
| P01 | `GET /api/platform/modules` | `platform.modules.read` | — | 200 `[PlatformModuleResponse]` |
| P03 | `PUT /api/platform/modules/{key}` | `platform.modules.manage` | `{offered, allowsRequest, version, reason}` | 200 `VersionResponse` |
| P05 | `GET /api/platform/modules/requests/paged` | `platform.modules.read` | `status`, `key`, `search`, página y orden | 200, una página |
| P06 | `GET /api/platform/modules/requests/filter-counts` | `platform.modules.read` | los mismos filtros | 200, conteos |
| P07 | `POST /api/platform/modules/requests/{id}/approve` `[Idempotent]` | `platform.modules.manage` | `{version, reason, expiresOn?}` | 200 `VersionResponse` |
| P08 | `POST /api/platform/modules/requests/{id}/reject` `[Idempotent]` | `platform.modules.manage` | `{version, publicReason}` | 200 `VersionResponse` |
| P12 | `GET /api/platform/tenants/{id}/features` (se amplía) | `platform.tenants.read` | — | suma `name`, `on`, `endsOn?`, `approvedVersion?` y `rows[]` |
| P20 | `PUT /api/platform/tenants/{id}/features/{featureKey}` (se amplía) | `platform.tenants.manage` | suma `approvedVersion?` | 200 `VersionResponse` |

**`OrganizationModuleResponse`:** `{key, name, description, offered, state, available, endsOn?, endedOn?, sources[], request?, can[]}`.

- `state`: `Off`, `Requested`, `Rejected` u `On`. Prendido gana siempre. Es la única cuenta del estado y la usan todos los canales.
- `available`: falso si está prendido pero cortado por emergencia. La pantalla dice «No disponible por ahora», nunca «Apagado».
- `endsOn` es el último día con uso. Sin valor y prendido, no vence. `endedOn`, solo si está apagado y antes lo tuvo: el último día de la vía que duró más, o el día en que se apagó a mano.
- `sources[]`: `{source, endsOn?}`, con `Platform`, `Courtesy` o `Request`.
- `request`: el último de ese módulo, `{id, state, requestedAtUtc, decidedAtUtc?, publicReason?, version}`. Nunca lleva el motivo interno ni quién decidió.
- `can`: `request` y `cancelRequest`. Vacío para quien solo puede ver.

**`PlatformModuleResponse`:** `{key, name, offered, allowsRequest, pendingRequests, version, lastChange?: {atUtc, by, reason}}`. Versión 0 si nunca se tocó.

**Un pedido en la bandeja:** `{id, tenantId, organizationName, organizationStatus, key, moduleName, state, requestedBy, requestedAtUtc, decidedBy?, decidedAtUtc?, reason?, publicReason?, expiresOn?, on, endsOn?, version}`. `on` y `endsOn` son del módulo hoy.

**`rows[]` de P12:** `{source, active, since, endsOn?}`. Los campos de siempre siguen hablando de la fila de Plataforma, así el cliente anterior no cambia. Con `enabled: false` y una aprobada vigente, P20 exige `approvedVersion` y termina las dos. Sin ese dato, o con otro, responde 409. Nunca toca una suscripción.

**Errores nuevos,** en `Errors.resx` y su `.en`:

| Código | Tipo | Cuándo |
|---|---|---|
| `Features.Module.NotFound` (ya existe) | 404 | clave que no existe, o que esta organización no puede ver |
| `Features.Request.NotFound` | 404 | no existe o es de otra organización |
| `Features.Request.NotAllowed` | 409 | no se ofrece o no se puede pedir. También al aprobar |
| `Features.Request.AlreadyPending` | 409 | ya hay un pedido pendiente de ese módulo |
| `Features.Request.AlreadyOn` | 409 | está prendido sin fecha de fin |
| `Features.Request.NotPending` | 409 | ya se resolvió o se canceló |
| `Features.Request.OrganizationUnavailable` | 409 | aprobar con la organización suspendida o cerrada |
| `Features.Request.ExpiryInPast` | 400 en `expiresOn` | la fecha ya pasó en la zona de la organización |

**Permisos nuevos.** `modules.read` («Ver módulos») y `modules.manage` («Administrar módulos», que incluye el primero), de organización. `platform.modules.read` y `platform.modules.manage`, este con prueba reciente e incluyendo el primero. El Dueño y los operadores que administran operadores los reciben en la migración.

## Datos ✓

**Dos tablas nuevas, las dos centrales,** y ninguna columna nueva en las que existen. `TenantFeatures` ya sabe leer `Approved`: la entrega 1 es la primera que lo escribe.

| Tabla | Columnas | Claves e índices |
|---|---|---|
| `platform.ModuleOffers` | `FeatureKey` (60), `IsOffered`, `AllowsRequest`, `Reason` (500), autoría y `xmin` | única por `FeatureKey`. Sin fila, no se ofrece |
| `platform.ModuleRequests` | `Id`, `TenantId`, `FeatureKey`, `State`, `RequestedBy`, `CreatedAtUtc`, `DecidedBy?`, `DecidedAtUtc?`, `Reason?` (500), `PublicReason?` (500), `ExpiresOn?` y `xmin` | única parcial `(TenantId, FeatureKey)` con `State = 'Pending'`. Índices `(TenantId, FeatureKey, CreatedAtUtc, Id)` y `(State, CreatedAtUtc, Id)` |

- **Aislamiento.** Son globales, como `TenantDomain`: la organización las lee y escribe solo por un repositorio y un reader que toman la organización de `ITenantContext`. Un id ajeno da 404. Van a `DataClassificationTests` con ese motivo.
- **Datos personales.** Guardan ids de cuentas, nunca nombres. La baja de una cuenta la anonimiza y la bandeja muestra «Cuenta eliminada». Se conservan como registro de la decisión: una fila por pedido, sin crecer con el uso.
- **Dos versiones conviven.** Todo es aditivo y la versión anterior no lee las tablas nuevas. Los valores nuevos de `SecurityEventType` salen en el mismo corte que su lector, como en E23, porque todavía no hay una versión desplegada. Si la hubiera, primero va el lector.
- **Caché:** no hay una nueva. Escribir `TenantFeatures` ya avanza la generación de la organización y `/api/me` trae el módulo.
- **Volumen.** La página de la organización hace tres consultas, sin importar cuántos módulos haya. La bandeja pagina con orden estable. El correo lee a los destinatarios en una consulta y los encola juntos.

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

Un solo escritor, `TenantFeatureWriter`, para la ficha y para el pedido. Toma el bloqueo por organización y módulo que ya existe, escribe la fila de su vía, compara cómo estaba y cómo quedó, y avisa con los dos métodos que deja el trabajo 11: `OnModuleChangedAsync` siempre y `OnModuleActivatedAsync` si pasó de apagado a prendido. Las entregas 2 y 4 lo usan para la prueba y la suscripción.

El orden de bloqueo es siempre el mismo: organización y módulo primero, pedido después.

## Pasos ✓

Están una sola vez, en el [plan](plan.md#entrega-1--ver-y-pedir): K0, K1, B1 a B8 y F1 a F7, cada una con sus archivos, de dónde copia y su prueba. Los de las entregas 2 a 5 también.

## Acciones del asistente ✓

| Acción | Quién | Cómo se confirma | Ruta que guarda |
|---|---|---|---|
| `modules.request@1` · Pedir un módulo | `modules.manage` | botón en el chat | O03 |
| `modules.withdraw@1` · Cancelar un pedido | `modules.manage` | pantalla, porque anula | O04 |
| `moduleoffers.edit@1` · Cambiar la oferta | `platform.modules.manage` | pantalla, con segundo factor | P03 |
| `modulerequests.approve@1` y `.reject@1` | `platform.modules.manage` | pantalla, con segundo factor | P07 y P08 |

Consultas: `org_modules`, `platform_modules`, `platform_module_requests` y `platform_organization_modules`. La matriz completa, con los motivos de cada exclusión, está en [canales](spec-parte-canales.md).

## Aceptación de contrato

### VP-01 · Dos personas piden lo mismo

**Prueba.** Lucía y Ana piden Formularios a la vez, cada una contra una copia distinta. Repetir con doble clic y con la respuesta perdida.

**Resultado exigido.** Queda un pedido. A la otra persona se le dice que ya hay uno. Repetir la misma clave devuelve el mismo pedido.

### VP-02 · Cancelar contra aprobar

**Prueba.** Lucía cancela mientras Martín aprueba. Repetir con aprobar contra rechazar desde dos operadores.

**Resultado exigido.** Gana una sola decisión y la otra recibe 409. Si ganó cancelar, el módulo no se prende y no sale correo.

### VP-03 · Dos vías a la vez

**Prueba.** Formularios prendido a mano hasta el 15 y aprobado hasta el 31. Pasar el 15 y después el 31.

**Resultado exigido.** Dice «hasta el 31» desde el principio. El 16 sigue andando. El 1 responde 404 y la página dice que terminó el 31.

### VP-04 · Apagar desde la ficha

**Prueba.** Un módulo aprobado y sin fila manual. Tocar «Apagar». Repetir con otra aprobación guardada en el medio, con el cliente anterior y con una suscripción cargada a mano.

**Resultado exigido.** Queda apagado. Con la ficha vieja da 409 y no cambia nada. La suscripción no se toca.

### VP-05 · Se deja de ofrecer con un pedido esperando

**Prueba.** Retirar la oferta con un pedido pendiente y otra organización con el módulo prendido.

**Resultado exigido.** Aprobar da 409. Rechazar y cancelar funcionan. La otra organización sigue usándolo y lo sigue viendo en su lista.

### VP-06 · Permisos y aislamiento

**Prueba.** Con «Ver módulos» solo, sin ninguno, desde Personal, desde otra organización y con el permiso quitado después de abrir el diálogo.

**Resultado exigido.** Solo ver: la lista, sin acciones, y 403 al pedir. Sin ninguno, 403. Un pedido ajeno, 404. El quitado a mitad de camino no guarda.

### VP-07 · Organización suspendida o cerrada

**Prueba.** Aprobar con la organización suspendida, reactivarla y aprobar. Después cerrarla con otro pedido esperando.

**Resultado exigido.** Suspendida, 409 y el pedido sigue pendiente. Reactivada, se aprueba. Al cerrarla, el que esperaba queda cancelado y sale de los pendientes.

### VP-08 · El último día

**Prueba.** Aprobar hasta el 31/12 una organización de Buenos Aires y otra de Madrid. Mirar un minuto antes y un minuto después de cada medianoche. Aprobar con la fecha de ayer.

**Resultado exigido.** Cada una se apaga al terminar su propio día. Ayer da 400 en la fecha.

### VP-09 · Lo que estaba esperando

**Prueba.** Apagar Formularios con acciones pendientes y volver a prenderlo al aprobar un pedido, con la caché de la otra copia atrasada. Repetir aprobando cuando ya estaba prendido.

**Resultado exigido.** Lo pendiente sale una vez. La segunda no despierta nada. El guardado de Plataforma no escribe en tablas del módulo.

### VP-10 · Un módulo nuevo sin tocar el núcleo

**Prueba.** Declarar uno de prueba con su nombre y descripción, y otro sin textos.

**Resultado exigido.** El primero aparece en el Catálogo, se ofrece, se pide, se aprueba y se consulta por todos los canales. El segundo hace fallar la prueba de arquitectura.

### VP-11 · Lo mismo en todos los canales

**Prueba.** Las preguntas de [canales](spec-parte-canales.md#las-preguntas-con-que-se-cierra) por el Asistente, WhatsApp y MCP. Repetirlas sin el permiso y con el permiso quitado entre preguntar y contestar.

**Resultado exigido.** Los mismos datos en los tres. Sin permiso, ninguno los da ni confirma que existan.

### VP-12 · El correo de la respuesta

**Prueba.** Dos personas con el permiso en distinto idioma, una sin correo confirmado, una que ya no está y un rechazo.

**Resultado exigido.** Sale uno por persona que puede recibirlo, en su idioma y con la fecha de la organización. Nunca lleva el motivo interno.

### VP-13 · Pedirlo de nuevo antes de que venza

**Prueba.** Con Formularios hasta el 31/12, pedirlo el 20/12. Aprobar hasta el 31/03. Repetir y rechazar. Probar también con un módulo sin fecha de fin.

**Resultado exigido.** Aprobado, sigue sin corte hasta el 31/03. Rechazado, termina el 31/12 como estaba. Sin fecha de fin, no se puede pedir.

## Qué verificar al arrancar ✓

| Qué | Qué supone esta spec |
|---|---|
| Trabajo 11 en `main` | `OnModuleChangedAsync(tenantId, featureKey, enabled, expiresAtUtc, ct)` se llama en cada escritura y `OnModuleActivatedAsync`, solo al pasar de apagado a prendido |
| Otra migración entró antes | La de este desarrollo se genera de nuevo encima |
| La parte de la Base de IA que se use | `ConfirmIn`, `Exposure`, `Routes` y `Screen` existen con esos nombres |
| No hay versión desplegada | Los valores nuevos se escriben en el mismo corte |

## Decisiones tomadas

Técnicas, para no volver a pensarlas:

- **Oferta y pedido son del área `Features`,** junto al derecho de uso. `Billing` nace con el cobro, en la entrega 4. Por eso los códigos empiezan con `Features.`.
- **El nombre y la descripción de un módulo los da el back,** desde los textos del módulo. Los usan la página, la ficha, el correo y la IA. El front deja de tener su copia para estas pantallas.
- **La lectura se llama `org_modules`.** No hay reporte `organization_modules@1`: con una fila por módulo, contar no lo necesita. Así desaparece el nombre repetido.
- **El motivo público del rechazo se puede leer por todos los canales.** Lo escribió Plataforma para la organización y ya se ve en la página con el mismo permiso. El interno no sale nunca.
- **La ficha del catálogo (P02) entra con los precios.** Sin ellos, el detalle de la lista alcanza.

## Fuera de la entrega 1

- Prueba, precio, topes, suscripción, exportar y borrar: tienen su entrega.
- **Avisar que un acceso aprobado está por vencer.** Lo toma Notificaciones, con sus reglas de avisos.
- La campana de la organización cuando Plataforma resuelve: el historial es de Notificaciones. Hasta entonces, el correo y la página.
- Paquetes de varios módulos, prorrateo, otros medios de pago y devolver un cobro desde la pantalla.

## Cómo se cierra ✓

Con los dos hitos de siempre. **«Código listo»:** VP-01 a VP-13 en verde, las suites y la revisión, con foco en permisos, aislamiento entre organizaciones y el escritor del derecho. **«Verificada»:** el contrato, el E2E con dos organizaciones y un operador, la galería de los tableros de la entrega 1 en ambos tamaños, y las preguntas por los tres canales. Cierra con la ficha, los dos manuales y los artículos de ayuda al día.

## Requisitos previos

- El trabajo 11 en `main`. Para el menú, además Carpetas. Para los canales, K1, Carpetas y la parte de la Base de IA que use cada uno.
- La aprobación de Ezequiel de las dos listas nuevas. No frena el back.
- Ningún proveedor real, plantilla de Meta ni gasto de IA.

# E10-H · Almacenamiento híbrido y traslado de organizaciones

_Fecha de origen · 2026-12-12_

**Estado:** pendiente · en pausa desde el 2026-12-26, hasta que un cliente la necesite (decisión del usuario). H01 y K1 hechas. Decisiones de producto en la [ADR 0081](../../../decisions/0081-almacenamiento-hibrido.md).

## En pausa

[E10-R](../10-historicos/plan.md) usa H01 y avanza con una sola base. Al retomar H08, incorporar R09 al traslado de ida y vuelta, incluidos historial, referencias, archivos, bloqueos de conservación y claves.

Hoy hay una sola base para todas las organizaciones. H02 a H10 se programan cuando un cliente necesite mudarse, o antes si el usuario lo decide. Lo que sigue en este plan es cómo hacerlo ese día.

- **Qué se mantiene solo.** El [inventario](inventario.md), el [contrato](#contrato--k1-con-h01) y los [controles](#controles-que-crecen-con-el-proyecto) ya hechos. Quien suma una tabla, una ruta o un trabajo de fondo los cumple como cualquier otra prueba. No hace falta probar nada con dos bases.
- **Quién la espera.** Nadie: ni el cierre de [E10](../../despliegue/10-despliegue/plan.md), ni las bases externas (322), ni las lecturas de la IA por empresa, ni otro plan que nombre H02 a H10 entre sus requisitos. Lo comprueba [programa.test.mjs](../../../../scripts/arneses/coordinador/programa.test.mjs).
- **Qué no se puede mientras tanto.** Darle a una organización su propia base, ni recuperar los datos de una sola desde una copia de seguridad: se restaura la base entera.
- **Cómo se retoma.** Repasar H01 contra el código de ese día: `StorageCrossings.txt` y `BackgroundAvailability.txt` dicen qué creció. Después, las tareas de [Back](#back) en orden. H09 suma a su matriz lo que se haya construido en el medio. Nadie se muda en producción hasta que estén hechos todos los controles.

## Orden y dependencias

H01 precede al contrato K1 y a las decisiones de persistencia del migrador y el presupuesto de conexiones. Clasificar los datos personales para la atención manual de [E10](../../despliegue/10-despliegue/plan.md#archivos-y-privacidad) y la automatización posterior de KAN-65. Al retomarla, integrar H02–H09 con lo que hayan dejado B3–B7 y B10–B12, y probar la topología distribuida en local antes de tocar producción.

## Contrato · K1 con H01

**K1 está hecha en los dos repos.** Fija qué responde el sistema mientras se mudan los datos de una organización o si su base no contesta. Hoy hay una sola base: nadie recibe estos errores fuera de las pruebas, que usan un estado simulado.

`ITenantAvailability` dice, desde la central y después de autorizar, el estado de una organización y su **revisión**, que sube cada vez que sus datos terminan de moverse. `SingleDatabaseTenantAvailability` contesta siempre «disponible, revisión 0» hasta H02.

| Error (HTTP 503) | Cuándo | Qué se garantiza |
|---|---|---|
| `Tenancy.Tenant.Maintenance` | Se están moviendo sus datos | El pedido no hizo nada ni gastó su clave de idempotencia |
| `Tenancy.Tenant.ReloadRequired` | Terminó, pero la sesión entró antes | Lo mismo. Hay que volver a entrar |
| `Tenancy.Tenant.DataUnavailable` | Su base no responde | Nada: puede cortarse a la mitad y el resultado queda sin confirmar. Hay que comprobarlo antes de repetir |

- **Forma.** ProblemDetails con `code`, `traceId`, `organizationName` y `tenantId`, en español e inglés. Sin `Retry-After`, porque no se sabe cuánto falta. No dice dónde están los datos, y el cliente nunca indica servidor, base ni versión de ruta.
- **Primero se autoriza.** 401, 403 y 404 responden como siempre. Recién después se mira el estado, y antes de la idempotencia, del cuerpo y de la acción. En pausa, un id propio, uno ajeno y uno inventado dan la misma respuesta. Desde otra organización, el 404 no cambia.
- **Alcance.** Todo el acceso de empresa de esa organización, también Usuarios, Roles y Empresas: sus datos son centrales, pero cada cambio deja trabajo en la base que se mueve. Siguen `GET /api/me`, el ingreso, Personal, «Mensajes», las otras organizaciones, Plataforma, el sitio público y los webhooks.
- **Una pantalla de antes tiene que recargar.** La versión de una fila es `xmin`, que cambia al importar y puede coincidir por azar. El token de empresa lleva la revisión con la que se entró (`tenant_revision`). Renovarlo la conserva y solo volver a entrar toma la nueva, así que el servidor rechaza la edición vieja aunque la versión coincida.
- **Avisos en vivo.** La conexión abierta se cierra y la nueva recibe el error.
- **MCP.** `tools/list` sigue. `tools/call` devuelve un resultado con `isError` y el código, después de comprobar que la credencial tiene esa herramienta.
- **Webhook de WhatsApp.** Acepta y guarda en la central. La entrada espera sin gastar intentos y en bloque, así no demora a las demás. Se vuelve a probar por minuto si la base no responde, porque nadie avisa cuándo vuelve, y cada quince minutos en mantenimiento, donde avisa quien lo termina. Va una señal por organización y por vuelta.
- **Front.** Mantenimiento y «volver a entrar» usan la pantalla de organización no disponible, solo en el acceso de empresa de esa organización. Dejan pasar a otra y a Personal, y se sale recargando. Con algo sin guardar o un diálogo abierto, la pantalla se queda y lo dice un aviso. Una escritura nunca se repite sola.
- **Administración.** Por comandos con autorización propia y auditoría. K1 no agregó rutas, permisos, acciones de IA ni herramientas MCP.

**Qué recibe cada tarea de K1:**

- **H02.** Reemplazar `SingleDatabaseTenantAvailability` por la lectura de la asignación, con caché corta y la central como autoridad. Las organizaciones que ya existen empiezan en revisión 0: con otro número, todas las sesiones abiertas tendrían que recargar en ese despliegue. Una asignación ausente, obsoleta o incompatible es `DataUnavailable`.
- **H04 y H05.**
  - Una conexión operativa que falla a la mitad de un pedido tiene que salir como `DataUnavailable`. Hoy `GlobalExceptionHandler` responde `Http.ServiceUnavailable`, que queda para la central. Vale también para MCP y para Plataforma cuando entra a una organización en pausa: la compuerta mira solo el acceso de empresa.
  - Lo mismo en la entrada de WhatsApp. Al fallar vuelve a mirar el estado y no el error: si la central todavía la da por disponible, gasta los ocho intentos en unos tres minutos y el mensaje se pierde.
  - Un corte justo al confirmar no puede liberar la clave de idempotencia. Hoy `IdempotencyFilter` la libera ante cualquier 5xx y repetir crearía otro. Solo los modos durables están a salvo. En MCP pasa al revés: la clave queda tomada y quien repite recibe `Request.InProgress` hasta 24 horas.
  - Una base que deja de responder tiene que quedar en los registros, sin datos personales y una vez por corte. La compuerta contesta el 503 con su `traceId` y no escribe nada: en mantenimiento sería una línea por pedido.
  - Aplazar una entrada de WhatsApp se guarda con la organización abierta y tiene que ir a la central, justo cuando la base de esa organización no responde.
- **H06.** La compuerta corre al empezar el pedido. Lo que ya estaba adentro lo frena la barrera local. Un cliente MCP no tiene sesión: que su `version` de antes no coincida por azar se resuelve acá.
- **H07.**
  - El resto del trabajo de fondo sigue sin mirar el estado: cola de salida, difusiones, acciones y publicaciones de Formularios, turnos del Asistente y trabajos por reloj. También la respuesta en vivo de un turno que ya había empezado (`AssistantStreamResult`), que sigue saliendo hasta terminar.
  - La compuerta va una sola vez, en el ejecutor común: `TenantJobRunner`, con el que `QueuedMessageRunner` corre también cada mensaje. Quiénes necesitan además algo propio lo dice [BackgroundAvailability.txt](../../../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/BackgroundAvailability.txt).
  - La compuerta no puede saltear en silencio a la que está en pausa. `messaging.outbox-retention` y `whatsapp.message-retention` pasan por cada organización y después borran, dando por hecho que el paso corrió en todas. `assistant.retention` borra los archivos que no encuentra en uso, y los busca solo en la base donde corre: con más de una, borraría los de otra (`archivos-sueltos` en el [inventario](inventario.md)).
  - Los repartos de los avisos de espera y del retiro de formularios de WhatsApp entran a cada organización por su cuenta solo para dejarle una señal. No tocan sus tablas, así que la lista no los cuenta como pendientes. Si la que está en pausa rechaza esa escritura, hoy frena a las que siguen.
  - Cuando una organización vuelve con miles de entradas de WhatsApp acumuladas, van antes que lo nuevo de las demás: medirlo y repartirlo. Lo mismo con muchas organizaciones en una base caída, que vuelven a probar todas en el mismo minuto.
- **H08.** Prende y apaga el mantenimiento y sube la revisión al reabrir, también al volver al origen. Al reabrir adelanta lo que WhatsApp tiene esperando y deja su señal: sin eso sigue solo, pero puede tardar quince minutos. El manual cuenta el mantenimiento recién cuando exista.

**H01 · [ampliaciones aprobadas](../../traspasos/22/spec.md#datos-).** Según el [orden aprobado](../../plan-de-desarrollo.md#orden-aprobado-del-traspaso-22), relevar desde cada entrega local y consolidar en H01 antes de fijar persistencia. El visor (324) reutiliza la fecha disponible. Para borrar un catálogo (320), comprobar que nunca se usó, incluso si no hay referencias actuales. Incluir en el inventario la carga conversacional, resumen y recibo, la salida por plantilla, las entradas retenidas para revisión, las referencias históricas del catálogo y la copia SQL restringida por empresa. Conservar en el destino operativo el ámbito, las revisiones, las claves de efecto y los vínculos con archivos. Distinguir de la política de trabajos de Plataforma y del catálogo global de modelos. Si una escritura cruza bases, conservar la obligación local y conciliarla al otro lado.

**H08.** Mover con el bot en pausa, un envío incierto, una ejecución manual aceptada y una consulta externa en curso. Rechazar escrituras del origen anterior. La nueva copia no vuelve a cobrar, enviar ni resolver un pendiente. No reutilizar caché o permisos de la empresa anterior tras el traslado.

## Back

H01 está hecha: el [inventario](inventario.md) ubica cada tabla, lista las operaciones que tocan las dos bases y dice [qué le deja a cada tarea](inventario.md#qué-deja-a-cada-tarea). También [K1](#contrato--k1-con-h01). Las demás están [en pausa](#en-pausa). Los nombres de componentes nuevos son propuestas técnicas. Confirmar el diseño contra el código del corte antes de programar.

| Tarea | Depende de | Trabajo y aceptación dirigida |
|---|---|---|
| H01 · Límites · hecha | Revisión del bloque | Inventariar el snapshot de ApplicationDbContext y el catálogo PostgreSQL migrado. Incluir FK, triggers, funciones con privilegios, SQL directo, locks, secretos, proyecciones, módulos y bajas. Consolidar las ubicaciones declaradas por 320, 321, 317 y KAN-476 en cada entrega. Para cada operación mixta identificar autoridad, escrituras atómicas y recuperación. Incluir `OutboxMessages`, `IdempotencyKeys` y `DurableIdempotencyBindings` según la base que confirma el negocio, sin deducir su destino del esquema actual. ArchitectureTests detecta una entidad sin ubicación y una dependencia cruzada nueva incluso cuando ambos destinos coinciden. |
| H02 · Catálogo | H01 | Modelar instancias, asignaciones versionadas y traslados persistidos en platform. Distinguir servidor, base, referencia y versión de secreto, estado y compatibilidad de esquema. Registrar las organizaciones existentes y asignar las nuevas explícitamente al destino inicial. Probar concurrencia, exclusividad de una dedicada y rechazo de asignaciones ausentes. |
| H03 · Provisión y migración | H01, H02 | Coordinar con B11 una única entrega para el arranque y el migrador. Extender AppHost, SharedPostgres y DatabaseBootstrapExtensions sin superponer migraciones. Preparar central, operativa y ambas en una misma base. Separar historial y seeds por responsabilidad sin duplicar identidades, trabajos ni datos globales. Repetir sobre instalación vacía y sobre la versión anterior sin pérdida. Verificar ICU es-AR, grants, RLS, snapshots y RuntimeRoleValidator por destino. |
| H04 · Resolución | H02, H03 | Extender DatabaseConnections y PersistenceRegistration. Resolver desde ITenantContext después de autorizar. Fijar destino y versión por operación, también en scopes de caché, jobs, Plataforma y MCP. Reutilizar pools acotados por destino, uso y versión de credencial. Rotar sin interrumpir operaciones vigentes. Probar reutilización entre organizaciones, destino erróneo y ausencia de fallback. |
| H05 · Persistencia | H04 | Conservar ApplicationDbContext para lo central y evaluar contexto operativo creado en Infrastructure. Mantener IUnitOfWork, CommitPolicy, interceptores y contribuciones de módulos. Rechazar una segunda base en una escritura atómica. Probar primero un flujo real, commit y rollback con auditoría y generaciones, SQL directo y rol restringido. |
| H06 · Protección entre copias | H05 | Validar en la base local organización, destino habilitado y versión con bloqueo compatible con el cierre de escrituras hasta el commit. Aplicar también al acceso fuera de EF. Versionar las entradas privadas de SharedCache y conservar generaciones transaccionales. Impedir accesos obsoletos incluso con Redis atrasado o una conexión reutilizada. Probar dos réplicas, cookies vigentes, solicitudes en curso y concurrencia con xmin tras reimportar. |
| H07 · Trabajo durable | H05, H06 | Revisar IdempotencyStore, vínculos durables, DispatchMessageQueue, outbox, Hangfire, TenantJobRunner, leases y rescates. Conservar el trabajo durable en la transacción que lo origina. Resolver destino vigente al consumir. Probar en base dedicada el commit conjunto de negocio, idempotencia, vínculo durable y outbox. Cortar antes de la señal y reintentar después de mudar, sin duplicar respuesta ni efecto. Probar turno justo y orden por destinatario. Un destino caído no agota los consumidores. |
| H08 · Herramienta y recuperación | H03, H06, H07 | Implementar provisión, inspección, migración, plan de traslado, ejecución, consulta, reanudación, reversión y retiro. Restringir por operador y separar credenciales de mantenimiento del runtime. Producir salida estructurada de la CLI y auditar actor, motivo, origen, destino, avance y resultado sin secretos. Inyectar cortes en cada una de las siete fases y comprobar la recuperación descrita abajo. |
| H09 · Compatibilidad integral | H05–H08 | Completar la matriz por área, incluidos lectores, reportes y trabajos de mantenimiento. El traslado rechaza antes del corte un módulo o tabla sin cobertura. IntegrationTests verifica que se conserva la conducta con datos reales de prueba y que la organización vecina queda intacta. |
| H10 · Operación | H03–H09 | Integrar con el despliegue, monitoreo y recuperación de E10. Completar el runbook con comandos comprobados, permisos, rotación, alarmas, restauración y criterios de reactivación. Probar una base demorada, una caída y una incompatible sin retirar todas las réplicas. |

### Matriz obligatoria de H09

| Área | Casos que deben conservarse |
|---|---|
| Identidad, organización y Plataforma | Alta, invitación, selección B2C/B2B, membresía, empresa, roles, revocación inmediata, suspensión, acceso técnico con evento y prueba reciente. Una cuenta accede a organizaciones de servidores distintos. |
| Sitio público e interacción | Directorio y subdominio, vínculo entre chat empresarial y copia personal, baja y retención de ambas partes. Resolver la FK de engagement a chats antes de moverlos. |
| Formularios | Plantilla global y contador de uso, catálogos, publicación, respuestas numeradas, cálculos, aprobaciones, PDF, adjuntos, reportes y trabajos pendientes. |
| WhatsApp | Canales globales, chats, mensajes entrantes durante el corte, Flows, medios, difusiones, plantillas, reintentos, purga y orden de envíos. En [323](../../modulos-y-suscripciones/spec-parte-datos-y-contrato.md) distinguir aceptación durable, chat y captura. Probar pérdida del último derecho, traslado entre aceptación y registro, recibo de Flow único y recuperación sin transacción entre bases. |
| Asistente | Agentes, conversaciones, adjuntos, propuestas, ejecución y atribución. Comprobar que reserva, consumo, cuotas y cierre financiero conservan sus garantías ante reintentos. |
| Integraciones | Emisión, rotación y revocación de secreto y credencial, aislamiento de herramientas MCP, empresa autorizada e idempotencia durable. |
| Archivos, privacidad y auditoría | StoredFiles y vínculos, permisos de descarga, limpieza, historial, datos cifrados, exportación y baja por organización. Un destino inaccesible impide declarar completa una exportación o baja incompleta. |

### Controles que crecen con el proyecto

Pedido del usuario del 2026-12-26: que nadie tenga que acordarse. Cada control encuentra solo lo nuevo y falla en GitHub el día que se agrega, no el día de la mudanza.

| Qué frena | Control | Estado |
|---|---|---|
| Una tabla que no dice en qué base vive | `StorageLocationTests` recorre el modelo y exige su fila en el inventario | hecho en H01 |
| Algo nuevo que mezcla las dos bases | `StorageLocationTests` con `StorageCrossings.txt`, que solo baja | hecho en H01 |
| Una ruta que no respeta el mantenimiento | `TenantAvailabilityContractTests` las encuentra y las llama a todas. `AccessDeclarationTests` cierra la lista de excepciones | hecho en K1 |
| Un trabajo de fondo que se saltea el mantenimiento | `BackgroundAvailabilityTests` los encuentra solos. El que corre por el ejecutor común, o no toca datos de organizaciones, no declara nada. El que atiende a varias juntas va en `BackgroundAvailability.txt`, que dice si ya espera o si queda para H07 | hecho antes de H07 |
| Una mudanza que deja datos afuera | Una mudanza de prueba en GitHub: llena cada tabla operativa del modelo, muda la organización, compara fila por fila y comprueba que la vecina quedó igual. Una tabla sin datos de prueba la hace fallar | condición de cierre de H08 y H09 |
| Datos de una organización en dos bases, ya en producción | La misma comparación al terminar cada mudanza real, y una pasada todas las noches con alarma | condición de cierre de H08 y H10 |

## Procedimiento de traslado que debe implementar H08

1. Obtener exclusividad central por organización y registrar la versión esperada. Comprobar módulos, esquema, capacidad, claves, objetos, permisos, recuperación y destino sin colisiones. Mantener el destino cerrado al tráfico.
2. Activar mantenimiento en todas las entradas, también lecturas, caché, conexiones persistentes, MCP y jobs. Detener nuevas admisiones. Aceptar webhooks solo después de persistirlos de forma durable o provocar el reintento previsto por el proveedor.
3. Drenar transacciones, leases y efectos en ejecución. Identificar pendientes y resultados inciertos. Conciliar con el proveedor o detener el paso si la repetición podría duplicar un efecto. Cerrar en origen la barrera local y comprobar que ninguna copia antigua puede escribir.
4. Exportar selectivamente con un manifiesto de tablas y objetos. Preservar IDs, relaciones, auditoría, borrado lógico, deduplicación y trabajo pendiente. Importar de forma reanudable con privilegios acotados. Evitar que triggers, seeds, avisos o consumidores vuelvan a producir efectos. Conservar los objetos compartidos cuando sigan accesibles y verificar integridad y descifrado.
5. Comparar cantidades, contenido y relaciones por organización, validar RLS, archivos, contadores y lecturas internas. Cambiar la asignación central solo si coinciden origen y versión. Avanzar la versión y las generaciones pertinentes. Verificar el destino antes de abrirlo. Mantener el origen bloqueado.
6. Habilitar el destino con su nueva versión y reactivar admisión y consumidores. Comprobar continuidad, reconciliar pendientes y retirar la copia antigua según la política de retención y privacidad. Registrar cada transición de forma reanudable.
7. Ante una interrupción, comprobar el estado efectivo de ambas bases antes de retomar. Si hay dudas, mantener el bloqueo. Antes de admitir escrituras nuevas se puede volver al origen con una versión superior y el destino cerrado. Después de habilitarlas, congelar y reconciliar o trasladar de vuelta los datos actualizados. Nunca reabrir una copia atrasada.

## Despliegue y verificación

- **B4, B6, B11.** Promover el mismo artefacto con OIDC. Separar permisos de provisión, migrador y aplicación. Verificar versión instalada, migrar primero un destino piloto y seguir en lotes con dos versiones compatibles según ADR 0060. Bloquear solo destinos incompatibles. No iniciar traslados mientras haya procesos capaces de ignorar la barrera.
- **B7 y B10.** Sumar pools por servidor físico para todos sus destinos, réplicas, versiones, locks y administración. Medir espera, errores, consumo y atraso de trabajos por instancia y atribuir uso por organización sin etiquetas ilimitadas. Separar disponibilidad del núcleo de la salud de cada destino.
- **Código listo.** Revisar límites, módulos opcionales y amenazas de cruce de datos. Incorporar la matriz a ArchitectureTests e IntegrationTests y al CI de E10. Actualizar arquitectura, reglas, guías, runbook y fichas al implementar cada cambio. Retirar este plan al cierre y transferir la verificación al backlog.
- **Verificada.** Con Aspire o Testcontainers probar base única y topología con dos compartidas, una dedicada y dos servidores independientes. Recorrer compartida a dedicada, regreso, entre compartidas y entre servidores con dos copias de la API. Ejecutar los casos de H09 antes y después, incluida una sesión abierta y otra organización activa. Ensayar restauración selectiva en entorno aislado con envíos apagados, reconciliando claves, archivos, bajas y revocaciones posteriores. Repetirlo en la instalación de Azure sin exigir contratar servidores dedicados.

## Textos para los chats

- **Back, al retomarla.** Repasá H01 y después implementá H02–H10, sobre lo que fijó [K1](#contrato--k1-con-h01). Probá el traslado y la recuperación sobre PostgreSQL real con proveedores simulados.
- **Front.** El manejo de los tres errores ya está. Con H08, recorré un traslado real: sesión abierta, algo sin guardar, otra organización y Personal.

## Cambios al contrato

Lo que K1 cambió o precisó sobre lo que pedía este plan:

- **Un tercer error,** `Tenancy.Tenant.ReloadRequired`. Con dos no alcanzaba: una pantalla que durmió durante todo el traslado nunca ve el mantenimiento y guardaría con una versión vieja.
- **La sesión lleva la revisión de los datos,** firmada en el token de empresa. Es lo que permite rechazarla en el servidor sin que el cliente indique nada.
- **En MCP el error va dentro del resultado de la herramienta** y no como 503 del transporte. Así el cliente sigue conectado y puede explicar qué pasa.

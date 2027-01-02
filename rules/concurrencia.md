---
title: "Ediciones simultáneas (concurrencia optimista)"
sidebarTitle: "Dos personas a la vez"
icon: "users"
---

<Info>
**Regla:** toda entidad que se edita desde una pantalla lleva **versión**. Si dos personas la editan a la vez, la segunda que guarda recibe 409 `General.ConcurrencyConflict` y **no pisa** los cambios de la primera.
</Info>

**Qué pasa cuando dos personas editan lo mismo:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Dos personas abren la misma ficha"] --> B["La primera guarda: la ficha cambia de versión"]
  B --> C["La segunda guarda con la versión vieja"]
  C --> D["409: no pisa lo que guardó la primera"]
  D --> E["La pantalla avisa que otra persona la cambió"]
  E -->|"Ver lo nuevo"| F["Trae lo guardado; si había cambios, confirma"]
  E -->|"Seguir editando"| G["Conserva lo que escribió en el formulario"]
```

## Cómo se hace
1. **La entidad** implementa `IVersioned` (`uint Version { get; }`). La convención de EF la mapea a la columna de sistema `xmin` de PostgreSQL con `IsRowVersion()`: no hace falta una columna nueva.
2. **La lectura:** el `*Response` de la ficha trae `version`.
3. **La escritura:** para editar o borrar una fila versionada existente, el pedido trae la versión leída y el repositorio fija esa versión original. Un contrato puede usar `uint?` para detectar la omisión. Solo se acepta `null` como versión inicial cuando el caso admite crear la fila ausente y controla dos altas simultáneas.
4. **La respuesta:** 200 con `VersionResponse` (`{ version }`), armada después de `ExecuteInTransactionAsync` con `VersionResponse.Of(result)`: es la versión que EF trae del mismo `UPDATE`, nunca una relectura. Un `DELETE` responde 204.
5. **El conflicto:** `SaveChanges` lanza `DbUpdateConcurrencyException`, `UnitOfWork` deshace y la traduce a `ConcurrencyConflictException`, y `GlobalExceptionHandler` responde 409 con `ProblemDetailsMapper`. Es la única excepción que llega como respuesta de negocio.
6. **El front** manda la versión con la que arrancó o se reinició el formulario (al cargar, con «Ver lo nuevo» o al descartar) y, después de guardar, la que respondió el guardado. Lo lleva `useEditForm` (front: guía «Formularios», «Ediciones simultáneas»).

### Cuándo cambia algo
- **Respuesta compuesta:** si el contrato devuelve el recurso dentro de una respuesta mayor, la acción declara `[ResponseVersion("Conversation.Version")]`. Exige 200 y una ruta de propiedades que exista y termine en `uint`.
- **Sumarse a un pedido de Soporte** (`POST …/requests/{id}/joins`) compara la versión del pedido, crea la participación una sola vez y responde 202 con el mensaje aceptado. La adhesión no se edita. La ficha relee el pedido. `VersionedContractTests` controla esa acción y su idempotencia.
- **Revocar una credencial de integración** (`POST …/integrations/{id}/revoke`, de Organización y de Plataforma) compara la versión y responde 204, como un borrado: la credencial ya no se edita.
- **Guardar sin cambios también compara la versión.** Una entidad `IAuditable` escribe `ModifiedAtUtc`; sin ninguna columna escrita, EF no manda el `UPDATE` y no compara nada.
- **Guardar sin cambios sin escribir ni auditar** (los valores de una persona en Formularios): el servicio compara la versión leída con la pedida antes de las reglas. Una fila que puede no existir lleva `version` nula; dos primeras filas a la vez chocan en su índice único, que se traduce a `ConcurrencyConflictException` (`FormPersonDataValueEditor`).
- **Una acción de un clic** (activar, desactivar) también manda `version`, así una fila vieja en pantalla no revierte un cambio.
- **La única versión a mano** es `ProfileVersion` de «Tus datos» (`ApplicationUser.MarkProfileSaved`).

### Varias copias
La Api corre en dos o más copias que atienden a todas las organizaciones. Lo que hace una copia en segundo plano no se repite en otra:
- **Cada trabajo de fondo que borra o avisa corre una vez entre copias:** el recurrente por Hangfire y el disparado por un hecho por RabbitMQ ([Trabajos de fondo](/rules/trabajos-de-fondo)). El reclamo por fila (`FOR UPDATE SKIP LOCKED` y un lease que vence) protege además entre versiones durante un despliegue ([ADR 0060](/decisions/0060-dos-versiones-conviven)).
- **Un trabajo recurrente no suma otro turno propio:** el bloqueo de `ScheduledJobLocks` ya evita que se cruce consigo mismo, también con una versión anterior. Lo que no se puede repetir en un proveedor reserva además cada operación (`WhatsAppTemplateOperationService`).
- **Todo archivo nuevo va por `StoredFiles`** y comparte la categoría del núcleo, que toda copia conoce ([Archivos](/rules/archivos)). La limpieza borra solo sus categorías declaradas (`IFileStoreMaintenance.ListUnconfirmedAsync`); una categoría propia queda para lo anterior a la [ADR 0075](/decisions/0075-archivos-en-el-nucleo), nunca compartida: una copia vieja borraría lo que no conoce.
- **Lo que sale para una misma persona respeta su orden:** el outbox toma lo siguiente de un destinatario solo si no tiene otra salida en curso (`NOT EXISTS` sobre su `OrderingKey`, en `OutboxDispatchStore`).
- **Una copia con otro anillo de claves no toma lo que no puede abrir.** Al arrancar, los consumidores de la misma réplica comparten una sola verificación en curso. Cancelar una espera no interrumpe las demás. Si falla la consulta, la siguiente llamada vuelve a verificar. El control entre réplicas sigue en la base. Para cada mensaje con `RequiresKeyRing`, `QueuedMessageRunner` verifica el anillo y `DispatchReceiver` aplaza la entrega si no coincide, sin gastar un intento. El drenaje del outbox y de la entrada de WhatsApp consulta cada `IKeyRingReadiness` al empezar la vuelta.
- **Un Guid v7 no ordena lo creado en el mismo milisegundo:** se ordena por un dato propio (la posición, la hora del pedido) y el `Id` va solo como último desempate.
- **Los choques entre pedidos y copias**: ningún estado compartido vive en la memoria de una clase (KAN-674: lo que vale entre copias va a PostgreSQL o Redis, y lo que es a propósito de la copia, en la lista de `SharedMemoryStateTests` con su motivo); varias filas se bloquean siempre en el orden de su clave (KAN-677: `ORDER BY` en todo `FOR UPDATE` o `FOR SHARE` que puede tomar más de una, y las de una sola fila en `RowLockSingleRowList.txt`); un lugar de `IExclusiveSlots` que se pierde corta el trabajo (KAN-678: `LeaseLost` se ata al token con `CreateLinkedTokenSource`); los reintentos de entrega se alargan al azar hasta un 25 % (KAN-680: `DispatchReceiver.RetryJitter`; los clientes HTTP usan el jitter de Polly), para que lo que falló junto no vuelva junto; un tope se cuenta bajo un lock del mismo alcance que el conteo (KAN-675: el tope diario de difusiones bloquea la organización, no el número); un aviso de un proveedor que llega tarde no pisa uno nuevo (KAN-676: se guarda la hora del proveedor del último aplicado y uno anterior no cambia nada); y un recorrido largo de un mensaje va por tandas cortas, cada una en su transacción, con el cursor en el mensaje que sigue (KAN-704). Un trabajo que deja una marca toma su lock entero y quienes terminan lo que marca, compartido (`AcquireSharedAdvisoryLockAsync`, como `WhatsAppWaitingNoticeWriter`): no se esperan entre ellos ni se pierden una marca sin confirmar.

### Tomar sin esperar
Lo que no corre dos veces a la vez para una misma persona responde enseguida, sin esperar. Ninguna de estas formas es `AdvisoryLockExtensions`, que espera dentro de la transacción:
- **`IExclusiveSlots`** ([ADR 0064](/decisions/0064-reglas-de-toda-la-ia) §4): un lugar con un solo dueño, en Redis y, sin Redis, de la copia ([ADR 0058](/decisions/0058-sin-redis-la-copia-sigue-en-el-trafico)). Va cuando alcanza con uno por dueño, como las subidas (`UploadLease`).
- **Una barrera con vencimiento en PostgreSQL** (`IFormWorkLease` sobre `tenant."FormWorkLeases"`): un `INSERT … ON CONFLICT` que pisa solo una vencida, en una conexión y una transacción propias, que vence sola si la copia se cae. Va cuando el tope vale entre copias también sin Redis, o cuando hay que contar lugares por organización y en la instalación.
- **En una ruta multipart** la toma un filtro de recurso antes de la idempotencia y del enlace de `[FromForm]`, y la suelta al terminar: sin lugar, no se lee el cuerpo. Una ruta sin cuerpo la toma en su servicio.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Un `PUT` o `DELETE` de una entidad `IVersioned` sin `version` en el contrato | el último que guarda pisa en silencio | `VersionedContractTests` |
| Responder 204 a un guardado con `version` que deja el recurso editable, o devolver una versión releída | la pantalla tomaría una versión que no vio | `VersionedContractTests` comprueba el contrato declarado. La revisión comprueba el origen de la versión |
| Incrementar a mano la versión de una entidad `IVersioned` | `xmin` ya la lleva | el [arnés de reglas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md#reglas-del-cambio) detecta incrementos explícitos y avisa si se retira la versión del contrato |
| Atrapar `DbUpdateConcurrencyException` en un servicio para reintentar | se pierde el cambio del otro | el arnés avisa de la captura y la revisión comprueba qué hace |
| Pedir `version` en las transiciones de la cuenta sin formulario (suspender, reactivar, cerrar sesiones, la baja) | un ingreso daría un 409 falso; las protege su estado bajo el lock | `PlatformAccountStateTests` y `PlatformAccountDeletionTests` ejecutan las acciones sin versión del formulario |
| En el front, guardar con la versión de una relectura posterior | pisa el cambio del otro sin 409 | En el front, `useEditForm.test.tsx` y `RoleEditorPage.test.tsx` conservan la base y prueban el conflicto |

## Copiá de
- `Domain/Common/IVersioned.cs` y `Infrastructure/Persistence/Configurations/Tenant/RoleConfiguration.cs`.
- La respuesta: `Application/Models/Common/VersionResponse.cs` y `UpdateAsync` de `Application/Services/Roles/RoleService.cs`.
- Tomar sin esperar: `Api/Modules/Assistant/AssistantUploadSlotAttribute.cs` (`IExclusiveSlots`), y `Infrastructure/Modules/Forms/Persistence/Repositories/FormWorkLeaseStore.cs` con `Api/Modules/Forms/FormCatalogFileSlotAttribute.cs` (la barrera en PostgreSQL).

## Lo verifica
- `VersionedContractTests`: toda edición de una entidad versionada pide `version` y responde la nueva.
- `FormPersonDataTests`: guardar sin cambios compara la versión y no escribe ni audita los valores.
- `AssistantUploadSlotTests`: una segunda subida de la misma persona recibe 429 enseguida y otra persona sigue subiendo.
- `SharedMemoryStateTests`, `RowLockOrderTests`, `ExclusiveSlotLeaseTests`, `QueuedMessageRetryJitterTests` y los topes en paralelo de `BusinessSignupTests`, `FormPersonDataTests` y `AssistantAttachmentsConcurrencyTests`: estado en memoria, orden de los locks, `LeaseLost` atado al trabajo, reintentos desparramados y topes que no dejan pasar a dos.
- `FormWorkLeaseTests` y `FormCatalogFileSlotTests`: la barrera en PostgreSQL cuenta lugares por organización y en la instalación, vence sola y, tomada, se responde sin leer el archivo. `WhatsAppWaitingNoticeTests`: con el lock compartido, atender el último chat mientras se guarda su aviso igual borra la marca.

## Detalle
[backend.md §20](/architecture/backend-datos#20-reglas-de-datos-que-se-aplican-solas) · front: guía «Formularios», «Ediciones simultáneas» · [Trabajos de fondo](/rules/trabajos-de-fondo)

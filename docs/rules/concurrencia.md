# Ediciones simultáneas (concurrencia optimista)

**Regla:** toda entidad que se edita desde una pantalla lleva **versión**. Si dos personas la editan a la vez, la segunda que guarda recibe 409 `General.ConcurrencyConflict` y **no pisa** los cambios de la primera.

## Cómo se hace
- **Entidad:** implementa `IVersioned` (`uint Version { get; }`). La convención de EF la mapea a la columna de sistema `xmin` de Postgres como `IsRowVersion()`. No hace falta una columna nueva: Postgres la cambia en cada `UPDATE`.
- **Lectura:** el `*Response` de la ficha trae `version`.
- **Escritura:** el `*HttpRequest` de edición o de borrado trae `version`, **obligatorio**. El repositorio carga la entidad y fija la versión original: `repository.Get…(id, expectedVersion: request.Version)`.
- **Respuesta del guardado:** un `PUT` o `POST` con `version` responde 200 con `VersionResponse` (`{ version }`): la versión que quedó después del commit, la que EF trae del mismo `UPDATE` o `INSERT`. El trabajo de la transacción devuelve la entidad guardada y el servicio arma la respuesta después de `ExecuteInTransactionAsync`, con `VersionResponse.Of(result)`; nunca la relee. Un `DELETE` responde 204.
- **Respuesta compuesta:** cuando el contrato aprobado incluye el recurso y su versión dentro de una respuesta mayor, la acción declara `[ResponseVersion("Conversation.Version")]` (ruta de propiedades CLR). La guarda exige 200, que esa ruta exista en el tipo de éxito y termine en `uint`, y rechaza 204, rutas inexistentes o tipos distintos. Sigue siendo la versión devuelta después del commit; no se oculta ni se renombra `Version`. Los namespaces de contratos incluyen `Api.Modules.<Nombre>.Contracts` con forma exacta.
  La baja definitiva por `POST …/integrations/{id}/revoke` de Organización y Plataforma (KAN-341) comprueba la versión y responde 204 como un borrado. La credencial deja de poder editarse o rotarse. `VersionedContractTests` limita la excepción a esas dos acciones y comprueba que su único éxito sea 204.
- **Guardado sin cambios:** también compara la versión. Una entidad `IAuditable` se escribe sola (`ModifiedAtUtc`), `MarkUpdated` escribe todo y el perfil de la cuenta sube su versión. Sin una columna escrita, EF no manda el `UPDATE`, no compara la versión y la respuesta llevaría una que la pantalla no vio.
  - **Cuando guardar sin cambios no tiene que escribir ni auditar** (los valores de una persona, E16): el servicio compara la versión leída con la pedida antes de cualquier regla, también sin cambios, y responde la leída, que es la misma que mandó la pantalla; con cambios, el `UPDATE` la vuelve a comparar. Una fila que puede no existir todavía lleva `version` nula: nula con fila, o con versión y sin fila, es 409, y dos primeras filas a la vez chocan en su índice único, que el servicio traduce a `ConcurrencyConflictException` (`FormPersonDataValueEditor`, `FormPersonDataTests`).
- **Conflicto:**
  - `SaveChanges` lanza `DbUpdateConcurrencyException`;
  - `UnitOfWork` hace rollback y la traduce a `ConcurrencyConflictException`;
  - `ProblemDetailsMapper` responde 409 `General.ConcurrencyConflict`.
  
  Es la **única** excepción que llega al mapper como respuesta de negocio, porque siempre se responde igual.
- Las acciones de un solo clic que no dependen de lo que el usuario vio (activar, desactivar) también mandan `version`, así una fila vieja en pantalla no revierte un cambio.
- **Front:** el guardado de una pantalla manda la versión de lo que la persona está editando: la de la lectura con la que arrancó o se reinició el formulario (al cargar, con «Ver lo nuevo» y al descartar) y, después de guardar, la que respondió el guardado; nunca la de una relectura. Si otra persona guardó mientras la ficha estaba quieta, el back responde 409 y sale el cartel con «Ver lo nuevo». Lo lleva `useEditForm` (front: `docs/rules/formularios.md`, "Ediciones simultáneas").
- **Varias copias.** La Api corre en dos o más copias que atienden a todas las organizaciones (E10). Lo que hace una copia en segundo plano no se repite en otra:
  - **cada trabajo de fondo que borra o avisa corre una vez entre copias:** los trabajos recurrentes lo hacen por Hangfire y lo disparado por un hecho, por Wolverine ([trabajos-de-fondo](trabajos-de-fondo.md)); el reclamo por fila (`FOR UPDATE SKIP LOCKED` y un lease que vence) protege además entre copias y entre versiones durante un despliegue ([0060](../decisions/0060-dos-versiones-conviven.md)), e `IExclusiveSlots` por ciclo queda solo en la sincronización de plantillas de WhatsApp (KAN-105, [ADR 0058](../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md)), un despliegue más;
  - **la limpieza de archivos borra solo sus categorías declaradas** (`IFileStoreMaintenance.ListUnconfirmedAsync(categoría, …)`). Un tipo nuevo de archivo lleva una categoría nueva: si comparte la de otro, una copia vieja no conoce su tabla y lo borra. Los usos de `StoredFiles` comparten la categoría del núcleo, porque toda copia conoce esa tabla (E18): [archivos](archivos.md);
  - **lo que sale para una misma persona respeta su orden:** la reserva toma lo siguiente de un destinatario solo si no tiene otra salida en curso (`NOT EXISTS`). Así un texto no llega antes que el aviso con un PDF que otra copia todavía está subiendo;
  - **una copia con otro anillo de claves no toma lo que no puede abrir:** con Wolverine, el anillo de claves lo mira el ejecutor por mensaje (`RequiresKeyRing`) y vuelve a agendar sin gastar el intento ([trabajos-de-fondo](trabajos-de-fondo.md)); en el drenaje del outbox y de la entrada de WhatsApp, el consumidor y el drenaje consultan cada `IKeyRingReadiness` al empezar la vuelta y no toman nada si uno dice que no ([0064 §11](../decisions/0064-reglas-de-toda-la-ia.md), `OutboxDispatcherScopeTests`, `AiKeyRingWhatsAppInboundTests`);
  - **un Guid v7 no ordena lo creado en el mismo milisegundo:** lo que se crea en una misma unidad de trabajo se ordena por un dato propio (la posición, la hora del pedido) y el `Id` va solo como último desempate.
- **Tomar sin esperar.** Lo que no corre dos veces a la vez para una misma persona no espera a la otra vez: responde enseguida. Ninguna de las dos formas es `AdvisoryLockExtensions`, que espera dentro de la transacción del guardado:
  - **`IExclusiveSlots`** ([ADR 0064](../decisions/0064-reglas-de-toda-la-ia.md) §4): un lugar con un solo dueño, en Redis y, sin Redis, de la copia ([0058](../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md)). No cuenta lugares. Va cuando alcanza con uno por dueño y un lugar por copia sin Redis no rompe nada, como las subidas del Inicio;
  - **una barrera con vencimiento en PostgreSQL**, como `IFormWorkLease` sobre `tenant."FormWorkLeases"` (C11 de la E12): un `INSERT … ON CONFLICT` que pisa solo una vencida, en una conexión y una transacción propias, fuera de la del servicio; se suelta al terminar y vence sola si la copia se cae. Va cuando el tope tiene que valer entre copias también sin Redis, o cuando hay que contar lugares: por organización y en la instalación. Las tomas se ordenan con un advisory lock que dura solo esa transacción corta, y la instalación se cuenta con una función `SECURITY DEFINER` que devuelve solo un número;
  - **en una ruta multipart** la toma un filtro de recurso que corre antes de la idempotencia y del enlace de `[FromForm]`, y la suelta al terminar el pedido: sin lugar, no se lee el cuerpo (`AssistantUploadSlotAttribute`, `FormCatalogFileSlotAttribute`). Una ruta sin cuerpo la toma en su servicio.

## Prohibido
- Una columna `Version` o `RowVersion` manual incrementada a mano, salvo `ProfileVersion` de «Tus datos» (la excepción de arriba).
- Pedir `version` en las transiciones de estado sin formulario de la cuenta cubiertas por T18b (suspender, reactivar, cerrar sesiones, la baja): un ingreso daría un 409 falso. La protege el estado de la transición, bajo el lock.
- Un `PUT` o `DELETE` de una entidad `IVersioned` sin `version` en el contrato.
- Atrapar `DbUpdateConcurrencyException` en un servicio para "reintentar": se pierde el cambio del otro.
- "El último que guarda gana" en silencio.
- Responder 204 a un guardado con `version` que deja el recurso editable, o responder una versión releída después del commit: si otra persona guardó en el medio, la pantalla tomaría como base una versión que no vio.
- En el front, guardar lo que la persona empezó a editar con la versión de una relectura posterior: pisa el cambio de la otra persona sin 409.

## Copiá de
- `Domain/Common/IVersioned.cs` (E2) y `Infrastructure/Persistence/Configurations/Tenant/RoleConfiguration.cs` (E4).
- La respuesta del guardado: `Application/Models/Common/VersionResponse.cs` y `UpdateAsync` de `Application/Services/Roles/RoleService.cs` (E7).
- Tomar sin esperar: `Api/Modules/Assistant/AssistantUploadSlotAttribute.cs` (`IExclusiveSlots`), y `Infrastructure/Modules/Forms/Persistence/Repositories/FormWorkLeaseStore.cs` con `Api/Modules/Forms/FormCatalogFileSlotAttribute.cs` (la barrera en PostgreSQL, E12).

## Lo verifica
- `VersionedContractTests` (E2)
- `AssistantUploadSlotTests`, `FormWorkLeaseTests` y `FormCatalogFileSlotTests` (E12)

## Detalle
[backend.md §20](../architecture/backend.md#20-reglas-de-datos-que-se-aplican-solas) · front: `docs/rules/formularios.md`, "Ediciones simultáneas".

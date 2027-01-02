---
title: "Idempotencia: un doble clic o un reintento no duplica"
sidebarTitle: "No duplicar"
icon: "copy-check"
---

<Info>
**Regla:** todo `POST` que crea o dispara un envío lleva `[Idempotent]`, incluso si responde 200 o 204. Un `POST` de consulta sin efectos no lo necesita. El front genera `Idempotency-Key` al abrir el formulario y la repite en cada reintento de la misma operación.
</Info>

**Qué pasa cuando el mismo pedido llega otra vez:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega un pedido que crea o envía, con su clave"] --> B["¿La clave ya se usó?"]
  B -->|"No"| C["Se ejecuta y se recuerda el resultado, salvo un 5xx"]
  B -->|"Sí"| D["¿Es el mismo contenido y la misma ruta?"]
  D -->|"No"| E["422: la clave ya se usó para otro pedido"]
  D -->|"Sí"| F["¿El primero ya terminó?"]
  F -->|"Todavía no"| G["409: la pantalla espera y reintenta"]
  F -->|"Sí"| H["Devuelve lo ya hecho sin repetirlo, si todavía puede verlo"]
```

## Cómo se hace
1. **Back:** `[Idempotent]` en la acción; `IdempotencyFilter` hace el resto, con `IIdempotencyStore` (el puerto de Application que implementa Infrastructure).
2. **Reserva:** `(TenantId?, UserId, Key)` en `platform.IdempotencyKeys`, con índice único, **en su propia transacción**, junto con el hash del cuerpo y la ruta.
3. **Clave nueva en `BufferedJson`:** al terminar la acción, el filtro guarda las respuestas de 200 a 499, incluido el encabezado `Location` si existe. Usa un token independiente del pedido. Con 5xx libera la reserva. Los modos durables confirman el vínculo con el efecto.
4. **Clave terminada:** devuelve la respuesta guardada, con `Idempotent-Replayed: true`, sin ejecutar nada.
5. **Clave en curso:** 409 `Request.InProgress`. Si la fila que impidió reservar desaparece antes de leerla (una liberación o un vencimiento a la vez), la reserva se reintenta una vez y después responde lo mismo, nunca un 500.
6. **Misma clave con otro cuerpo u otra ruta:** 422 `Request.IdempotencyKeyReused`. **Sin encabezado:** 400 `Request.IdempotencyKeyRequired`.
7. **Front:** `useIdempotentMutation(fn)` crea la clave al montar el formulario o el diálogo y la manda en cada intento, también al tocar «Reintentar» o al repetir después de renovar la sesión. La conserva ante un error de red o un 5xx y la renueva después de un éxito o de un 4xx definitivo.
8. Ante un 409 `Request.InProgress`, el front conserva la clave, espera y reintenta hasta 30 veces; al desmontar, cancela la espera.

### Qué cuenta como el mismo pedido
- **Multipart:** cuenta el formulario normalizado, no el orden de las partes ni el boundary, que el navegador arma de nuevo. Cuentan cada campo con sus valores y, de cada archivo, el campo, el nombre, el tipo, el largo y el contenido; el orden entre preguntas no cuenta, pero el de los archivos de una misma pregunta sí.
- Un multipart mal formado cuenta por sus bytes; un cuerpo de más (413) o un cliente que cortó no se vuelven a leer.
- **Ruta `[PublicSite]`:** la organización que resuelve `IPublicSiteContext` es parte de la ruta lógica, así que repetir la clave en otro sitio da 422. Los filtros de publicación, acceso y módulo se evalúan antes del replay.

### Cuándo usar cada modo
- **`BufferedJson`** (el de siempre): guarda la respuesta entera en el store.
- **`DurableReference`:** para respuestas privadas de un módulo que se pueden reconstruir. El store global guarda solo datos técnicos (alcance, clave, hash, ruta, estado, tipo e id de la referencia, status y `Location`), nunca un título, un texto, un nombre de archivo ni bytes.
- El vínculo va en `DurableIdempotencyBindings` (o `PlatformDurableIdempotencyBindings`) y se confirma en la misma unidad de trabajo que el efecto. Cada caso nuevo se declara con un `IDurableIdempotencyContributor`, sin sumar `IdempotencyKey` ni `BodyHash` a una tabla de negocio.
- **`DurableStream`:** admite un stream; este mecanismo no lo habilita para replay.
- **Escrituras por MCP:** el dueño del vínculo es la credencial de integración firmada, y la ruta lógica es `mcp:<herramienta>`.
- **Acciones confirmadas en otro canal:** el dueño es la persona, la clave es la del intento de la propuesta y la ruta lógica es `action:<id>@<versión>`. Un pedido HTTP empieza siempre con `/`, así que no la puede imitar. El servicio deja el vínculo con `BindReceipt`, que no hace nada si el guardado viene de la pantalla.

### Qué revalida el replay
- Toda acción durable declara su verificador. `[IdempotencyDurable]` usa `DurableIdempotencyAdapter` por defecto. Para uno propio se indica su tipo concreto. Autoriza antes de reservar y busca su vínculo privado antes de consultar la reserva global.
- Antes del replay, el módulo revalida el dueño, el acceso, la organización, la cuenta, la membresía, los legales, la habilitación, los permisos y el objeto. Vencer las 24 h, perder la confirmación o cortar la respuesta después del commit no habilitan repetir un efecto ya confirmado.
- Lo borrado deja una marca técnica sin contenido: otra ruta o cuerpo da 422, y la misma operación, 404.
- `[IdempotencyReplay(typeof(...))]` revalida una prueba sensible antes de devolver lo guardado, también un 4xx (`AssistantNoticeReplayVerifier`).
- Una reserva en curso sin vínculo y más vieja que `Idempotency:StaleReservationMinutes` (15) quedó de una copia que murió antes del commit: el reintento la retoma con `IIdempotencyStore.TakeOverStaleAsync`, que le cambia el `Id`. Vale para el filtro HTTP y para `ActionSaveInvoker`.
- **Si la copia que se demoró sigue viva,** las dos pueden llegar a guardar y el índice único del vínculo deja pasar una sola. `CompleteReferenceAsync` no falla si la reserva ya es de otra copia. Antes de devolver un rechazo, `ActionSaveInvoker` vuelve a mirar el vínculo y autoriza de nuevo: si lo guardó la otra, responde eso. Vale también para MCP con clave.
- **Una acción que falla al guardar** (`ActionSaveInvoker`) suelta la clave solo si es seguro que no quedó nada: la base rechazó la transacción (clave única, clave foránea, versión, interbloqueo) o se canceló antes del commit. Lo decide `DatabaseFailure.IsRolledBack`. Con una conexión caída o un commit sin respuesta (`CommitCanceledException`), la clave sigue tomada hasta que se retoma: pudo haber guardado.

### Vencimiento
- La clave es un UUID válido 24 h. `IdempotencyCleanupJob` (una vez por día entre copias, [Trabajos de fondo](/rules/trabajos-de-fondo)) borra las vencidas y los vínculos durables vencidos por lotes de 5.000 con `FOR UPDATE SKIP LOCKED`, con un carril de `CleanupDrain` para las claves, uno para Plataforma y uno por organización: un carril que falla no frena a los demás y deja la corrida fallida.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Un `POST` que crea o envía sin `[Idempotent]`, o uno durable sin verificador | el reintento duplicaría | [arnés de reglas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md#reglas-del-cambio) y `IdempotentActionsTests`. Si el efecto no se deduce de la respuesta, lo confirma la revisión |
| Generar la clave en cada envío | el reintento traería otra | En el front, `useIdempotentMutation.test.ts` y `RoleEditorPage.test.tsx` distinguen reintentar de corregir la operación |
| Preguntar «¿ya existe?» sin reserva con índice único | dos pedidos simultáneos pasarían | `AuditAndIdempotencyModelTests` exige unicidad. `IdempotencyTests` comprueba el 409, una ejecución y la respuesta repetida. `DurableIdempotencyTests` verifica de nuevo el acceso al repetir |
| Guardar la respuesta antes de que el caso de uso confirme | un rollback dejaría un replay falso | `IdempotencyTests` |
| `IdempotencyKey` o `BodyHash` en una tabla de negocio, o un vínculo durable propio | se duplica la pieza del núcleo | `DurableIdempotencyArchitectureTests` |
| Confiar solo en deshabilitar el botón | no cubre reintentos ni dos pestañas | `IdempotencyTests` repite la misma clave desde otro cliente. Con claves distintas hace falta la restricción de negocio correspondiente |

## Copiá de
- `Api/Idempotency/IdempotencyFilter.cs` · front `../ArquitecturaBaseMutitenantFront/src/shared/api/useIdempotentMutation.ts`.

## Lo verifica
- `IdempotentActionsTests`: comprueba los `POST` que declaran 201 o 202 o llaman a `ToCreatedResult` o `ToAcceptedResult`. Verifica el tipo concreto del verificador durable salvo los contratos 501 temporales admitidos.
- `IdempotencyTests`: reserva, replay, clave en curso, otra ruta u otro cuerpo.
- `DurableIdempotencyArchitectureTests` y `DurableIdempotencyTests`: el modo durable usa la pieza común y no repite un efecto confirmado. `ActionSaveInvokerTests` y `AssistantActionContractTests`: qué fallas sueltan la clave, dos copias que llegan a guardar la misma acción y dos toques cruzados con la aplicación. `McpFormFolderTests` repite el cruce por MCP.
- `IdempotencyRequestDigestTests`: el multipart, con otro boundary y otro orden, y lo que no se vuelve a leer.
- `IdempotencyCleanupTests`: las vencidas por lotes, sin esperar una fila tomada ni tocar las vigentes.

## Detalle
[backend.md §20](/architecture/backend-datos#20-reglas-de-datos-que-se-aplican-solas) · [ADR 0077](/decisions/0077-patrones-transversales-pre-e18)

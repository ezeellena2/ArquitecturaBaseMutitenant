# Idempotencia: un doble clic o un reintento no duplica

**Regla:** todo `POST` que **crea** algo o **dispara** un envío (alta, invitación, reenvío, crear organización) lleva `[Idempotent]`. El front manda `Idempotency-Key`, **generada al abrir el formulario** y repetida en cada reintento.

## Cómo se hace
- **Back:** `[Idempotent]` en la acción. `IdempotencyFilter` depende de `IIdempotencyStore` en Application; Infrastructure implementa la reserva. El filtro hace el resto:
  1. **Reserva** `(TenantId?, UserId, Key)` en `platform.IdempotencyKeys` (índice único) **en su propia transacción**, junto con el hash del cuerpo y la ruta.
  2. **Clave nueva:** ejecuta la acción. Si la respuesta es 2xx o 4xx, **después del commit del caso de uso** guarda status + cuerpo en la misma fila. Si es 5xx, libera la reserva para permitir el reintento.
     La escritura de la respuesta usa un token independiente del pedido: si el cliente corta después del commit, la clave igual queda completada para el replay.
  3. **Clave terminada:** devuelve la respuesta guardada, con el encabezado `Idempotent-Replayed: true`, sin ejecutar nada.
     Una acción que necesita revalidar una prueba sensible declara `[IdempotencyReplay(typeof(...))]`. Su verificador recibe estado/cuerpo originales y comprueba la autorización vigente antes de devolver cualquier resultado cacheado, también 4xx. No se decide por nombre de controller o URL. Lo usa el aviso del Asistente (`AssistantNoticeReplayVerifier`); el canje del enlace de un solo uso de la E8, que también lo usaba, salió en la base de la 12 (179).
  4. **Clave en curso:** 409 `Request.InProgress`. En modo durable, una reserva en curso sin vínculo confirmado y más vieja que `Idempotency:StaleReservationMinutes` (15) quedó de una copia que murió antes del commit: el reintento la retoma (`IIdempotencyStore.TakeOverStaleAsync`, que le cambia el `Id` para que la copia vieja no la complete) en vez de esperar las 24 h.
  En un multipart, la huella no depende del orden entre preguntas pero sí del orden de los archivos de una misma pregunta; si llegan en orden alfabético, es la de antes.
  5. **Misma clave con otro cuerpo u otra ruta:** 422 `Request.IdempotencyKeyReused`.
     En un multipart, el «cuerpo» es el formulario normalizado: no cuentan el orden de las partes ni el boundary, que el navegador arma de nuevo en cada intento; cuentan cada campo con sus valores y, de cada archivo, el campo, el nombre, el tipo, el largo y el contenido. Un multipart mal formado cuenta por sus bytes y el enlace del formulario responde 400; un cuerpo de más (413) o un cliente que cortó no se vuelven a leer.
     La huella del multipart cambió de los bytes al formulario normalizado (KAN-60): un reintento que cruza ese despliegue con una clave de la versión vieja recibe 422 en lugar del replay. Es seguro, porque no ejecuta dos veces, y dura lo que la clave (24 h); por eso no se leyó un despliegue antes ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)).
     En una ruta `[PublicSite]`, la organización resuelta por `IPublicSiteContext` forma parte de la ruta lógica: repetir la clave en otro sitio da 422. Nunca se usa el `Host` sin resolver ni se cambia el tenant firmado. Los filtros de publicación, acceso y módulo se evalúan antes del replay.
  6. **Sin encabezado** en una acción `[Idempotent]`: 400 `Request.IdempotencyKeyRequired`.
- **Respuestas privadas de módulos:** `[Idempotent(Mode = IdempotencyMode.DurableReference)]` para JSON reconstruible y `DurableStream` para admisión de un stream. El store global sólo conserva scope/key/hash/ruta/estado/refKind/refId/status/Location; jamás título, texto, resultado de herramienta, nombre de archivo o bytes. `IdempotencyDurableAttribute` declara el verificador del módulo: autoriza antes de reservar y busca su binding privado antes de consultar la reserva global. El binding se confirma en la misma UoW que el efecto y conserva la respuesta original o su referencia durable. Vencer las 24 h, perder Complete, liberar una reserva o cortar la respuesta después del commit no habilita repetir un efecto ya confirmado. Borrar contenido conserva una tombstone técnica sin snapshot; otra ruta/body mantiene422, y la misma operación borrada devuelve404.
  El resultado HTTP implementa `IIdempotentReferencedResult`: entrega `Reference(Kind, Id, StatusCode, Location)` al filtro antes de escribir JSON. Los puertos genéricos están en `Application/Interfaces/Integrations/Idempotency/` y `Application/Models/Idempotency/`: el resolver devuelve `Result<IdempotentReplayResponse>`, cuyo valor concreto es `IdempotentReplayResponse<T>`, con la referencia y el DTO tipado. El núcleo transporta el valor sin importar el módulo, parsear su body privado ni usar reflexión para reconstruirlo. El módulo revalida dueño/acceso/organización/cuenta/membresía/legales/aviso/habilitación/permisos y objeto/enlaces antes del replay. La reserva global en curso no autoriza contenido. Desde la E9 toda acción en modo durable declara su verificador concreto: sin él, el filtro la dejaría pasar sin reserva ni replay. `DurableStream` no queda habilitado por este mecanismo. `BufferedJson` conserva su captura, mapper y verificador previos. El segundo factor de Plataforma (E9) usa el mismo protocolo en el núcleo: su vínculo vive en `identity.PlatformFactorOperations` y el replay revalida desafío o sesión, cuenta y sello antes de volver a emitir la cookie. Antes de la E18 ([ADR 0077](../decisions/0077-patrones-transversales-pre-e18.md), `KAN-457`), todo uso nuevo de `DurableReference` pasa a una sola pieza transaccional del núcleo (`DurableIdempotencyBindings` + `IDurableIdempotencyContributor` por caso) sin agregar `IdempotencyKey` ni `BodyHash` en tablas de negocio.
- **Escrituras por MCP:** el dueño del vínculo durable es la credencial de integración firmada. Se guarda en la UoW del efecto y se consulta antes de reservar en la ruta lógica `mcp:<herramienta>`. Cada contribuidor comprueba el permiso vigente y reconstruye un recibo con su identificador técnico, o la confirmación de una baja.
- La clave es un UUID, válido 24 h. Las vencidas las borra `IdempotencyCleanupJob` (`idempotency.cleanup`, una vez por hora entre copias en Hangfire, [trabajos-de-fondo](trabajos-de-fondo.md)), por lotes de 5.000 con `FOR UPDATE SKIP LOCKED` (dos copias no se esperan ni toman la misma fila, y no espera a una reserva en curso) y hasta 100 lotes por corrida; lo que queda sale en la siguiente.
- **Front:** `useIdempotentMutation(fn)`. Crea la clave al montar el formulario o el diálogo y la manda en cada intento (también al tocar «Reintentar» y al repetir el pedido después de renovar la sesión o de la prueba reciente del operador). Conserva la clave ante red o 5xx; la renueva después de un éxito o un 4xx definitivo para permitir corregir el formulario. Un 409 `Request.InProgress` conserva la clave, espera y reintenta hasta 30 veces; al desmontar cancela la espera y no vuelve a enviar.

## Prohibido
- Generar la clave en cada envío: el reintento traería otra y se duplicaría igual.
- Chequear "¿ya existe?" sin reserva con índice único: dos pedidos simultáneos pasarían los dos.
- Guardar la respuesta antes de que el caso de uso confirme.
- Confiar solo en deshabilitar el botón.

## Copiá de
- `Api/Idempotency/IdempotencyFilter.cs` (E2) · front `../ArquitecturaBaseMutitenantFront/src/shared/api/useIdempotentMutation.ts` (E1).

## Lo verifica
- `IdempotentActionsTests` (E1; desde la E9 también exige el verificador concreto del modo durable) y `DurableIdempotencyArchitectureTests` (E18)
- `IdempotencyTests` (E2), `DurableIdempotencyTests` (E18) e `IdempotencyRequestDigestTests` (E13, KAN-60): el multipart, con otro boundary y otro orden, y lo que no se vuelve a leer
- `IdempotencyCleanupTests` (E13, KAN-122): las vencidas por lotes, sin esperar una fila tomada y sin tocar las vigentes

## Detalle
[backend.md §20](../architecture/backend.md#20-reglas-de-datos-que-se-aplican-solas)

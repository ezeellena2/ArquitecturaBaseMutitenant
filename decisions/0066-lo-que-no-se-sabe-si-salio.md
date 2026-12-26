---
title: "ADR 0066 · Lo que no se sabe si salió por WhatsApp queda «Sin confirmar»"
sidebarTitle: "Lo que no se sabe si salió"
icon: "circle-check"
---

<Info>
**Estado:** enmendada · **Programada:** sí · **Aceptada:** 2026-11-18
</Info>

## Contexto

La salida de WhatsApp va por el outbox del núcleo: reclama con lease, llama a Meta fuera de la transacción y confirma en otra ([WhatsApp](/features/whatsapp#operación-y-entrega)). Hoy cualquier falla vuelve a pendiente y se reintenta con espera hasta `MaxAttempts`, y `OutboxStatus` tiene solo `Pending`, `Sent`, `Failed` y `Cancelled`. Si Meta recibió el mensaje y la respuesta se cortó, el cliente lo recibe dos veces.

La 80 lo había aceptado («la cola del núcleo no suma un estado incierto»), y por eso salieron «Envío sin confirmar» y su revisión de la E14 y la E21. El correo ya va para el otro lado: el núcleo deja de repetir lo incierto y la invitación suma `Uncertain` (N5, N8 y O3, programados en la segunda parte de la base).

## Decisión

1. **«No salió» y «no se sabe» se separan.** El transporte de WhatsApp clasifica cada falla:
   - **no salió:** no se conectó, Meta limitó (429), puso la cuenta en mantenimiento temporal (131057, KAN-108) o respondió un error con código que pide reintentar. Se reintenta a los 30 s, dos veces como mucho, y ese chat espera para no desordenarse;
   - **no se sabe:** se venció la espera, la respuesta llegó cortada o hubo un error del servidor sin código. Queda «Sin confirmar» y no se repite solo;
   - **definitivo:** un error de Meta que no cambia al repetir. Falla con su motivo (punto 3).
2. **Lo revisa una persona** (H2): cualquiera que puede enviar en esa bandeja; en Plataforma, con `platform.whatsapp.attend`. Revisa por el id del envío, y queda quién y cuándo. Revisar no reenvía ni dice que llegó: reenviar es mandar otro. Vuelven al envío de formularios (E14) y a los avisos de las reglas (E21) el estado y su revisión, con sus textos y tableros al planificar esas etapas.
3. **Por qué no salió** (H9): un código estable debajo de «No se pudo enviar», guardado en `FailureReason` y con su texto en es y en. Son `WhatsApp.Send.NotAllowed`, `WindowClosed`, `Undeliverable`, `RateLimited`, `MarketingLimit`, `TokenInvalid`, `PermissionMissing`, `Unavailable` y `Rejected`, además de `WindowClosed`, `ReadOnly` y `PaymentRequired`, que ya se responden al enviar. `MarketingLimit` (KAN-108) es el 131049, el tope de promociones por persona de Meta: antes caía en `RateLimited` y se reintentaba, y ahora falla con su texto y no se repite. Un 131042 que Meta responde al enviar marca además el número sin medio de pago (KAN-88). Un fallo temporal que Meta avisa por el webhook después de aceptar el envío (131000, 131016, 2, 133004 o 131057) es `FailedAfterAccepted`, no `Unavailable`, que dice que no hubo comunicación (KAN-15). `ConsentWithdrawn` no viene de Meta: es una promoción del chat que se frena antes de llamarla, porque la persona dejó de aceptarlas con el mensaje en la cola. Los logs van sin el número.
4. **Una invitación por WhatsApp dudosa** dice «Sin confirmar» en Usuarios y pide revisar con la persona antes de reenviarla, como la de correo.
5. **Apagar la Api no corta envíos** (H8): lo que esperaba su turno vuelve a la cola sin llamar a Meta, y lo que se corta después de llamar queda «Sin confirmar».
6. **Lo que contesta sale antes que los avisos** (H31): el operador, el asistente y la confirmación de un toque van antes que los avisos de las reglas y las difusiones. Dentro de un chat se respeta el orden. **Dentro de cada prioridad, la cola rota entre organizaciones** (KAN-113), para que una difusión grande no frene a las demás:
   - cada copia recuerda, por prioridad, la última organización que despachó, y la reserva siguiente toma la primera fila lista de la organización que sigue; después de la última viene el turno compartido y después vuelve a la primera;
   - la organización es la de la difusión o la del acceso activo (también el espacio personal de una persona), guardada en `OutboxMessages.TenantId`. Solo ordena: la cola es global, y nunca filtra ni autoriza por esa columna;
   - **lo que no tiene organización comparte un turno:** los códigos de ingreso, los avisos de la cuenta que salen fuera de un acceso, lo que Plataforma encola fuera de una organización y lo que encola la versión anterior, que no conoce la columna. Mil códigos de ingreso esperan como una sola organización. Lo que Plataforma encola dentro de `ITenantScope.Enter` va al turno de esa organización, porque ahí `TenantContext.TenantId` es la organización y `Outbox.Enqueue` la toma;
   - cada turno es una lectura de `IX_OutboxMessages_Rotation` (`Priority, TenantId, NextAttemptAtUtc, Id`) en su orden, que para en la primera fila que puede salir. No ordena la cola: con miles de avisos listos que pueden salir, reservar uno cuesta lo mismo que con diez (`OutboxClaimVolumeTests`). Ambos índices parciales de la reserva (`IX_OutboxMessages_Rotation` e `IX_OutboxMessages_OrderingStillToGo`) guardan solo lo que todavía puede salir (`NextAttemptAtUtc IS NOT NULL`): el historial de lo que agotó sus intentos queda en la tabla con su motivo, y adentro de cualquiera de los dos índices cada turno o comprobación de orden lo recorrería entero. `IX_OutboxMessages_OrderingStillToGo` reemplazó en KAN-185 a `IX_OutboxMessages_Ordering`, que guardaba también el historial: va con otro nombre y el viejo sale recién cuando el nuevo quedó válido, así la búsqueda de lo anterior de un chat nunca se queda sin índice ([migración](/guides/migracion#migraciones-sin-bloqueos), `OutboxMigrationTests`);
   - **la cota no vale para lo listo que no puede salir,** que la lectura filtra de a una fila: lo que espera algo anterior del mismo chat (`OrderingKey`), lo que está en curso y lo de un canal que la copia no tiene. Con el primero de un chat esperando su reintento y mil listos detrás, cada reserva que pasa por esa organización filtra las mil y lee unas 4.000 páginas (por cada una, la fila de la tabla y la búsqueda de lo anterior de su chat) antes de seguir con la organización que sigue. Crece con lo trabado de un turno, no con la cola entera, y no es una regresión: antes cada reserva leía y ordenaba toda la cola lista. `OutboxClaimVolumeTests` lo deja medido. (`IX_OutboxMessages_Due` quedó retirado en KAN-185).
7. **El estado es del núcleo y neutral:** el outbox suma «Sin confirmar» como capacidad de la cola, y cada transporte clasifica sus fallas. El núcleo no nombra a WhatsApp, y el correo usa el mismo estado.
8. **Con Wolverine no cambia** (precisión del 2026-12-07, [0076](/decisions/0076-mensajeria-y-trabajos-programados)): `OutboxMessage` sigue siendo el registro de lo que sale a una persona, con su reserva en `OutboxDispatchStore`, su rotación, su orden por chat y «Sin confirmar». Los sobres de Wolverine se borran al procesarse y no lo reemplazan. Si KAN-398 (KAN-422) despierta el despacho con Wolverine, Wolverine solo avisa: la reserva y el estado siguen acá.

## Consecuencias

- Vuelven a la E14 y a la E21 el estado y una revisión que la 80 había sacado. Sus specs y tableros se ajustan al planificarlas.
- Un mensaje dudoso puede no haber llegado, y nadie lo repite solo: decide la persona.
- Con dos versiones ([0060](/decisions/0060-dos-versiones-conviven)), el estado nuevo se lee un despliegue antes de escribirse.
- **Excepción acotada a la 0060** (Tanda 10A, KAN-108): `WhatsApp.Send.MarketingLimit` se escribe en el mismo despliegue en que se empieza a leer. Es seguro porque `FailureReason` es texto libre y la versión anterior, que no conoce el código, lo muestra con el texto de otro motivo (`Send.Failure.Other`) debajo de «No se pudo enviar», sin romper la lectura ni la cola; leerlo un despliegue antes solo cambiaría ese texto durante la convivencia.
- Las métricas de la cola van sin la organización ([Registros](/rules/logs)); el detalle de cada organización está en su bandeja.

## Alternativas descartadas

- **Mantener la 80:** el cliente puede recibir dos veces el mismo mensaje.
- **Pausar cada chat 6 s entre mensajes** (H12 de ArquitecturaBase): se evalúa después, al ver si la salida de acá ya ordena por chat.

## Enmiendas

**2026-12-07.** La [0076](/decisions/0076-mensajeria-y-trabajos-programados) la precisa: `OutboxMessage` sigue siendo el registro de lo que sale a una persona, y Wolverine solo despierta el despacho (punto 8).

**2026-12-08.** Todo envío del outbox lleva un vencimiento (`DiscardAfterUtc`), contado desde que puede salir: los códigos, a los 10 minutos; las invitaciones y los Flows, con su propio vencimiento, y los demás canales, con los plazos que se configuran en Plataforma. Lo que vence antes de salir queda «No se pudo enviar» con `Outbox.Delivery.Expired`, sin reintento.

**2026-12-25.** Los avisos de la baja de una cuenta van siempre sin organización, aunque la persona la pida desde una, y comparten el turno de lo que no la tiene (punto 6). Por esa columna y por la fecha del pedido, cancelar la baja encuentra el aviso que la anunció y no toca lo demás: la invitación de una organización, un código o un aviso de «Recuperar mi cuenta» siguen en la cola. En el despacho la columna sigue sirviendo solo para ordenar. El número y el remitente no cambian: los avisos de una cuenta salen por los de Plataforma.

# N3 · Correo y resumen (spec)

**Estado:** pendiente · rehecha el 26/12/2026 contra `34a43b6ec` · [plan](plan.md) · [spec del área](../../spec.md)

Son dos entregas. **A · Cómo lo recibo:** preferencias, un correo por día y «¿por qué no me llegó?». **B · Qué salió:** entregas, revisión, exportación y remitentes.

## Qué leer

1. **Antes:** [N1](../n01-bandeja/spec.md) y [N2](../n02-escalamientos/spec.md): son lo que se manda, y cómo se agenda.
2. **Código:** `OutboxMessage` y `OutboxDispatchService` (prioridad y vencimiento), `EmailChannelSender` con `IEmailDispatchPolicy` (el control al salir) e `IOutboxDeliveryObserver` (lo que pasa después), `PlatformTenantNotifier` y `LoginMethod` (a qué correo se le puede escribir), `MessageQuotaGuard`, `DisplayFormatter`, `FormSubmissionDatasetSource` para exportar y el cambio de acceso que ya existe (`AccessSwitchPolicy`).
3. **Fichas:** [emails](../../../../rules/emails.md), [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md), [idempotencia](../../../../rules/idempotencia.md), [cuotas](../../../../rules/cuotas.md) y [0063](../../../../decisions/0063-topes-de-correo-de-la-plataforma.md), [archivos](../../../../rules/archivos.md) y [permisos](../../../../rules/permisos.md).
4. **Decisiones:** NOT-012, 024, 028, 043, 044, 047 y 053, y D5, en [decisiones](../../spec-parte-decisiones.md).

## Qué se construye

### A · Cómo lo recibo

- **Preferencias, gratis.** Si las novedades van a la campana o solo al historial. Los pendientes siguen siempre. Personal y Empresa por separado.
- **Por correo, con Automatizaciones prendido.** Apagado, en el momento o un resumen por día a una hora. Con silencio, que puede cruzar la medianoche, y pausa hasta una fecha.
- **El resumen** junta lo de esa organización. Sin nada, no sale. Lo que se resolvió o ya no puede ver no va.
- **A qué correo.** A uno verificado de esa persona **que no sea de otra organización:** ni lo administra ni nació de su invitación. El de Bosque no recibe lo de Delta: si Lucía se va de Bosque, ese buzón pasa a otro. Se muestra cuál es, tapado, y se mira de nuevo al mandar. Si no queda ninguno, es «sin correo verificado». El control que hoy usan los avisos a los Dueños mira solo lo primero: los dos pasan a una pieza común.
- **Sin adjuntos ni respuestas.** Tipo, número y enlace. Nunca el motivo ni datos de clientes.
- **Al tocar el enlace** desde otra organización, primero pide cambiar de acceso, sin mostrar de qué se trata. Vencido, ajeno o inexistente se ven igual.
- **«¿Por qué no me llegó?»** contesta sobre lo propio: apagado, en silencio, en pausa, sin correo verificado, se llegó al tope del día, venció o todavía no se sabe. También sobre un aviso por demora: entró antes de que lo pidiera, o alguien la decidió antes.
- **Si estuvo caído varios días,** sale como mucho un resumen al volver.

**Se vuelve a mirar al salir, y no solo al armarlo.** Un correo encolado ya está escrito y cifrado: al salir se lo puede frenar entero, no sacarle una línea. El control mira cuenta activa, miembro activo, período, módulo, correo de destino y cada aviso, también en un reintento. Si algo cambió, ese correo no sale y se arma otro, **una sola vez por día.** Si vuelve a cambiar, ese día no hay resumen y lo de hoy va en el de mañana.

**Hay un tope de resúmenes por día,** de toda la instalación y por organización. La cuenta de correo es una sola: sin tope, los resúmenes de las 8 agotan el día y nadie recibe su código de ingreso. Ponerlos después en la cola no lo evita. Al llegar, el resumen pasa al día siguiente y el diagnóstico lo dice. Vale también para los avisos en el momento.

### B · Qué salió

- **Solo lo de las reglas de la organización.** Quien tiene `automations.read` y el permiso del área ve cada envío con su resultado y el destino tapado. Aceptado no es leído.
- **Cuatro resultados y ninguno más:** Salió, Falló, Dudoso y **Quedó en la campana.** El último es igual para quien tiene el correo apagado, en silencio, en pausa, en resumen o sin verificar: no dice cuál, ni hasta qué hora. Eso lo eligió cada persona. «Leído» se muestra solo en la campana, como se aprobó: es de lo que mandó la organización.
- **Lo propio de cada uno no figura,** ni contado: ni sus recordatorios, ni sus reglas, ni su resumen. En una organización de dos personas, un número ya dice quién.
- **Hace falta poder ver la solicitud.** Sin el permiso del área, ese envío tampoco suma en los totales ni va en la descarga.
- **Un envío dudoso no se repite solo.** Una persona lo revisa y deja el motivo. Reintentar se ofrece únicamente si fue rechazado con certeza.
- **Tres reglas, un correo** (D5): las causas se guardan aparte de lo que sale.
- **Exportar** pide su permiso y el del área, arma el archivo fuera del pedido y vuelve a mirar los permisos al pedirlo, al armarlo y al bajarlo. Si se perdió una parte, hay que pedir otro.
- **Remitentes de servicio,** en Plataforma: separados de los códigos de ingreso y de las invitaciones, que siempre tienen lugar.
- **El aviso de credencial por vencer** pasa acá cuando el trabajo 10 lo suelte, sin mandarlo dos veces.

## Pantallas

Todas aprobadas, con tres ajustes que están en [diseño](../../diseno.md#qué-sirve-y-qué-se-ajusta): los cuatro resultados, las fechas completas y sin el contador de correos propios.

| Tablero | Entrega |
|---|---|
| `V3B-Preferencias` · `V3B-Resumen` · `V3B-Abrir` · `V3B-Diagnostico` | A |
| `LC3-V3B-Entregas` · `V3B-Entregas` · `V3B-Revision` | B |
| `LC3-V3B-Remitentes` · `V3B-Remitentes` | B, en Plataforma |
| `NA-Entrega` · `NA-Campana` | B: causas juntas y evidencia |

## Contrato

**A**

| Ruta | Entra | Sale |
|---|---|---|
| `GET` y `PUT /api/me/notifications/preferences` y `/api/organization/me/notifications/preferences` | `showNewsInBell` y `version` | lo mismo |
| `GET` y `PUT /api/organization/automations/me/digest` | modo, hora, zona, silencio, pausa y `version` | lo mismo, y el correo al que va, tapado, o que no hay ninguno |
| `GET /api/organization/automations/me/diagnosis/{id}` | un aviso propio | una causa de la lista de arriba |
| `GET /api/notifications/links/{ref}` | — | adónde lleva, o 404 |

**El enlace del correo** lleva la pista de su organización, solo para ofrecer el cambio. Una referencia nunca elige la organización: `links/{ref}` se consulta recién adentro, y compara cuenta, período y permiso.

**B.** Todas piden además el permiso del área.

| Ruta | Permiso | Sale |
|---|---|---|
| `GET …/automations/deliveries` por cursor y `/{id}` | `automations.read` | regla, solicitud, canal, destino tapado, uno de los cuatro resultados, cuándo salió y cada intento |
| `POST …/deliveries/{id}/review` y `/retry`, con motivo y `version`; `retry`, con `Idempotency-Key` | `automations.manage` | el envío |
| `POST`, `GET` y `GET …/file` de `delivery-exports` | `automations.export` | estado, filtros y hasta cuándo se puede bajar. El archivo, sin direcciones, contenido ni enlaces privados |
| en Plataforma, `GET`, `PUT` y `POST …/test` de `/api/platform/notifications/operational-senders`; `test`, con `Idempotency-Key` | `platform.notifications.read` y `.manage`, con segundo factor | remitente, límites y si el dominio está verificado. Nunca una clave |

**Errores:** `Notifications.Preference.Stale` y `Notifications.Export.NotReady` (409), `Notifications.Delivery.Uncertain` (409: no se reenvía), `Notifications.Delivery.NotApplicable` (409) y `Notifications.Digest.InvalidWindow` (422).

## Datos

Operativas, con `ITenantOwned`, filtro, RLS, inventario y cruces, salvo la última. Las que crecen llevan `IGrowsWithoutBound`.

| Tabla | Qué guarda | Clave |
|---|---|---|
| `NoticePreferences` (A) | por período, si las novedades van a la campana | período |
| `AutomationDigests` (A) | modo, hora, zona, silencio, pausa y próxima salida | período |
| `DigestWindows` (A) | cada día civil: pendiente, salió, vacío, a rehacer o sin lugar, y cuántas veces se armó | suscripción y día: es lo que evita el segundo resumen. Se arma dos veces como mucho |
| `AutomationDeliveries` y `DeliveryAttempts` (B) | lo que debía salir por una regla de la organización, qué salió y cada intento | una por efecto |
| `DeliveryExports` (B) | filtros, corte y archivo en `StoredFiles` | por período |
| `OperationalSenderProfiles` (B) | remitente y límites. **Central,** de Plataforma | uno activo por uso |

Nada propio es auditable ni entra en `AutomationDeliveries`.

**Una sola base alcanza.** El envío y su fila en la cola de salida se guardan en la misma transacción, con una clave única por efecto. No se crea `DeliveryAcceptances`: el comprobante entre dos bases es de H07 y llega cuando haya dos.

**El control al salir.** Hoy `EmailChannelSender` lo corre sin organización, y ahí no se ve nada de una: rechazaría todos. Suma que una política pueda pedir correr **en la organización de su mensaje.** Contesta sí o no, y nada más. Quien anota que hay que rehacerlo es el `IOutboxDeliveryObserver` del módulo, que corre después, en su organización. El correo vence con la vigencia de avisos que ya fija Plataforma.

**Quién despierta.** Su propio turno, `automations.run-digests`, con las mismas reglas que los de [N2](../n02-escalamientos/spec.md#datos): nunca a más de un día, y se repone al arrancar. No se suma al de las demoras: durante un despliegue lo podría tomar una copia que no conoce los resúmenes. Las salidas de una misma hora se reparten en unos minutos para no ir todas en punto.

**El tope** va en la configuración de la instalación, `Email:Quotas`, como los de códigos e invitaciones: depende de la cuenta de correo. Empieza en 20 por día en total y 10 por organización, mientras la cuenta sea compartida.

**Datos personales.** El correo se lee de `LoginMethods` al mandar y no se copia. Preferencias, resumen, ventanas y exportaciones se borran con el período. **Limpieza:** ventanas, entregas, intentos y exportaciones, en `automations.cleanup`, sin borrar lo dudoso. **Dos versiones:** la copia vieja no manda resúmenes. **Volumen:** un correo por persona y día; una página de avisos por resumen.

## Pasos

Están en el [plan](plan.md#back).

## Acciones del asistente

La [matriz completa](../../spec-parte-canales.md#matriz-por-operación) está en Canales.

| Clave | Confirma con | MCP externo |
|---|---|---|
| `my_notice_settings@1` | es una lectura: cómo lo recibo, a qué hora y a qué correo, tapado, con `id` y `version` | no |
| `my_delivery_diagnosis@1` | es una lectura | no |
| `noticepreferences.edit@1`, `noticedigest.edit@1` | botón: es propio | no |
| `org_notice_deliveries@1` y el reporte `notice_deliveries@1` | es una lectura, solo de reglas de la organización y con el permiso del área | sí, sin direcciones |
| Revisar, reintentar, exportar y remitentes | pantalla | no: decide una persona |

## Aceptación de contrato

### AV-03A · Un efecto, un correo

**Cambio.** Modificado

**Prueba.** Cortar justo después de que el proveedor acepta. Repetir el turno desde otra copia y presentar el mismo efecto con otro contenido. Tocar dos veces «Reintentar» y «Probar».

**Resultado exigido.** No sale otro correo. El contenido distinto se rechaza. Si no se sabe, queda dudoso y no se ofrece reintentar.

### AV-03B · Exportar no abre de más

**Cambio.** Modificado

**Prueba.** Pedir un rango, repetir el pedido, perder el permiso sobre un formulario antes de bajar, y probar con otra cuenta y ya vencido.

**Resultado exigido.** Un archivo por pedido. Con un permiso menos no baja, y hay que pedir otro. El vencido se libera.

### AV-03C · Tres causas, un aviso

**Cambio.** Modificado

**Prueba.** Hacer coincidir tres reglas sobre S-094. Resolver una causa con el correo ya en la cola.

**Resultado exigido.** Ese correo no sale. Sale uno con las dos causas que quedan. Sin ninguna, no sale.

### AV-03D · El resumen, a su hora

**Cambio.** Agregado

**Prueba.** Silencio que cruza la medianoche, cambio de horario, cambio de zona a mitad del día, un único aviso que deja de ser visible, tres días de caída y treinta personas a las 8 con lugar para veinte.

**Resultado exigido.** Uno por día como mucho y ninguno vacío. Al volver, uno solo. Los diez que no entraron van al día siguiente y lo dice su diagnóstico. Un código de ingreso pedido a las 8 sale igual.

### AV-03E · Abrir desde el correo

**Cambio.** Agregado

**Prueba.** Con la sesión en Bosque, tocar un enlace de Delta. Cancelar, repetir y cambiar. Probar sin sesión, vencido y después de irse y volver a Delta.

**Resultado exigido.** Antes de cambiar no se ve el asunto, ni si el enlace venció. Cancelar deja todo como estaba. El de antes de irse no abre.

### AV-03F · No sale a quien no debe

**Cambio.** Agregado

**Prueba.** Con el resumen ya en la cola: suspender la cuenta, quitar a la persona, sacarle el rol de un solo aviso, apagar el módulo y cambiarle el correo. Que el único correo de Lucía sea uno que administra Bosque y, aparte, uno que nació de la invitación de Bosque. Mirar Entregas, su descarga y el reporte con quien administra y con una credencial, mientras Martín tiene silencio puesto.

**Resultado exigido.** En ninguno sale lo que ya no corresponde, y con un solo aviso menos sale otro, una vez. Lo de Delta no va a ninguno de los dos correos de Bosque. En Entregas no aparece el resumen de Martín, y lo que le mandó una regla dice «Quedó en la campana», igual que a quien lo tiene apagado.

## Cómo se cierra

Lucía recibe un solo correo por día, abre lo que quiere y puede preguntar por qué algo no le llegó. Noelia ve qué salió por las reglas de la organización y revisa lo dudoso sin que se repita. Los códigos de ingreso salen igual con la cola llena. El recorrido está en el [plan](plan.md#verificación).

## Qué verificar al arrancar

| Qué | Qué asume esta spec |
|---|---|
| Cuenta de correo | sigue compartida, con 80 por día para códigos e invitaciones. Programar no espera nada. **Prenderlo con gente de verdad espera la cuenta propia,** que ya estaba prevista para producción |
| Trabajo 10 | sigue mandando el aviso de credenciales hasta que B lo tome |
| Marca | logo y remitente de los correos |

## Decisiones tomadas

- Preferencias va en el núcleo: se usa sin módulo.
- El historial de bajas de cuenta entra como un origen más cuando termine el trabajo 2.
- «¿Le llegó a Martín?» no se contesta con nombre. Quien puede ver Entregas recibe el enlace: ahí está qué salió por cada regla.

## Fuera de esta etapa

WhatsApp ([N7](../n07-whatsapp/spec.md)), otros canales ([N11](../n11-canales/spec.md)) y correos a clientes ([N6](../n06-clientes/spec.md)).

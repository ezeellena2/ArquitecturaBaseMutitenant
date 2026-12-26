# N3 · Correo y resumen (spec)

**Estado:** pendiente · rehecha el 26/12/2026 contra `34a43b6ec` · [plan](plan.md) · [spec del área](../../spec.md)

Son dos entregas. **A · Cómo lo recibo:** preferencias, un correo por día y «¿por qué no me llegó?». **B · Qué salió:** entregas, revisión, exportación y remitentes.

## Qué leer

1. **Antes:** [N1](../n01-bandeja/spec.md) y [N2](../n02-escalamientos/spec.md): son lo que se manda, y el despertador.
2. **Código:** `OutboxMessage` y `OutboxDispatchService` (prioridad y vencimiento), `EmailChannelSender` con `IEmailDispatchPolicy` (el control al salir), `PlatformTenantNotifier` (a qué correo se le puede escribir), `AccountNoticeIssuer`, `DisplayFormatter`, `FormSubmissionDatasetSource` para exportar y el cambio de acceso que ya existe (`AccessSwitchPolicy`).
3. **Fichas:** [emails](../../../../rules/emails.md), [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md), [idempotencia](../../../../rules/idempotencia.md), [cuotas](../../../../rules/cuotas.md), [archivos](../../../../rules/archivos.md) y [permisos](../../../../rules/permisos.md).
4. **Decisiones:** NOT-012, 024, 028, 043, 044, 047 y 053, y D5, en [decisiones](../../spec-parte-decisiones.md).

## Qué se construye

### A · Cómo lo recibo

- **Preferencias, gratis.** Si las novedades van a la campana o solo al historial. Los pendientes siguen siempre. Personal y Empresa por separado.
- **Por correo, con Automatizaciones prendido.** Apagado, en el momento o un resumen por día a una hora. Con silencio, que puede cruzar la medianoche, y pausa hasta una fecha.
- **El resumen** junta lo de esa organización. Sin nada, no sale. Lo que se resolvió o ya no puede ver no va.
- **A qué correo.** A uno verificado de esa persona **que no administre otra organización.** El de Bosque no recibe lo de Delta: si Lucía se va de Bosque, ese buzón pasa a otro. Se muestra cuál es, tapado, y se mira de nuevo al mandar. Si no queda ninguno, es «sin correo verificado». Es el control que ya usan los avisos a los Dueños.
- **Sin adjuntos ni respuestas.** Tipo, número y enlace. Nunca el motivo ni datos de clientes.
- **Al tocar el enlace** desde otra organización, primero pide cambiar de acceso, sin mostrar de qué se trata. Vencido, ajeno o inexistente se ven igual.
- **«¿Por qué no me llegó?»** contesta sobre lo propio: apagado, en silencio, en pausa, sin correo verificado, venció o todavía no se sabe. También sobre un aviso por demora: entró antes de que lo pidiera, o alguien la decidió antes.
- **Si estuvo caído varios días,** sale como mucho un resumen al volver.

**Se vuelve a mirar al salir, y no solo al armarlo.** Un correo encolado ya está escrito y cifrado: al salir se lo puede frenar entero, no sacarle una línea. Por eso el resumen se arma cuando le toca y sale con su control propio: cuenta activa, miembro activo, período, módulo, correo de destino y cada aviso. Si algo cambió, ese correo se cancela y se arma otro. Vale también para un reintento.

### B · Qué salió

- **Solo lo de las reglas de la organización.** Quien tiene `automations.read` ve cada envío con su resultado y el destino tapado. Aceptado no es leído.
- **Lo propio de cada uno no figura:** ni sus recordatorios, ni sus reglas, ni su resumen. Se puede decir cuántos correos propios salieron o fallaron, nunca de quién, sobre qué ni por qué preferencia. Si alguien no recibió algo, quien administra ve una causa del sistema («el proveedor lo rechazó»), no que tenía silencio.
- **Hace falta poder ver la solicitud.** Sin el permiso del área, ese envío tampoco suma en los totales ni va en la descarga.
- **Un envío dudoso no se repite solo.** Una persona lo revisa y deja el motivo. Reintentar se ofrece únicamente si fue rechazado con certeza.
- **Tres reglas, un correo** (D5): las causas se guardan aparte de lo que sale.
- **Exportar** pide su permiso, arma el archivo fuera del pedido y vuelve a mirar los permisos al pedirlo, al armarlo y al bajarlo. Si se perdió una parte, hay que pedir otro.
- **Remitentes de servicio,** en Plataforma: separados de los códigos de ingreso y de las invitaciones, que siempre tienen lugar.
- **El aviso de credencial por vencer** pasa acá cuando el trabajo 10 lo suelte, sin mandarlo dos veces.

## Pantallas

Todas aprobadas.

| Tablero | Entrega |
|---|---|
| `V3B-Preferencias` · `V3B-Resumen` · `V3B-Abrir` · `V3B-Diagnostico` | A |
| `LC3-V3B-Entregas` · `V3B-Entregas` · `V3B-Revision` | B |
| `LC3-V3B-Remitentes` · `V3B-Remitentes` | B, en Plataforma |
| `NA-Entrega` · `NA-Campana` | B: causas juntas y evidencia |

## Contrato

**A.** En el núcleo: `GET` y `PUT /api/me/notifications/preferences` y `/api/organization/me/notifications/preferences`, con `showNewsInBell` y `version`; `GET /api/notifications/links/{ref}`, que dice adónde lleva. En el módulo: `GET` y `PUT /api/organization/automations/me/digest`, con modo, hora, zona, silencio, pausa y `version`, y el correo al que va, tapado; `GET /api/organization/automations/me/diagnosis/{id}`.

**El enlace del correo** lleva la pista de su organización, solo para ofrecer el cambio. Una referencia nunca elige la organización: `links/{ref}` se consulta recién adentro, y compara cuenta, período y permiso.

**B.** `GET …/automations/deliveries` por cursor y `/{id}` (`automations.read` y el permiso del área); `POST …/deliveries/{id}/review` y `/retry`, con motivo y `version` (`automations.manage`); `POST`, `GET` y `GET …/file` de `delivery-exports` (`automations.export`); en Plataforma, `GET`, `PUT` y `POST …/test` de `/api/platform/notifications/operational-senders` (`platform.notifications.read` y `.manage`, con segundo factor).

**Errores:** `Notifications.Preference.Stale` y `Notifications.Export.NotReady` (409), `Notifications.Delivery.Uncertain` (409: no se reenvía), `Notifications.Delivery.NotApplicable` (409) y `Notifications.Digest.InvalidWindow` (422).

## Datos

Operativas, con `ITenantOwned`, filtro, RLS, inventario, cruces y retención, salvo la última.

| Tabla | Qué guarda | Clave |
|---|---|---|
| `NoticePreferences` (A) | por período, si las novedades van a la campana | período |
| `AutomationDigests` (A) | modo, hora, zona, silencio, pausa y próxima salida | período |
| `DigestWindows` (A) | cada día civil ya resuelto, y cómo terminó | suscripción y día: es lo que evita el segundo resumen |
| `AutomationDeliveries` y `DeliveryAttempts` (B) | lo que debía salir por una regla de la organización, qué salió y cada intento | una por efecto |
| `DeliveryExports` (B) | filtros, corte y archivo en `StoredFiles` | por período |
| `OperationalSenderProfiles` (B) | remitente y límites. **Central,** de Plataforma | uno activo por uso |

Nada propio es auditable ni entra en `AutomationDeliveries`.

**Una sola base alcanza.** El envío y su fila en la cola de salida se guardan en la misma transacción, con una clave única por efecto. No se crea `DeliveryAcceptances`: el comprobante entre dos bases es de H07 y llega cuando haya dos.

**Quién despierta.** El despertador de [N2](../n02-escalamientos/spec.md#datos): los resúmenes se suman como otro `INoticeDueSource`, con su próxima salida. No hay un trabajo que busque resúmenes vencidos cada tanto. Las salidas de una misma hora se reparten en unos minutos para no ir todas en punto.

**Datos personales.** El correo se lee de `LoginMethods` al mandar y no se copia. Preferencias, resumen, ventanas y exportaciones se borran con el período. **Dos versiones:** la copia vieja no manda resúmenes. **Volumen:** un correo por persona y día; una página de avisos por resumen.

## Pasos

Están en el [plan](plan.md#back).

## Acciones del asistente

| Clave | Confirma con | MCP externo |
|---|---|---|
| `my_delivery_diagnosis@1` | es una lectura | no |
| `noticepreferences.edit@1`, `noticedigest.edit@1` | botón: es propio | no |
| `org_notice_deliveries@1` y el reporte `notice_deliveries@1` | es una lectura, solo de reglas de la organización y con el permiso del área | sí, sin direcciones |
| Revisar, reintentar, exportar y remitentes | pantalla | no: decide una persona |

## Aceptación de contrato

### AV-03A · Un efecto, un correo

**Cambio.** Modificado

**Prueba.** Cortar justo después de que el proveedor acepta. Repetir el turno desde otra copia y presentar el mismo efecto con otro contenido.

**Resultado exigido.** No sale otro correo. El contenido distinto se rechaza. Si no se sabe, queda dudoso y no se ofrece reintentar.

### AV-03B · Exportar no abre de más

**Cambio.** Modificado

**Prueba.** Pedir un rango, repetir el pedido, perder el permiso sobre un formulario antes de bajar, y probar con otra cuenta y ya vencido.

**Resultado exigido.** Un archivo por pedido. Con un permiso menos no baja, y hay que pedir otro. El vencido se libera.

### AV-03C · Tres causas, un aviso

**Cambio.** Modificado

**Prueba.** Hacer coincidir tres reglas sobre S-082. Resolver una causa con el correo ya en la cola.

**Resultado exigido.** Ese correo no sale. Sale uno con las dos causas que quedan. Sin ninguna, no sale.

### AV-03D · El resumen, a su hora

**Cambio.** Agregado

**Prueba.** Silencio que cruza la medianoche, cambio de horario, cambio de zona a mitad del día, un único aviso que deja de ser visible y tres días de caída.

**Resultado exigido.** Uno por día como mucho y ninguno vacío. Al volver, uno solo.

### AV-03E · Abrir desde el correo

**Cambio.** Agregado

**Prueba.** Con la sesión en Bosque, tocar un enlace de Delta. Cancelar, repetir y cambiar. Probar sin sesión, vencido y después de irse y volver a Delta.

**Resultado exigido.** Antes de cambiar no se ve el asunto, ni si el enlace venció. Cancelar deja todo como estaba. El de antes de irse no abre.

### AV-03F · No sale a quien no debe

**Cambio.** Agregado

**Prueba.** Con el resumen ya en la cola: suspender la cuenta, quitar a la persona, sacarle el rol de un solo aviso, apagar el módulo y cambiarle el correo. Que el correo principal de Lucía sea uno que administra Bosque. Mirar Entregas y el reporte con quien administra y con una credencial, mientras Martín tiene silencio puesto.

**Resultado exigido.** En ninguno sale lo que ya no corresponde. Lo de Delta nunca va al correo que administra Bosque. En Entregas no aparece el resumen de Martín ni que tenía silencio.

## Cómo se cierra

Lucía recibe un solo correo por día, abre lo que quiere y puede preguntar por qué algo no le llegó. Noelia ve qué salió por las reglas de la organización y revisa lo dudoso sin que se repita. Los códigos de ingreso salen igual con la cola llena. El recorrido está en el [plan](plan.md#verificación).

## Qué verificar al arrancar

| Qué | Qué asume esta spec |
|---|---|
| Cupo de correo | hay lugar para resúmenes sin tocar los códigos de ingreso |
| Trabajo 10 | sigue mandando el aviso de credenciales hasta que B lo tome |
| Marca | logo y remitente de los correos |

## Decisiones tomadas

- Preferencias va en el núcleo: se usa sin módulo.
- El historial de bajas de cuenta entra como un origen más cuando termine el trabajo 2.
- «¿Le llegó a Martín?» no se contesta con nombre. Quien puede ver Entregas recibe el enlace: ahí está qué salió por cada regla.

## Fuera de esta etapa

WhatsApp ([N7](../n07-whatsapp/spec.md)), otros canales ([N11](../n11-canales/spec.md)) y correos a clientes ([N6](../n06-clientes/spec.md)).

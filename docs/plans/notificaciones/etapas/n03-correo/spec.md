# N3 · Correo y resumen (spec)

**Estado:** pendiente · rehecha el 26/12/2026 contra `34a43b6ec` · [plan](plan.md) · [spec del área](../../spec.md)

Son dos entregas. **A · Cómo lo recibo:** preferencias, un correo por día y «¿por qué no me llegó?». **B · Qué salió:** entregas, revisión, exportación y remitentes.

## Qué leer

1. **Antes:** [N1](../n01-bandeja/spec.md) y [N2](../n02-escalamientos/spec.md): son lo que se manda.
2. **Código:** `OutboxMessage` y `OutboxDispatchService` (prioridad y vencimiento), `AccountNoticeIssuer`, `DisplayFormatter`, `FormSubmissionDatasetSource` para exportar y el cambio de acceso que ya existe (`AccessSwitchPolicy`).
3. **Fichas:** [emails](../../../../rules/emails.md), [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md), [idempotencia](../../../../rules/idempotencia.md), [cuotas](../../../../rules/cuotas.md) y [archivos](../../../../rules/archivos.md).
4. **Decisiones:** NOT-012, 024, 028, 043, 044, 047 y 053, y D5, en [decisiones](../../spec-parte-decisiones.md).

## Qué se construye

### A · Cómo lo recibo

- **Preferencias, gratis.** Si las novedades van a la campana o solo al historial. Los pendientes siguen siempre. Personal y Empresa por separado.
- **Por correo, con Automatizaciones prendido.** Apagado, en el momento o un resumen por día a una hora. Con silencio, que puede cruzar la medianoche, y pausa hasta una fecha.
- **El resumen** junta lo de esa organización. Sin nada, no sale. Al armarlo y al mandarlo se vuelve a mirar qué puede ver esa persona: lo que se resolvió o ya no puede ver no va.
- **Va solo al correo verificado** de quien es miembro. Sin adjuntos ni respuestas, con el tipo, el número y el enlace. Nunca el motivo ni datos de clientes.
- **Al tocar el enlace** desde otra organización, primero pide cambiar de acceso, sin mostrar de qué se trata. Vencido, ajeno o inexistente se ven igual.
- **«¿Por qué no me llegó?»** contesta sobre lo propio: apagado, en silencio, en pausa, sin correo verificado, venció o todavía no se sabe.
- **Si estuvo caído varios días,** sale como mucho un resumen al volver.

### B · Qué salió

- Quien tiene `automations.read` ve cada envío con su resultado, sin direcciones. Aceptado no es leído.
- **Un envío dudoso no se repite solo.** Una persona lo revisa y deja el motivo. Reintentar se ofrece únicamente si fue rechazado con certeza.
- **Tres reglas, un correo** (D5): las causas se guardan aparte de lo que sale.
- **Exportar** pide su permiso, arma el archivo fuera del pedido y lo vuelve a mirar al bajarlo.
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

**A.** En el núcleo: `GET` y `PUT /api/me/notifications/preferences` y `/api/organization/me/notifications/preferences`, con `showNewsInBell` y `version`; `GET /api/notifications/links/{ref}`, que dice a qué acceso pertenece y, ya en él, adónde lleva. En el módulo: `GET` y `PUT /api/organization/automations/me/digest`, con modo, hora, zona, silencio, pausa y `version`; `GET /api/organization/automations/me/diagnosis/{id}`.

**B.** `GET …/automations/deliveries` por cursor y `/{id}` (`automations.read`); `POST …/deliveries/{id}/review` y `/retry`, con motivo y `version` (`automations.manage`); `POST`, `GET` y `GET …/file` de `delivery-exports` (`automations.export`); en Plataforma, `GET`, `PUT` y `POST …/test` de `/api/platform/notifications/operational-senders` (`platform.notifications.read` y `.manage`, con segundo factor).

**Errores:** `Notifications.Preference.Stale` y `Notifications.Export.NotReady` (409), `Notifications.Delivery.Uncertain` (409: no se reenvía), `Notifications.Delivery.NotApplicable` (409) y `Notifications.Digest.InvalidWindow` (422).

## Datos

Operativas, con `ITenantOwned`, filtro, RLS, inventario y retención, salvo la última.

| Tabla | Qué guarda | Clave |
|---|---|---|
| `NoticePreferences` (A) | por período, si las novedades van a la campana | período |
| `AutomationDigests` (A) | modo, hora, zona, silencio, pausa y próxima salida | período |
| `DigestWindows` (A) | cada día civil ya resuelto | suscripción y día: es lo que evita el segundo resumen |
| `AutomationDeliveries` y `DeliveryAttempts` (B) | qué se debía mandar, qué salió y cada intento | una por efecto |
| `DeliveryExports` (B) | filtros, corte y archivo en `StoredFiles` | por período |
| `OperationalSenderProfiles` (B) | remitente y límites. **Central,** de Plataforma | uno activo por uso |

**Una sola base alcanza.** El envío y su fila en la cola de salida se guardan en la misma transacción, con una clave única por efecto. No se crea `DeliveryAcceptances`: el comprobante entre dos bases es de H07 y llega cuando haya dos.

**Quién despierta.** El resumen es de calendario: un `IScheduledJob` cada quince minutos busca solo organizaciones con una salida vencida. Se reparten dentro de la ventana para no salir todos en punto.

**Datos personales.** El correo se lee de `LoginMethods` al mandar y no se copia. Se borra con el período. **Dos versiones:** la copia vieja no manda resúmenes. **Volumen:** un correo por persona y día; una página de avisos por resumen.

## Pasos

Están en el [plan](plan.md#back).

## Acciones del asistente

| Clave | Confirma con | MCP externo |
|---|---|---|
| `my_delivery_diagnosis@1` | es una lectura | no |
| `noticepreferences.edit@1`, `noticedigest.edit@1` | botón: es propio | no |
| `org_notice_deliveries@1` y el reporte `notice_deliveries@1` | es una lectura | sí, sin direcciones |
| Revisar, reintentar, exportar y remitentes | pantalla | no: decide una persona |

## Aceptación de contrato

### AV-03A · Un efecto, un correo

**Cambio.** Modificado

**Prueba.** Cortar justo después de que el proveedor acepta. Repetir el turno desde otra copia y presentar el mismo efecto con otro contenido.

**Resultado exigido.** No sale otro correo. El contenido distinto se rechaza. Si no se sabe, queda dudoso y no se ofrece reintentar.

### AV-03B · Exportar no abre de más

**Cambio.** Modificado

**Prueba.** Pedir un rango, repetir el pedido, perder el permiso antes de bajar, y probar con otra cuenta y ya vencido.

**Resultado exigido.** Un archivo por pedido. Sin permiso no baja, y el vencido se libera.

### AV-03C · Tres causas, un aviso

**Cambio.** Modificado

**Prueba.** Hacer coincidir tres reglas sobre S-082. Resolver una causa antes de mandar.

**Resultado exigido.** Un correo con las dos causas que quedan. Sin ninguna, no sale.

### AV-03D · El resumen, a su hora

**Cambio.** Agregado

**Prueba.** Silencio que cruza la medianoche, cambio de horario, cambio de zona a mitad del día, un único aviso que deja de ser visible y tres días de caída.

**Resultado exigido.** Uno por día como mucho y ninguno vacío. Al volver, uno solo.

### AV-03E · Abrir desde el correo

**Cambio.** Agregado

**Prueba.** Con la sesión en Bosque, tocar un enlace de Delta. Cancelar, repetir y cambiar. Probar sin sesión, vencido y después de irse y volver a Delta.

**Resultado exigido.** Antes de cambiar no se ve el asunto. Cancelar deja todo como estaba. El de antes de irse no abre.

## Cómo se cierra

Lucía recibe un solo correo por día, abre lo que quiere y puede preguntar por qué algo no le llegó. Noelia ve qué salió y revisa lo dudoso sin que se repita. Los códigos de ingreso salen igual con la cola llena. El recorrido está en el [plan](plan.md#verificación).

## Qué verificar al arrancar

| Qué | Qué asume esta spec |
|---|---|
| Cupo de correo | hay lugar para resúmenes sin tocar los códigos de ingreso |
| Trabajo 10 | sigue mandando el aviso de credenciales hasta que B lo tome |
| Marca | logo y remitente de los correos |

## Decisiones tomadas

- Preferencias va en el núcleo: se usa sin módulo.
- El historial de bajas de cuenta entra como un origen más cuando termine el trabajo 2.

## Fuera de esta etapa

WhatsApp ([N7](../n07-whatsapp/spec.md)), otros canales ([N11](../n11-canales/spec.md)) y correos a clientes ([N6](../n06-clientes/spec.md)).

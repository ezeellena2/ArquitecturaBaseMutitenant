# Trabajos de Plataforma · Casos de una organización e intervenciones

**Estado:** en curso · Parte de la [spec](spec.md): entregas 3 y 4, con el código hecho el 02/01/2027 ([cómo quedó](plan.md#estado-de-las-tareas)). Reúne lo vigente de la spec de colas del 20/12/2026. Se vuelve a contrastar con el código al arrancar cada una.

Ezequiel aprobó el 20/12 el alcance: ver Difusiones, Presupuesto de IA y Archivos con el detalle de **una sola organización por vez**, y después revisar, conciliar y recuperar archivos. Pausar y reanudar una cola no está decidido y queda afuera.

## Ver un caso (entrega 3)

El operador ve «Difusiones · Demorada» en la vista general, elige una organización y un motivo, y llega al caso.

1. **Elige la organización y el motivo.** La lista es la de siempre, `GET /api/platform/tenants/paged`, con su permiso: sin «Ver organizaciones», la pantalla dice que hace falta. El motivo es de una lista: seguimiento de una incidencia, pedido de la organización o control. Un espacio personal no se puede elegir.
2. **El servidor autoriza, deja el evento y recién ahí entra,** todo con `PlatformActionGuard.EnterBusinessAsync` y el permiso `platform.jobs.inspect`. Nunca con una transacción abierta.
3. **Ve la lista de casos de esa organización,** de los últimos 30 días, agrupada por función, con las mismas palabras de la vista general.
4. **Abre un caso** y ve qué pasó en orden, qué se sabe, qué falta saber y qué conviene hacer.
5. **Vuelve** sin perder el filtro ni la posición. Cambiar de organización pide otro motivo.

**«Plataforma»** es un ámbito aparte, con su propio tipo de evento, para lo que no es de ninguna organización: solo los mensajes que lo declaran (`drain-outbox`, `drain-inbound` y `notify-account-recovery`). No es un comodín para ver todo.

**Un pedido sin organización puede tener dueño.** Los turnos del Asistente, las publicaciones y los avisos del tope viajan siempre sin organización, sean de quien sean. Su dueño se lee de su propia fila. Nunca aparecen en «Plataforma», y los de un espacio personal se cuentan pero no se abren.

### Los tres casos

| Caso | Qué muestra | De dónde sale | Qué no se puede afirmar |
|---|---|---|---|
| **Difusión** | Cuándo se programó, cuántos destinatarios, cuántos aceptó Meta, cuántos llegaron según Meta, cuántos faltan y por qué se frenó | La difusión, sus destinatarios y `OutboxMessages` | Que alguien la leyó, si Meta no lo informó |
| **Aviso del tope de IA** | Si es el 80 % o el 100 %, el mes y si hay alguien que pueda recibirlo | `AssistantBudgetAlerts`, y `AssistantBudgetDeliveries` siempre por su aviso | Que lo leyeron |
| **Lote de archivos** | Cuántos se borraron, cuántos faltan y el último intento | `StoredFiles` liberados y la vista `dispatch.file_history` | Cuál falló y por qué: el lote falla entero |

- **Una referencia, no un dato.** Un envío se ve como «Envío 07» y una difusión como «D42 · programada 06:15 · 10 destinatarios»: nunca el teléfono, el nombre, la plantilla ni la etiqueta que escribió la organización. De un aviso no se muestran montos ni quién lo recibiría.
- **«Aceptado» no es «entregado».** Y un pedido que salió de la cola no prueba que se hizo.
- **Un envío usa las palabras de Difusiones:** Aceptado, Sin confirmar y Pendiente. Es la única excepción a la lista de palabras: nombra lo que contestó Meta, no cómo está el trabajo.
- **Se cuenta por destinatario,** una vez, aunque haya tenido varios intentos.
- **Con dos evidencias que no coinciden** se muestran las dos y el caso queda A revisar.
- **En qué organización falló una limpieza no está acá.** No se guarda: se busca en los registros con el número de la corrida.
- **Cómo se frena y se retoma una difusión** cambió con el trabajo 12: [quién retoma cada espera](job-12-difusiones-de-whatsapp.md#quién-retoma-cada-espera).
- **Para decidir al llegar:** si la lista de organizaciones puede poner primero las que tienen algo frenado. Con cien, abrirlas de a una deja cien eventos y no ayuda. Recomendado: sí, con su propio evento.

### Contrato

| Ruta | Devuelve |
|---|---|
| `POST /api/platform/stuck-work/scopes` | Abre una consulta: recibe organización y motivo, deja el evento y devuelve una referencia que vence a los 15 minutos |
| `GET /api/platform/stuck-work/cases` | Los casos de esa consulta, por cursor. Filtros por función y estado |
| `GET /api/platform/stuck-work/cases/{caseRef}` | El caso: estado, historia, qué hacer y sus partes por cursor |

- **La referencia va firmada,** con el operador, la organización y el evento adentro, en `X-Case-Scope`. Nunca en la dirección ni en los logs, y no se guarda. Al vencer se pide el motivo otra vez.
- **Cada lectura vuelve a entrar** por un método propio de la misma guarda: mira que el operador siga activo y con permiso, que no haya vencido y que siga siendo una organización. No deja otro evento.
- Un caso ajeno, vencido o de un módulo quitado, o apagado en esa organización, da 404. Quitar el permiso corta también la consulta abierta.
- Cada módulo aporta su lector (`IStuckWorkCaseReader`), registrado por él. El núcleo no nombra módulos. Una función sin lector muestra solo lo de la cola y lo dice.
- **Todo lector parte de una fila filtrada por la organización.** Entrar no alcanza: `AssistantBudgetAlerts` y `OutboxMessages` están en `platform`, sin RLS, y buscar por identificador traería lo de otra.
- Leer `dispatch` por organización pasa por una función que exige `app.tenant_id` igual a la organización pedida, como `messaging.can_rescue_file`.

**Pantallas:** `ARQ-Colas`, `ARQ-Operacion` y `ARQ-Salidas`, con sus pares de teléfono.

### K3 · Ejemplos de lectura para TR-09

Contrato previsto, separado de las lecturas agregadas de K1. Las tres rutas de lectura exigen `platform.jobs.inspect`, que incluye consulta. Elegir la organización usa el permiso de consulta de organizaciones. El selector conserva el orden actual. Priorizar organizaciones con problemas sigue pendiente de decisión.

Abrir con `POST scopes`, `Idempotency-Key` (UUID por apertura) y este cuerpo de prueba

```json
{ "kind": "business", "tenantId": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", "reason": "incident" }
```

Para Plataforma usar `{"kind":"platform","reason":"control"}` sin organización. Los motivos admitidos son `incident`, `organizationRequest` y `control`. Un cuerpo incompatible da 400 `Validation.Failed`. Un espacio personal o una organización inexistente da 404 antes del evento. Un operador sin permiso recibe 403. No se acepta una organización desde la URL del listado ni del detalle.

Respuesta 200 tras confirmar el evento

```json
{ "scope": "ejemplo-norte", "expiresAtUtc": "2026-12-27T12:15:00Z" }
```

Las referencias de ejemplo son ficticias. En B13 asociar la intención al evento con idempotencia durable. Una repetición autorizada recupera la misma apertura con el vencimiento original, sin duplicar el evento. No guardar la respuesta con la referencia firmada en la tabla de idempotencia. Si falla el registro, no entregar la referencia. Vencida la consulta, pedir una nueva apertura. En el navegador mantener la referencia solo en memoria y descartarla junto con los resultados al salir, perder permisos o cambiar de organización. Respuestas privadas con `Cache-Control: no-store`.

`GET cases?functionKey=whatsapp.broadcasts&state=late` con `X-Case-Scope`. Filtros opcionales. Para continuar agregar `cursor` sin cambiar los filtros. Orden por fecha descendente con desempate estable.

```json
{ "items": [{ "caseRef": "ejemplo-d42", "functionKey": "whatsapp.broadcasts", "state": "late", "label": "D42", "sinceUtc": "2026-12-27T06:15:00Z" }], "hasMore": false, "nextCursor": null }
```

`GET cases/ejemplo-d42` con el mismo encabezado. El cursor del detalle pagina solo las partes de ese caso. La historia va de lo más antiguo a lo más reciente.

```json
{ "caseRef": "ejemplo-d42", "functionKey": "whatsapp.broadcasts", "state": "late", "label": "D42", "sinceUtc": "2026-12-27T06:15:00Z",
  "history": [{ "atUtc": "2026-12-27T06:15:00Z", "text": "Se programó la difusión." }],
  "summary": { "recipients": 2, "accepted": 1, "delivered": 0, "pending": 1 },
  "nextStep": "Revisá los envíos pendientes en Difusiones.",
  "parts": { "items": [{ "label": "Envío 01", "status": "accepted" }, { "label": "Envío 02", "status": "pending" }], "hasMore": false, "nextCursor": null } }
```

El estado del envío puede ser `accepted`, `unconfirmed`, `pending` o `failed`. Cada caso suma `functionName`, `followUp` (versión, si está tomado, si es propio y el resultado conciliado) y `actions`. Sin lector propio, `summary` es nulo. El total de entregados es independiente de la aceptación. Para `files`, el resumen tiene `deleted`, `pending` y `lastAttemptAtUtc`. Para `assistant.budget`, `thresholdPercent`, `month` y `hasRecipient`. Cuando no hay desglose, `parts` devuelve una página vacía. No inferir entregas ni destinatarios a partir de reintentos.

En TR-09 probar la referencia de otra apertura o de otro operador, el cambio de filtros con cursor y el intercambio de cursores entre lista y detalle. Referencia ausente, inválida o vencida, caso ajeno, oculto o dado de baja y cursor ajeno devuelven el mismo 404 `Platform.StuckWork.CaseNotFound`, sin totales. Permiso revocado da 403 aun con una referencia válida. Una ventana de 30 días limita lista y detalle por igual. El doble de pruebas representa la vigencia y el aislamiento en memoria. La firma, la confirmación del evento y los filtros de base se verifican con B13 y B14.

## Intervenir (entrega 4)

Solo con evidencia y con vista previa. La IA no interviene: explica y da el enlace.

| Acción | Qué hace | Qué no hace |
|---|---|---|
| **Tomar** un caso | Deja anotado quién lo mira y por qué. Se puede pasar o cerrar | No cambia turnos, prioridad ni entregas |
| **Conciliar** un resultado dudoso | Registra la prueba de que se aceptó o de que no salió | No envía. No encontrar nada no prueba que no salió |
| **Recuperar** archivos | Vuelve a pedir el borrado de lo que falta de un lote. Repetirlo no hace daño | No toca uno en uso ni con el turno tomado |

- **Primero se ve qué va a pasar.** Una vista previa sin efectos dice qué entra, qué queda afuera y por qué. Vence y se invalida si algo cambió.
- **Permisos** `platform.jobs.review`, para tomar y conciliar, y `platform.jobs.recover`, para archivos. Los dos piden segundo factor y motivo.
- **Dos operadores sobre el mismo caso:** uno lo toma y el otro recibe un 409. Con la respuesta perdida se consulta la misma orden, sin repetirla.
- **Al ejecutar se vuelve a mirar todo:** permiso, organización, versión y que la parte siga en el mismo estado.
- **Antes de empezar, ver si hace falta recuperar a mano.** Con el punto 7 los borrados se reintentan solos por más tiempo. Si nadie llega a un caso así, no se programa.

| Ruta bajo `/api/platform/stuck-work/cases/{caseRef}` | Cuerpo | Devuelve |
|---|---|---|
| `POST take`, `POST release` | Versión y motivo | El seguimiento |
| `POST reconcile` | Versión, `accepted` o `notSent`, y motivo | El seguimiento. Exige haberlo tomado |
| `GET recovery` | — | Cuántos entran, cuántos volvieron a usarse, cuántos están en curso y una vista previa de cinco minutos |
| `POST recovery` | La vista previa y el motivo | Cuántos se pidieron |

Todas las escrituras llevan `Idempotency-Key`. Si algo cambió dan 409 `Platform.StuckWork.CaseChanged`.

**Pantallas:** `ARQ-Revisar` y `ARQ-Confirmar` eligen archivo por archivo, y el sistema no sabe cuál falló. Las acciones usan el cuadro con motivo de Organizaciones. Ese diseño falta aprobarlo.

## Lo que queda afuera

- **Pausar y reanudar una cola.** Si se decide, pide una barrera por función que respeten todos los que producen y consumen, también la versión anterior, y un tope de lo que se puede acumular. Una ruta de `dispatch.routes` no sirve para esto: impide guardar y puede cortar la operación de quien la originó.
- **Las incidencias de Comunicaciones** siguen en su propia pantalla cuando exista ([N12](../../notificaciones/etapas/n12-operacion/spec.md)). Desde acá solo se enlaza.
- **Medir RabbitMQ por dentro.** Con el cliente que ya usamos se puede preguntar por cada cola cuántos mensajes esperan y cuántas escuchas tiene, sin instalar su panel (`MessageCountAsync` y `ConsumerCountAsync`). Se suma al detalle técnico si «Demorada» aparece seguido y no alcanza para saber por qué. El panel propio de RabbitMQ no se muestra: tiene controles que borran y no conoce la función.
- **Series y alertas:** van con [Auditoría técnica](../../auditoria/plan.md) y la etapa 10.

## Aceptación de contrato

### TR-09 · Una organización por vez

**Cambio.** Agregado

**Prueba.** Abrir la consulta de Norte y cambiar a mano la referencia, el cursor o el caso por uno de Sur, con los tres tipos de caso. Dejar un turno del Asistente y una publicación fallidos de Sur y abrir «Plataforma». Quitar el permiso con el caso abierto. Dejarla vencer. Elegir un espacio personal.

**Resultado exigido.** 404 en todo lo ajeno y ninguna pista en totales, enlaces o errores. Lo de Sur no aparece en «Plataforma» ni en Norte. Hay un solo evento por consulta abierta, también en «Plataforma», con operador, organización y motivo, guardado antes de leer.

### TR-10 · Recuperar sin repetir

**Cambio.** Agregado

**Prueba.** En un lote de 100 archivos, dejar dos sin borrar y que uno vuelva a usarse. Dos operadores confirman a la vez, con doble clic y la respuesta cortada.

**Resultado exigido.** Un solo pedido, por el que sigue liberado. Ningún archivo en uso se borra.

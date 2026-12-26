# Trabajos de Plataforma · Casos de una organización e intervenciones

**Estado:** pendiente · Parte de la [spec](spec.md): entregas 3 y 4. Reúne lo vigente de la spec de colas del 20/12/2026. Se vuelve a contrastar con el código al arrancar cada una.

Ezequiel aprobó el 20/12 el alcance: ver Difusiones, Presupuesto de IA y Archivos con el detalle de **una sola organización por vez**, y después revisar, conciliar y recuperar archivos. Pausar y reanudar una cola no está decidido y queda afuera.

## Ver un caso (entrega 3)

El operador ve «Difusiones · Demorada» en la vista general, elige una organización y un motivo, y llega al caso.

1. **Elige la organización y el motivo.** El motivo es de una lista: seguimiento de una incidencia, pedido de la organización o control. El servidor autoriza `platform.jobs.inspect`, guarda el `SecurityEvent` y recién ahí entra con `PlatformActionGuard.EnterBusinessAsync`. Nunca con una transacción abierta. Un espacio personal no se puede elegir.
2. **Ve la lista de casos de esa organización,** de los últimos 30 días, agrupada por función, con las mismas palabras de la vista general.
3. **Abre un caso** y ve qué pasó en orden, qué se sabe, qué falta saber y qué conviene hacer.
4. **Vuelve** sin perder el filtro ni la posición. Cambiar de organización pide otro motivo.

**«Plataforma»** es un ámbito aparte para lo que no es de ninguna organización. No es un comodín para ver todo.

### Los tres casos

| Caso | Qué muestra | De dónde sale | Qué no se puede afirmar |
|---|---|---|---|
| **Difusión** | Destinatarios aceptados por Meta, sin confirmar y pendientes, y por qué se frenó | La difusión, sus destinatarios y `OutboxMessages` | Que llegó al teléfono, si Meta solo aceptó |
| **Aviso del tope de IA** | El tope, el mes y si hay alguien que pueda recibirlo | `AssistantBudgetAlerts` y `AssistantBudgetDeliveries` | Que lo leyeron |
| **Lote de archivos** | Cuántos se borraron, cuántos faltan y el último intento | `StoredFiles` liberados y la vista `dispatch.file_history` | Qué operación borró cada uno, si ya no está |

- **Una referencia, no un dato.** Un envío se ve como «Envío 07», nunca con el teléfono, el nombre ni el texto. Un archivo, como «Archivo 099».
- **«Aceptado» no es «entregado».** Y un pedido que salió de la cola no prueba que se hizo.
- **Un envío usa las palabras de Difusiones:** Aceptado, Sin confirmar y Pendiente. Es la única excepción a la lista de palabras: nombra lo que contestó Meta, no cómo está el trabajo.
- **Se cuenta por destinatario,** una vez, aunque haya tenido varios intentos.
- **Con dos evidencias que no coinciden** se muestran las dos y el caso queda A revisar.
- **Al empezar, confirmar el código del trabajo 12:** cambia cómo una difusión se frena y se retoma.

### Contrato

| Ruta | Devuelve |
|---|---|
| `POST /api/platform/stuck-work/scopes` | Abre una consulta: recibe organización y motivo, deja el evento y devuelve una referencia que vence a los 15 minutos |
| `GET /api/platform/stuck-work/cases` | Los casos de esa consulta, por cursor. Filtros por función y estado |
| `GET /api/platform/stuck-work/cases/{caseRef}` | El caso: estado, historia, qué hacer y sus partes por cursor |

- La referencia va en `X-Case-Scope`, nunca en la dirección ni en los logs. Vale solo para ese operador y esa organización. Al vencer se pide el motivo otra vez.
- Un caso ajeno, vencido o de un módulo quitado da 404. Quitar el permiso corta también la consulta abierta.
- Cada módulo aporta su lector (`IStuckWorkCaseReader`), registrado por él. El núcleo no nombra módulos. Una función sin lector muestra solo lo de la cola y lo dice.
- Leer `dispatch` por organización pasa por una función que exige `app.tenant_id` igual a la organización pedida, como `messaging.can_rescue_file`.

**Pantallas:** `ARQ-Colas`, `ARQ-Operacion` y `ARQ-Salidas`, con sus pares de teléfono.

## Intervenir (entrega 4)

Solo con evidencia y sobre partes elegidas una por una, nunca «todos los resultados». La IA no interviene: explica y da el enlace.

| Acción | Qué hace | Qué no hace |
|---|---|---|
| **Tomar** un caso | Deja anotado quién lo mira y por qué. Se puede pasar o cerrar | No cambia turnos, prioridad ni entregas |
| **Conciliar** un resultado dudoso | Registra la prueba de que se aceptó o de que no salió | No envía. No encontrar nada no prueba que no salió |
| **Recuperar** un archivo | Vuelve a pedir el borrado de un archivo liberado que falló | No toca uno en uso, con el turno tomado ni dudoso |

- **Primero se ve qué va a pasar.** Una vista previa sin efectos dice qué entra, qué queda afuera y por qué. Vence y se invalida si algo cambió.
- **Permisos** `platform.jobs.review`, para tomar y conciliar, y `platform.jobs.recover`, para archivos. Los dos piden segundo factor y motivo.
- **Dos operadores sobre el mismo caso:** uno lo toma y el otro recibe un 409. Con la respuesta perdida se consulta la misma orden, sin repetirla.
- **Al ejecutar se vuelve a mirar todo:** permiso, organización, versión y que la parte siga en el mismo estado.
- **Antes de empezar, ver si hace falta recuperar a mano.** Con el punto 7 los borrados se reintentan solos por más tiempo. Si nadie llega a un caso así, no se programa.

**Pantallas:** `ARQ-Revisar` y `ARQ-Confirmar`. Se ponen al día y se aprueban cuando llegue su turno.

## Lo que queda afuera

- **Pausar y reanudar una cola.** Si se decide, pide una barrera por función que respeten todos los que producen y consumen, también la versión anterior, y un tope de lo que se puede acumular. Una ruta de `dispatch.routes` no sirve para esto: impide guardar y puede cortar la operación de quien la originó.
- **Las incidencias de Comunicaciones** siguen en su propia pantalla cuando exista ([N12](../../notificaciones/etapas/n12-operacion/spec.md)). Desde acá solo se enlaza.
- **Medir RabbitMQ por dentro.** Con el cliente que ya usamos se puede preguntar por cada cola cuántos mensajes esperan y cuántas escuchas tiene, sin instalar su panel (`MessageCountAsync` y `ConsumerCountAsync`). Se suma al detalle técnico si «Demorada» aparece seguido y no alcanza para saber por qué. El panel propio de RabbitMQ no se muestra: tiene controles que borran y no conoce la función.
- **Series y alertas:** van con [Auditoría técnica](../../auditoria/plan.md) y la etapa 10.

## Aceptación de contrato

### TR-09 · Una organización por vez

**Cambio.** Agregado

**Prueba.** Abrir la consulta de Norte y cambiar a mano la referencia, el cursor o el caso por uno de Sur. Quitar el permiso con el caso abierto. Dejarla vencer. Elegir un espacio personal.

**Resultado exigido.** 404 en todo lo ajeno y ninguna pista en totales, enlaces o errores. Hay un evento por cada consulta abierta, con operador, organización y motivo, guardado antes de leer.

### TR-10 · Recuperar sin repetir

**Cambio.** Agregado

**Prueba.** En un lote de 100 archivos, dejar uno rechazado y otro sin respuesta. Dos operadores confirman a la vez, con doble clic y la respuesta cortada.

**Resultado exigido.** Un solo pedido, para el rechazado. El otro sigue A revisar. Ningún archivo en uso se borra.

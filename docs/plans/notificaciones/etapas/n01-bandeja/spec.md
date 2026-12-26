# N1 · Historial de avisos (spec)

**Estado:** pendiente · rehecha el 26/12/2026 contra `34a43b6ec` · [plan](plan.md) · [spec del área](../../spec.md)

Es la primera entrega que ve una persona. Suma el historial a la campana que ya existe.

## Qué leer

1. **Antes:** [N0](../n00-cimientos/spec.md) y [cómo declara un área lo suyo](../../../inteligencia-artificial/README.md) (base común de IA).
2. **Código:** `NotificationService`, `INotificationSource`, `FormApprovalService.DecideAsync`, `FormApprovalsNotificationSource`, `OrganizationAuditReader` con `CursorCodec`, `NotificationReadCleanupJob` y, en el front, `layouts/notifications/` y `AuditPage` con `useCursorList`.
3. **Fichas:** [guardado](../../../../rules/guardado.md), [paginado-y-busqueda](../../../../rules/paginado-y-busqueda.md), [multitenancy](../../../../rules/multitenancy.md), [datos-personales](../../../../rules/datos-personales.md), [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md) y [textos-y-traducciones](../../../../rules/textos-y-traducciones.md).
4. **Decisiones:** NOT-003, 004, 006, 017 a 019, 027, 029, 038 y 039, en [decisiones](../../spec-parte-decisiones.md).

## Qué se construye

**Hoy.** La campana calcula hasta 50 avisos cada vez que se abre. Muestra lo que está esperando a alguien, y cuando se resuelve desaparece. Nada queda guardado: Lucía carga la solicitud S-082, se la aprueban y no se entera por la app.

**Con N1:**

1. **Avisos tiene dos partes.** *Atención*, lo que te espera, igual que hoy. *Novedades*, lo que ya pasó, guardado.
2. **La primera novedad** es la decisión sobre una solicitud tuya: «Se aprobó tu solicitud S-082» o «Se rechazó…». Una por decisión, a quien la cargó. Si la decidiste vos, no.
3. **En la campana** van primero los pendientes y después las novedades, hasta 50. Abajo, «Ver avisos». La 51 sigue en el historial.
4. **En Novedades** se busca, se filtra por sin leer y por guardados, y se guarda o se quita de guardados. Abrir una la marca leída, en la campana y en el historial.
5. **Dura 90 días.** Guardar no la extiende, y la pantalla lo dice.
6. **Quien se fue y volvió** ve solo lo que pasó desde que volvió.
7. **Si algo no se pudo leer,** la campana y la pantalla dicen «Información parcial», con «Reintentar». Nunca «No hay avisos».

**Qué se guarda de cada una:** el tipo, el número visible, el nombre del formulario y la fecha. Nunca el motivo, quién decidió ni las respuestas. Al leer se vuelve a mirar si esa persona todavía puede abrir su solicitud: sin permiso, o con Formularios apagado, la novedad no aparece ni se cuenta.

**Lo que se agrega después sin tocar esto:** cada área suma una novedad con una línea en su transición y su texto. Ya están dibujadas «Se corrigió la rendición R-016» y «Te sumaste a Delta Centro». Módulos deja [ocho hechos](../../../modulos-y-suscripciones/spec-parte-invariantes.md) listos para tomar.

## Pantallas

| Tablero | Qué muestra |
|---|---|
| `NT1-Avisos` · `M-NT1-Avisos` | lo que se programa: la lista compacta aprobada, con el menú de hoy y solo lo que existe en N1. **Falta que la apruebe Ezequiel** |
| `V3B-Bandeja` · `M-V3B-Bandeja` | las demás situaciones, aprobadas: parcial, sin coincidencias, sin conexión, aviso abierto y vista de la campana |
| `LC3-V3B-Bandeja` · `M-LC3-V3B-Bandeja` | la densidad de la fila, aprobada el 19/12 |

En la compu, `/avisos` deja de mandar al Inicio. Avisos va en el menú, arriba, con los módulos de todos los días. «Recordar», «¿Por qué no me llegó?», Preferencias y Correo no se muestran hasta que existan. Los números de las pestañas salen de la campana: cuentan entre los 50 que trae, sin otra consulta. Si no cargó, no hay número. El detalle de cada pareja, en [diseño](../../diseno.md).

## Contrato

| Método y ruta | Acceso | Entra | Sale |
|---|---|---|---|
| `GET /api/notifications` | Personal, Empresa y Plataforma | — | la lista de hoy. Cada aviso suma `text`, en el idioma de quien mira, y `group`: `Attention` o `News`. La respuesta suma `partial` |
| `POST /api/notifications/{id}/read` | los tres | — | 204, como hoy. Si el aviso es una novedad, marca la guardada |
| `GET /api/notifications/entries` | Empresa | `after?`, `limit?`, `search?`, `state?` (`Unread`, `Saved`) | `items`, `nextCursor`, `hasMore` y `partial`. Cada una: `id`, `kind`, `text`, `label` (el formulario), `subject` («S-082»), `occurredAtUtc`, `read`, `saved`, `link` y `expiresAtUtc` |
| `PUT` y `DELETE /api/notifications/entries/{id}/saved` | Empresa | — | 204, también si ya estaba así |

- **Sin permiso propio:** es de la persona. Alcanza con ser miembro activo, aunque solo tenga roles en una empresa.
- **Errores:** `Notifications.Entry.NotFound` (404: no existe, es de otro o es de otro período) y `Notifications.Entry.InvalidCursor` (400).
- `text`, `group` y `partial` se suman: el front viejo los ignora y sigue armando el texto.
- Personal y Plataforma no tienen historial todavía: ningún área les produce una novedad. Su campana gana `text` y `partial`.

**Cómo suma una novedad un área.** Dentro de su transacción llama a `INoticeHistoryWriter.AddAsync` con el tipo, la cuenta, la referencia, el identificador del hecho y las dos etiquetas. El núcleo busca el miembro y su período, no escribe si no está vigente, guarda una sola por hecho y manda el aviso en vivo a esa cuenta. Para mostrarla, el área implementa `INoticeHistorySource`: qué tipos son suyos, cuáles puede ver todavía esa persona (de a lotes, nunca una por una), el enlace y el texto.

**Lo parcial.** Hoy `NotificationService` atrapa la falla de una fuente y sigue, sin decirlo. Dentro de una consulta de la IA, que corre en una sola transacción, la primera falla de SQL hace fallar a todas las siguientes y la respuesta quedaría vacía. Desde N1 cualquier fuente que falle prende `partial`.

## Datos

**Tabla `tenant.NoticeEntries`.**

| Columna | Regla |
|---|---|
| `Id`, `TenantId` | la fila y su organización |
| `MembershipPeriodId` | de N0. Sin clave foránea |
| `Kind`, `OccurrenceId` | qué pasó y cuál. Única por período, tipo y hecho |
| `OriginId`, `SubjectId` | el formulario y la respuesta |
| `Label`, `SubjectLabel` | «Solicitud de compra» y «S-082». Es donde se busca |
| `OccurredAtUtc`, `ExpiresAtUtc` | cuándo pasó y hasta cuándo se ve |
| `ReadAtUtc`, `SavedAtUtc` | nulas al nacer |

| Tema | Cómo |
|---|---|
| Índices | `(TenantId, MembershipPeriodId, OccurredAtUtc, Id)` para la lista; `(ExpiresAtUtc)` para la limpieza. La búsqueda va sobre las filas de una sola persona: se declara en `SearchIndexTests` |
| Aislamiento | `ITenantOwned`, filtro y RLS. Además, siempre por el período de la sesión, que nunca viene del pedido |
| Ubicación (H01) | operativa. Se anota en el inventario. No suma cruces: el miembro se pregunta aparte |
| Datos personales | al terminar la membresía, un `IMembershipEndParticipant` borra las de ese período. La baja de la cuenta pasa por ahí. No van a la exportación personal: son datos de la organización |
| Limpieza | vencidas, en `notifications.read-cleanup`, con una consulta previa que dice en qué organizaciones hay. Fila en `TableRetention.txt` |
| Volumen | una fila por decisión. Con 1.000 por día, unas 90.000 vivas por organización y pocas por persona. La campana suma una consulta |
| Período (N0) | si Soporte no lo hizo antes, repite el reparto y agrega la restricción «activo o suspendido ⇔ tiene período», en dos migraciones: `NOT VALID` y después `VALIDATE` |

**El plazo.** Va como `NoticeEntry.RetentionDays = 90`, igual que la marca de leído de hoy. La [regla](../../../../despliegue/en-pantalla.md) pide que esté en pantalla. Es una excepción con fecha: pasa a Configuración de Plataforma, entre 30 y 365, cuando Módulos suelte esa tabla. Cada fila guarda su vencimiento, así que cambiarlo vale para las nuevas.

**Dos versiones.** La copia vieja no escribe novedades: una decisión tomada ahí durante el despliegue no deja aviso. Se acepta. Volver atrás deja la tabla sin uso y la campana de siempre.

## Pasos

Están en el [plan](plan.md#back). Los canales, antes que la tabla: «¿qué avisos tengo?» no necesita guardar nada.

## Acciones del asistente

La matriz completa está en [canales](../../spec-parte-canales.md). De N1:

| Lectura | Qué contesta | Por dónde |
|---|---|---|
| `my_notices@1` | la campana de quien pregunta, en los tres accesos. No marca leído | Asistente, ícono y WhatsApp del empleado |
| `my_notice_history@1` | «¿me aprobaron la 82?». Busca también lo que ya salió de la campana | ídem, en Empresa |
| `my_approvals@1` | «¿qué quedó sin aprobar?», para quien aprueba | ídem, con `formapprovals.decide` |
| `form_submissions@1`, con el estado como dimensión | «¿cuántas quedaron sin aprobar?», para quien ve las respuestas | todos, también MCP |

Leer y guardar se hacen en la pantalla: preguntar no puede marcar leído.

## Aceptación de contrato

### AV-01A · La 51 no se pierde

**Cambio.** Modificado

**Prueba.** Con 50 pendientes y dos novedades de la misma hora, abrir la campana y el historial en dos pestañas. Marcar una leída desde un front anterior. Cortar y recuperar los avisos en vivo.

**Resultado exigido.** La campana muestra 50 con los pendientes primero. El historial trae las dos, una sola vez. Las pestañas coinciden al reconectar. Leer no resuelve el pendiente.

### AV-01B · Solo lo mío y de ahora

**Cambio.** Modificado

**Prueba.** Quitar a Lucía de Delta, volver a invitarla y abrir con su dirección una novedad de antes. Repetir desde otra organización, con otra cuenta, suspendida y con Formularios apagado.

**Resultado exigido.** 404 en todos, con la misma respuesta. No aparece, no suma en el número y no llega en vivo. Al reactivarla de una suspensión, vuelve a ver las suyas.

### AV-01D · Una por decisión

**Cambio.** Agregado

**Prueba.** Decidir la misma solicitud desde dos copias a la vez. Hacer fallar el guardado después de escribir la novedad. Decidir una propia, una de un cliente y una de alguien que ya se fue.

**Resultado exigido.** Una novedad por decisión válida. Ninguna si se deshace, si la decidiste vos, si la cargó un cliente o si quien la cargó ya no está.

### AV-01E · Nunca «no hay avisos» si algo falló

**Cambio.** Agregado

**Prueba.** Romper la consulta de la primera fuente y de una del medio. Mirar la campana, la pantalla y preguntar «¿qué avisos tengo?».

**Resultado exigido.** Se ve lo que sí se pudo leer y se dice que falta. Con todo caído, «No pude leerlo ahora».

### AV-01F · Las preguntas, por cada canal

**Cambio.** Agregado

**Prueba.** Las preguntas 1 a 5 de [canales](../../spec-parte-canales.md#preguntas-que-cierran-el-desarrollo), y otra vez sin el permiso.

**Resultado exigido.** Los mismos datos en el Asistente y por WhatsApp. Por MCP, lo personal no figura y llamarlo contesta como algo que no existe.

## Cómo se cierra

Martín aprueba y a Lucía le aparece sin recargar. Al otro día la encuentra, la guarda y la pregunta por el chat y por WhatsApp. La quitan de Delta, vuelve y no está. Con una fuente rota, la campana, la pantalla y el chat dicen que falta algo. El recorrido está en el [plan](plan.md#verificación).

## Qué verificar al arrancar

| Qué | Qué asume esta spec |
|---|---|
| Carpetas y K1 en `main` | tocan el menú, el marco y los avisos en vivo |
| E1a, E1b y E2 de la base común de IA | traen `Exposure` y `Screen`, el control por área y la pregunta por WhatsApp. Lo demás de N1 no las espera |
| `my_notices` | la base la usa de ejemplo, sin tenerla en sus tareas. Se escribe acá, en B1 |

## Decisiones tomadas

- Solo Empresa: es el único acceso donde hoy alguien produce una novedad. Personal suma su tabla cuando tenga la primera.
- El texto lo arma el servidor, porque WhatsApp no tiene front. Los diez tipos de hoy pasan sus textos a los recursos de su área.
- Las etiquetas se guardan al pasar el hecho: si después renombran el formulario, el historial conserva el nombre de entonces.

## Fuera de esta etapa

Preferencias (02) y abrir desde afuera con cambio de acceso (03) van con [N3](../n03-correo/spec.md): hacen falta cuando haya correos. El historial de bajas de cuenta espera el trabajo 2. Los operadores siguen con la campana.

# N1 · Historial de avisos (spec)

**Estado:** pendiente · rehecha el 26/12/2026 contra `34a43b6ec` · [plan](plan.md) · [spec del área](../../spec.md)

Es la primera entrega que ve una persona. Suma el historial a la campana que ya existe, y deja preguntar por los avisos y por lo que falta aprobar.

## Qué leer

1. **Antes:** [N0](../n00-cimientos/spec.md) y [cómo declara un área lo suyo](../../../inteligencia-artificial/README.md) (base común de IA).
2. **Código:** `NotificationService`, `INotificationSource`, `FormApprovalService.DecideAsync`, `FormApprovalsNotificationSource`, `CapabilityReadOnlyScope`, `OrganizationAuditReader` con `CursorCodec`, `AssistantConversationService` (cómo completa una página), `AssistantLiveNoticeGuard`, `NotificationReadCleanupJob` y, en el front, `layouts/notifications/` y `AuditPage` con `useCursorList`.
3. **Fichas:** [guardado](../../../../rules/guardado.md), [paginado-y-busqueda](../../../../rules/paginado-y-busqueda.md), [multitenancy](../../../../rules/multitenancy.md), [datos-personales](../../../../rules/datos-personales.md), [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md) y [textos-y-traducciones](../../../../rules/textos-y-traducciones.md).
4. **Decisiones:** NOT-003, 004, 006, 017 a 019, 027, 029, 038 y 039, en [decisiones](../../spec-parte-decisiones.md).

## Qué se construye

**Hoy.** La campana calcula hasta 50 avisos cada vez que se abre. Muestra lo que está esperando a alguien, y cuando se resuelve desaparece. Nada queda guardado: Lucía carga la solicitud S-082, se la aprueban y no se entera por la app.

**Con N1:**

1. **Avisos tiene dos partes.** *Atención*, lo que espera una decisión tuya, igual que hoy. *Novedades*, lo que ya pasó, guardado.
2. **La primera novedad** es la decisión sobre una solicitud tuya: «Se aprobó tu solicitud S-082» o «Se rechazó…». Una por decisión, a quien la cargó. Si la decidiste vos, no.
3. **En la campana** van primero los pendientes y después las novedades, hasta 50. Abajo, «Ver avisos». La 51 sigue en el historial.
4. **En Novedades** se busca por número o formulario: «82» y «S-82» encuentran la S-000082. El número es de cada formulario: si hay también una V-000082, «82» trae las dos. Se filtra por sin leer, aprobadas, rechazadas y guardadas. Abrir una la marca leída, en la campana y en el historial.
5. **Se borra a los 90 días,** o a los que fije Plataforma. Guardar no la conserva más. La pantalla dice el plazo vigente, no un número fijo.
6. **Quien se fue y volvió** ve solo lo que pasó desde que volvió. Con [N0](../n00-cimientos/spec.md), tampoco encuentra su chat de antes. Si recién ahora le deciden una solicitud vieja, le avisa: pasó ahora, y en Formularios la sigue viendo.
7. **Si algo no se pudo leer,** la campana, la pantalla y el chat dicen qué faltó: «No pudimos leer las aprobaciones». Nunca «No hay avisos».
8. **Si Formularios está apagado,** a quien tenía novedades se lo dice, en vez de «Todavía no tenés novedades». Al prenderlo vuelven. A quien no tenía ninguna no se le nombra.

**Qué se guarda de cada una:** el tipo, el número visible, el nombre del formulario y la fecha. Nunca el motivo, quién decidió ni las respuestas. En una rechazada, «El motivo está en la solicitud», que es donde hoy lo ve quien la cargó. Al leer se vuelve a mirar si esa persona todavía puede ver ese formulario: sin permiso, la novedad no aparece ni se cuenta. Si la solicitud ya no existe, queda sin enlace.

**Lo que se agrega después sin tocar esto:** cada área suma una novedad con una línea en su transición y su texto. Ya están dibujadas «Se corrigió la rendición R-016» y «Te sumaste a Delta Centro». Módulos deja [diez](../../../modulos-y-suscripciones/spec-parte-invariantes.md) listas para tomar, y Soporte las suyas.

### Preguntar

| Pregunta | Quién | Qué le contesta |
|---|---|---|
| ¿Qué quedó sin aprobar? | quien aprueba | lo que espera su decisión |
| | quien cargó | las suyas que siguen esperando |
| | quien ve las respuestas | cuántas hay en la organización, por formulario, y cuáles |
| | quien opera Plataforma | las organizaciones que esperan aprobación |
| ¿Me aprobaron la 82? | quien la cargó | sí, no o **todavía no, y desde cuándo espera** |

Quien no tiene nada para decidir no escucha «no hay»: «A vos no te toca decidir ninguna. En la organización hay 4 esperando», si puede ver las respuestas.

## Pantallas

| Tablero | Qué muestra |
|---|---|
| `NT1-Avisos` · `M-NT1-Avisos` | lo que se programa: la lista compacta aprobada, con el menú de hoy y solo lo que existe en N1. Aprobada el 26/12 |
| `V3B-Bandeja` · `M-V3B-Bandeja` | las demás situaciones, aprobadas: cargando, sin conexión, límite de solicitudes y mantenimiento |
| `LC3-V3B-Bandeja` · `M-LC3-V3B-Bandeja` | la densidad de la fila, aprobada el 19/12. Las fechas van completas |
| `LC3-V5C-C09` · `M-LC3-V5C-C09` | Avisos en Personal, aprobado. Plataforma usa el mismo, con su marco |

En la compu, `/avisos` deja de mandar al Inicio, en los tres accesos. En Empresa va en el menú, arriba, con los módulos de todos los días. En Personal y en Plataforma se llega por «Ver avisos» y muestra la lista de la campana, como hoy en el celular: ahí no hay historial. «Recordar», «¿Por qué no me llegó?», Preferencias y Correo no se muestran hasta que existan.

Atención y Novedades van con el selector de dos vistas, como Clientes e Internos en Chats. **Atención** dice cuántas esperan; **Novedades**, cuántas no leíste; **la campana**, lo no leído de las dos, como hoy. Salen de los 50 que trae, sin otra consulta. Si no cargó, no hay número. Si a la campana le faltó una parte, lo dice arriba de la lista, con «Reintentar». El detalle, en [diseño](../../diseno.md). El plazo es un campo más en Plataforma → Configuración, con los otros: no lleva tablero.

## Contrato

| Método y ruta | Acceso | Entra | Sale |
|---|---|---|---|
| `GET /api/notifications` | Personal, Empresa y Plataforma | — | la lista de hoy. Cada aviso suma `text`, en el idioma de quien mira, y `group`: `Attention` o `News`. La respuesta suma `missing` |
| `POST /api/notifications/{id}/read` | los tres | — | 204, como hoy. Una novedad se busca por su fila y su período antes de mirar los 50: así también se marca una vieja |
| `GET /api/notifications/entries` | Empresa | `after?`, `limit?`, `search?`, `state?` (`Unread`, `Saved`), `kind?`, `from?`, `to?` | `items`, `nextCursor`, `hasMore`, `missing`, `retentionDays` (el plazo vigente) y `moduleOff` (el nombre del módulo apagado, solo si esa persona tiene novedades suyas guardadas). Cada una: `id`, `kind`, `text`, `label` (el formulario), `subject` («S-000082»), `occurredAtUtc`, `read`, `saved`, `link` y `expiresAtUtc` |
| `GET /api/notifications/entries/{id}` | Empresa | — | la misma, una sola |
| `PUT` y `DELETE /api/notifications/entries/{id}/saved` | Empresa | — | 204, también si ya estaba así |
| `GET` y `PUT /api/platform/settings` | Plataforma | suma `noticeHistoryRetentionDays`, optativo: sin él se conserva lo guardado | como hoy, con sus permisos, su versión y su motivo |

- **`id`** es `<kind>:<fila>` en las dos listas. **`kind`** nuevos: `formApproved` y `formRejected`. El front suma sus dos tonos, hecho y rechazado: hoy conoce espera y falló, y descarta un tipo que no registró.
- **`missing`** trae los nombres de lo que no se pudo leer, vacía si está todo. Nombra solo lo que esa persona podría ver: cada fuente mira módulo y permiso antes de consultar. Si falló antes de saberlo, dice «una parte». Lleva su tope, como `items`.
- **La página sale completa.** Cada fuente dice primero qué tipos y formularios puede ver esa persona, y la consulta filtra por eso. Así no hay filas ocultas que se puedan contar, nunca vuelve vacía con `hasMore`, y son las mismas consultas con diez novedades o con mil.
- **Sin permiso propio:** es de la persona. Alcanza con ser miembro activo, aunque solo tenga roles en una empresa. Suspendida, 403 como hoy en todas las rutas.
- **Errores:** `Notifications.Entry.NotFound` (404: no existe, es de otro, de otro período o de un módulo apagado). El cursor inválido, como hoy.
- `text`, `group` y `missing` se suman: el front viejo los ignora y sigue armando el texto.
- Personal y Plataforma no tienen historial todavía: ningún área les produce una novedad. Su campana gana `text` y `missing`.

**Cómo suma una novedad un área.** Dentro de su transacción llama a `INoticeHistoryWriter.AddAsync` con el tipo, la cuenta, la referencia, el identificador del hecho y las dos etiquetas. El núcleo busca el miembro y su período, no escribe si no está vigente y guarda una sola por hecho. Para mostrarla, el área implementa `INoticeHistorySource`: qué tipos son suyos, qué formularios puede ver todavía esa persona, y el enlace y el texto de una página, de una vez. Los puertos nuevos van en `Interfaces/Integrations/Notifications/`. El núcleo no nombra a ningún módulo: «Formularios está apagado» sale con el nombre que trae su registro.

**El aviso en vivo** de una novedad es de su propio tipo, con guarda por organización y período. Uno por cuenta, como el de hoy, le llegaría a Lucía mientras está en Bosque.

**Una fuente rota no arruina a las demás.** Hoy `NotificationService` atrapa la falla y sigue, sin decirlo. En una consulta de la IA no alcanza: todo corre en una sola transacción, y la primera falla de SQL hace fallar lo que sigue. Cada fuente corre desde un punto de retorno propio: si falla, se vuelve ahí y se lee la siguiente. La campana por HTTP lee sin transacción, y ahí corre directo: la falla de una no toca a las demás. Va como un puerto, porque el servicio está en Application, y le sirve a cualquier lectura que junte áreas.

## Datos

**Tabla `tenant.NoticeEntries`.**

| Columna | Regla |
|---|---|
| `Id`, `TenantId` | la fila y su organización |
| `MembershipPeriodId` | de N0. Sin clave foránea |
| `Kind`, `OccurrenceId` | qué pasó y cuál. Única por período, tipo y hecho |
| `OriginId`, `SubjectId` | el formulario y la respuesta |
| `Label`, `SubjectLabel` | «Solicitud de compra» y «S-000082». Es donde se busca |
| `OccurredAtUtc`, `ExpiresAtUtc` | cuándo pasó y hasta cuándo se ve |
| `ReadAtUtc`, `SavedAtUtc` | nulas al nacer |

| Tema | Cómo |
|---|---|
| Índices | `(TenantId, MembershipPeriodId, OccurredAtUtc, Id)` para la lista; `(ExpiresAtUtc)` para la limpieza; y el de texto que pide la regla en cada etiqueta |
| Aislamiento | `ITenantOwned`, filtro y RLS. Además, siempre por el período de la sesión, que nunca viene del pedido. No es auditable: la auditoría la ve la organización |
| Ubicación (H01) | operativa. Borrar al irse alguien cruza las dos bases, como ya pasa con los datos de las personas: va en `StorageCrossings.txt`, con los cortes `fin-de-membresia` y `baja-de-cuenta` |
| Datos personales | al terminar la membresía, un `IMembershipEndParticipant` borra las de ese período. La baja de la cuenta pasa por ahí. Se declara en `PersonalDataPurgeTests`. No van a la exportación personal: son datos de la organización |
| Limpieza | vencidas, en `notifications.read-cleanup`. En qué organizaciones hay lo dice una función `SECURITY DEFINER`: con RLS forzada, una consulta común no encuentra nada y no falla |
| Volumen | crece sin fin: lleva `IGrowsWithoutBound` y se lee por cursor. Una fila por decisión. Con 1.000 por día, unas 90.000 vivas por organización y pocas por persona. La campana suma una consulta |
| Período (N0) | si Soporte no lo hizo antes, repite el reparto y agrega la restricción «activo o suspendido ⇔ tiene período». Cada cosa en su migración: el reparto, `NOT VALID` y `VALIDATE` |

**El plazo.** Lo fija Plataforma, [como todo plazo de negocio](../../../../despliegue/en-pantalla.md): `PlatformSettings.NoticeHistoryRetentionDays`, 90 de entrada, entre 30 y 365. Cada fila guarda su vencimiento, así que cambiarlo vale para las nuevas.

**Dos versiones.** La copia vieja no escribe novedades: una decisión tomada ahí durante el despliegue no deja aviso. Se acepta. Volver atrás deja la tabla sin uso y la campana de siempre.

## Pasos

Están en el [plan](plan.md#back). Los canales, antes que la tabla: «¿qué avisos tengo?» no necesita guardar nada.

## Acciones del asistente

La [matriz completa](../../spec-parte-canales.md#matriz-por-operación) está en Canales. De N1:

| Lectura | Qué contesta | Por dónde |
|---|---|---|
| `my_notices@1` | la campana de quien pregunta, en los tres accesos. No marca leído | Asistente, ícono y WhatsApp del empleado |
| `my_notice_history@1` | lo que pasó, por fecha, resultado, número o formulario | ídem, en Empresa |
| `my_approvals@1` | lo que espera la decisión de quien pregunta, con la más vieja | ídem, con `formapprovals.decide` |
| `my_submissions@1` | en qué quedó lo que cargó, de todos los formularios: esperando, aprobada o rechazada, y desde cuándo | ídem, con `formrecords.create`. Muestra lo mismo que «Mis respuestas» |
| `form_submissions@2`, con el estado como dimensión | «¿cuántas quedaron sin aprobar?» | todos, también MCP, con `formrecords.read` |
| `org_form_record_search@2` y `org_form_record@2` | «¿cuáles?». La planilla ya filtra por estado y lo muestra; la lectura hoy lo pierde. Las tres devuelven algo nuevo, así que son `@2`. La `@1` sigue un despliegue más | ídem |
| `org_pending@1` | su descripción aclara que no trae formularios por aprobar y con qué se preguntan. Un sistema externo no puede leer «nada» donde hay cuatro esperando | ídem |

Leer y guardar se hacen en la pantalla: preguntar no puede marcar leído.

## Aceptación de contrato

### AV-01A · La 51 no se pierde

**Cambio.** Modificado

**Prueba.** Con 50 pendientes y dos novedades de la misma hora, abrir la campana y el historial en dos pestañas. Marcar leída la 51 y otra desde un front anterior. Cortar y recuperar los avisos en vivo. Con tres del mismo formulario ya leídas, aprobar la más nueva y después recibir otra.

**Resultado exigido.** La campana muestra 50 con los pendientes primero. El historial trae las dos, una sola vez. Las pestañas coinciden al reconectar. Leer no resuelve el pendiente. El aviso agrupado sigue leído al aprobar una y vuelve a figurar sin leer cuando llega otra.

### AV-01B · Solo lo mío y de ahora

**Cambio.** Modificado

**Prueba.** Quitar a Lucía de Delta, volver a invitarla, abrir con su dirección una novedad de antes y entrar a su conversación vieja del Asistente. Repetir desde otra organización, con otra cuenta y con Formularios apagado. Quitarle el permiso sobre dos novedades y pedir de a una. Dejar abierta Bosque mientras le aprueban algo en Delta.

**Resultado exigido.** 404 en todos, con la misma respuesta. No aparece, no suma en el número y no se puede contar desde las páginas. A la sesión de Bosque no le llega nada. La conversación vieja no existe. Suspendida, 403; al reactivarla vuelve a ver las suyas.

### AV-01D · Una por decisión

**Cambio.** Agregado

**Prueba.** Decidir la misma solicitud desde dos copias a la vez. Hacer fallar el guardado después de escribir la novedad. Decidir una propia, una de un cliente, una de alguien que ya se fue y una de antes de que alguien volviera.

**Resultado exigido.** Una novedad por decisión válida. Ninguna si se deshace, si la decidiste vos, si la cargó un cliente o si quien la cargó ya no está. A quien volvió, sí: pasó ahora.

### AV-01E · Nunca «no hay avisos» si algo falló

**Cambio.** Agregado

**Prueba.** Romper la consulta de la primera fuente, y después la de una del medio. Mirar la campana y la pantalla, y preguntar «¿qué avisos tengo?».

**Resultado exigido.** En los tres lugares se ve lo que sí se pudo leer y se nombra lo que faltó. Quien no tiene permiso sobre lo roto no se entera de que existe. Con todo caído, «No pude leer tus avisos ahora».

### AV-01G · El plazo lo fija Plataforma

**Cambio.** Agregado

**Prueba.** Con novedades guardadas, bajar el plazo de 90 a 30 días, decidir otra solicitud y adelantar el reloj. Mirar qué dice la pantalla. Guardar 20 y 400. Guardar desde un front anterior, que no manda el campo, y desde dos operadores a la vez.

**Resultado exigido.** La nueva vence a los 30 y las de antes, a los 90. La pantalla dice 30 días, y cada una, su fecha. Fuera del rango se rechaza. El front anterior no lo cambia. El segundo operador recibe el conflicto de siempre.

### AV-01F · Las preguntas, por cada canal

**Cambio.** Agregado

**Prueba.** Las preguntas 1 a 5 de [canales](../../spec-parte-canales.md#preguntas-que-cierran-el-desarrollo), hechas por cada persona que figura ahí, y otra vez sin el permiso.

**Resultado exigido.** Los mismos datos en el Asistente y por WhatsApp. Por MCP, lo personal no figura y llamarlo contesta como algo que no existe.

## Cómo se cierra

Martín aprueba y a Lucía le aparece sin recargar. Al otro día la encuentra, la guarda y la pregunta por el chat y por WhatsApp. La quitan de Delta, vuelve y no está, tampoco en su chat viejo. Con una fuente rota, la campana, la pantalla y el chat dicen qué faltó. El recorrido está en el [plan](plan.md#verificación).

## Qué verificar al arrancar

| Qué | Qué asume esta spec |
|---|---|
| N0 en `main`. Carpetas y K1 ya están | los dos últimos tocaron el menú, el marco y los avisos en vivo |
| `PlatformSettings` | nadie más la tiene abierta: Módulos la toca en su segunda entrega |
| E1a, E1b y E2 de la base común de IA | traen `Exposure` y `Screen`, el control por área y la pregunta por WhatsApp. Hasta E1a, MCP publica sola toda lectura de Empresa: las de esta etapa esperan eso. `my_notices` no, porque vale en los tres accesos y hoy esas no se publican |
| `my_notices` | la base la usa de ejemplo, sin tenerla en sus tareas. Se escribe acá |

## Decisiones tomadas

- Solo Empresa: es el único acceso donde hoy alguien produce una novedad. Personal suma su tabla cuando tenga la primera.
- El texto lo arma el servidor, porque WhatsApp no tiene front. Los diez tipos de hoy pasan sus textos a los recursos de su área. El de las aprobaciones queda «3 por aprobar en Solicitud de compra»: sirve para cualquier formulario. Su identificador pasa a ser solo el del formulario, y está leído si no llegó ninguna después de abrirlo.
- Las etiquetas se guardan al pasar el hecho: si después renombran el formulario, el historial conserva el nombre de entonces.
- «¿Me aprobaron la 82?» mira la solicitud y no el aviso: es la única forma de contestar «todavía no».

## Fuera de esta etapa

Preferencias (02) y abrir desde afuera con cambio de acceso (03) van con [N3](../n03-correo/spec.md): hacen falta cuando haya correos. El historial de bajas de cuenta espera el trabajo 2. Los operadores siguen con la campana. Marcar todas como leídas no está en lo aprobado.

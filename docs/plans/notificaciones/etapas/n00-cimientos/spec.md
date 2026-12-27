# N0 · Período de membresía (spec)

**Estado:** en curso · código en revisión · 26/12/2026 · [plan](plan.md) · [spec del área](../../spec.md)

Va sola, en su propia entrega, antes que la bandeja. No agrega pantallas. La usan [N1](../n01-bandeja/spec.md), [Soporte](../../../soporte/spec.md) y la [separación de bases](../../../almacenamiento/10-almacenamiento-hibrido/inventario.md) (`fin-de-membresia`).

## Qué leer

1. **Código:** `Member`, `OrganizationUserRemover` (la salida más común), `OrganizationUserAccessRemover`, `InvitationAcceptanceWriter`, `LoginInvitationAcceptanceWriter`, `OrganizationUserStatusEditor`, `TenantSpaceProvisioner`, `PlatformTenantActivator` y `MembershipDeletionParticipant`. Para el chat, `AssistantAccountDeletionParticipant` y su repositorio.
2. **Fichas:** [multitenancy](../../../../rules/multitenancy.md), [persistencia-ef](../../../../rules/persistencia-ef.md), [auditoria](../../../../rules/auditoria.md), [concurrencia](../../../../rules/concurrencia.md) y [migracion](../../../../guides/migracion.md).
3. **Decisiones:** NOT-003 y D5-A de Soporte, en [decisiones](../../spec-parte-decisiones.md).

## Qué se construye

**El problema, comprobado.** Quien se va y vuelve a la misma organización usa la misma fila de `tenant.Members`: el mismo identificador y la primera fecha de ingreso (`Member.Activate` hace `JoinedAtUtc ??= …`). No hay forma de saber que es otra etapa. Lo privado que se guarde por persona reaparecería al volver.

**Decidido por Ezequiel (16/12):**

| Pasa esto | Período |
|---|---|
| Entra por primera vez: crea la organización, se la aprueban si aún no era miembro o acepta una invitación | nace |
| La suspenden y la reactivan | sigue el mismo |
| La quitan o borra su cuenta | termina |
| Vuelve, aunque sea con el mismo rol y la misma cuenta | nace otro |

**Reglas técnicas.**

- El período es un identificador opaco que pone el dominio. No viaja al navegador, no se pide ni se elige, y **no da permisos:** solo separa lo de antes de lo de ahora.
- Todo lo privado de una persona en una organización se guarda con su período. Se muestra o se ejecuta solo si es el vigente.
- Quien todavía no aceptó la invitación no tiene período.
- Alcanza con comparar el identificador. No hacen falta un número de generación ni una tabla de períodos: la auditoría ya cuenta cada entrada y cada salida.

**El chat del Asistente también se va.** Quien vuelve no debe recuperar conversaciones anteriores que contengan avisos, pedidos privados a Soporte o reportes. Al terminar la membresía se borran las de esa organización, también las guardadas, con sus propuestas, reportes y audios. El consumo de la organización y el cupo del día quedan. Sin esto, ninguna área publica una lectura personal.

## Pantallas

La confirmación de **Quitar de la organización** y la descripción de `users.remove@1` en el Asistente y MCP avisan que los datos privados, como las conversaciones, se borran y no se pueden recuperar. Vale también con correos administrados o baja de cuenta pendiente. **Dar de baja** conserva el historial y no muestra ese aviso.

## Contrato

Sin rutas nuevas ni cambios en OpenAPI. Lo interno:

| Pieza | Cambio |
|---|---|
| `Member.PeriodId` (`Guid?`) | `Activate` pone uno nuevo si venía de invitado o no tenía. `Deactivate` no lo toca. `Remove` lo vacía. Lleva `[NotAudited]`, como `InvitedContact` |
| `MemberRow.PeriodId` | el vigente de una persona. Lo devuelve `IMemberReader.FindByUserIdAsync` |
| `IMemberReader.ListByPeriodIdsAsync` | de varios períodos a la vez, cuáles siguen abiertos: `MemberPeriodRow`, con período, miembro, cuenta y estado. El suspendido vuelve con su estado: conserva el período y no se le avisa. El que terminó no vuelve. Una sola consulta, hasta 500 por llamada. La usan Soporte, para avisar a quienes siguen un pedido, y N2 |
| `MembershipEndContext.PeriodId` | el que terminó, para que cada módulo limpie lo suyo. Va nulo si la persona nunca entró. **Los tres lugares que quitan a alguien** lo leen antes de `Remove()`, que lo vacía, y lo pasan a `NotifyEndedAsync` |
| `AssistantMembershipEndParticipant` | nuevo, en el módulo Asistente. Borra las conversaciones de esa persona en esa organización y corta el turno en curso. La salida y la baja comparten `RemoveConversationsAsync`, que aplica por conjunto el criterio de `AssistantConversationRemover`. El aviso de fin incluye también `UserId` si se desvincula una cuenta (nulo al revocar una invitación) y el motivo de salida. En la baja de cuenta limpia solo el participante de baja, en la misma transacción. Se pide la liberación de archivos, se cierra la reserva de la grabación y se solicita detener el turno sin quitarle su fila de trabajo. La salida conserva los consumos y el cupo, sin purgar copias de otras personas. |

Vacío quiere decir «no hay período abierto». Un trabajo que se guardó con un período y ya no lo encuentra abierto no hace nada.

## Datos

| Qué | Detalle |
|---|---|
| Columna | `tenant.Members."PeriodId" uuid NULL` |
| Índice | único `(TenantId, PeriodId)` donde no es nulo: un trabajo demorado busca por ahí. Va solo, en su propia migración y con `CONCURRENTLY` |
| Partida | los miembros activos y suspendidos reciben uno al migrar. Los quitados y los invitados, no. Va en su propia migración, después de la que agrega la columna: `Members` se lee en cada pedido y no puede quedar tomada mientras se reparte. **Tiene RLS forzada,** así que recorre las organizaciones de a una, con su alcance, también las personales. Si no, no toca a nadie y no avisa |
| Ubicación (H01) | central, con su tabla. Lo operativo lo guarda como un valor, sin clave foránea. Borrar el chat al irse alguien cruza las dos bases, como ya pasa con los datos de las personas: suma sus filas `fin-de-membresia` en `StorageCrossings.txt` |
| Aislamiento | el de la tabla: filtro y RLS de siempre |
| Datos personales | no identifica a nadie fuera de su fila y se vacía con la baja. No va en la exportación |
| Volumen | una fila por miembro. Ninguna consulta nueva por pedido. El chat se borra con las mismas consultas, tenga cinco conversaciones o quinientas |

**Dos versiones conviviendo** ([0060](../../../../decisions/0060-dos-versiones-conviven.md)). La copia vieja no conoce la columna:

| Lo hace la vieja | Queda | Se arregla |
|---|---|---|
| Activa a alguien | sin período | la migración de la primera área que lo use (N1 o Soporte S1) repite el reparto. Recién ahí alguien lo lee |
| Quita a alguien, y tal vez lo vuelven a invitar | con el período viejo, aunque ya no está | el mismo reparto se lo saca. Si entra antes, la nueva le pone otro |
| Quita a alguien y lo vuelve a activar, todo durante el despliegue | con el período viejo | no importa: todavía nadie guardó nada con un período |

Por eso, si ya hay un ambiente con datos, va un despliegue antes que quien lo use. Mientras no haya producción alcanza con que esté en `main`: no ata N1 a la etapa 10. La restricción «activo o suspendido ⇔ tiene período» entra con esa primera área, en dos pasos (`NOT VALID` y después `VALIDATE`): puesta ahora, frenaría a la copia vieja. El reparto se puede repetir: le da uno a quien está activo o suspendido y no tiene, y se lo saca a todo el que no esté activo ni suspendido. No cambia el de nadie más. Sin la segunda parte, la restricción no entraría. Volver atrás no pide nada: la columna se ignora.

## Pasos

Están en el [plan](plan.md#back).

## Acciones del asistente

La [matriz completa](../../spec-parte-canales.md#matriz-por-operación) está en Canales.

| Operación | Quién | Todos los canales | Prueba |
|---|---|---|---|
| Ver o cambiar el período | nadie | no se declara: es un dato interno y no una operación | `MembershipPeriodContractTests`: no está en OpenAPI ni en `/api/me` |

## Aceptación de contrato

### AV-00F · Volver es otra etapa

**Cambio.** Agregado

**Prueba.** Invitar a Ana, que acepte, quitarla, volver a invitarla con el mismo rol y que acepte. Repetir entrando por el ingreso con la invitación pendiente.

**Resultado exigido.** El miembro y su primera fecha de ingreso son los de siempre. El período es otro. Con el primero ya no se encuentra a nadie.

### AV-00G · Suspender no corta

**Cambio.** Agregado

**Prueba.** Suspender y reactivar a Ana dos veces, desde la organización. Suspender y reactivar la organización desde Plataforma.

**Resultado exigido.** El período no cambia en ninguno de los casos.

### AV-00H · Todas las entradas y salidas

**Cambio.** Agregado

**Prueba.** Crear una organización con alta libre y con aprobación, crear el espacio personal, aceptar dos veces a la vez desde dos copias, revocar la invitación de quien nunca entró, quitar a alguien y borrar una cuenta que está en dos organizaciones.

**Resultado exigido.** Toda persona activa o suspendida tiene un período y nadie más lo tiene. Dos aceptaciones a la vez dejan uno solo. Quien nunca entró avisa su fin sin período. Los módulos reciben el que terminó. En la baja de cuenta se elimina la fila del espacio personal después del aviso.

### AV-00I · Convivencia y aislamiento

**Cambio.** Agregado

**Prueba.** Migrar una base con miembros de los cuatro estados. Con el SQL de la versión anterior, activar a uno, quitar a otro y volver a invitar a un tercero que se quitó. Correr otra vez el reparto y agregar la restricción. Buscar desde otra organización un período ajeno. Pedir juntos uno activo, uno suspendido, uno terminado y uno ajeno.

**Resultado exigido.** Nadie activo queda sin período, nadie que se fue lo conserva, nadie cambia el que tenía y la restricción entra. Desde otra organización no se ve. De los cuatro juntos vuelven los dos primeros, cada uno con su estado, en una consulta.

### AV-00J · El chat también empieza de cero

**Cambio.** Agregado

**Prueba.** Con Ana en dos organizaciones y conversaciones guardadas en las dos, una propuesta sin confirmar y un turno en curso, quitarla de una. Volver a invitarla y pedir con su dirección la conversación de antes. Mirar el consumo del mes. Repetir con quinientas conversaciones y al empezar una conversación a la vez que la salida.

**Resultado exigido.** En esa organización no queda ninguna: 404 y la lista vacía. Las de la otra siguen. El consumo de la organización no cambia y el turno no contesta después. Con quinientas, las mismas consultas. Una conversación que empieza durante la salida tampoco sobrevive. La carga de audio revalida el acceso después de esperar el bloqueo de la cuenta, antes de guardar o reservar gasto.

## Cómo se cierra

Los cinco casos en verde sobre una base con miembros de todos los estados, y la suite de aislamiento. No hay pantalla nueva que recorrer. Entra sola a `main`, antes que quien la use.

## Qué verificar al arrancar

| Qué | Qué asume esta spec |
|---|---|
| Quién llama a `Member.Activate` | los cinco lugares de «Qué leer». Uno nuevo tiene que pasar por ahí |
| Migraciones abiertas | como mucho otra. La segunda en entrar rehace la suya |
| K1 de almacenamiento | no toca `Members` |

## Decisiones tomadas

- Columna y no tabla `MembershipPeriods`, que era lo previsto: el período vigente es uno solo por miembro, así que la fila ya lo garantiza sin otra tabla ni otro bloqueo.
- El período no va en `identity.UserTenantAccesses`: esa proyección decide el acceso y no lo necesita.

## Fuera de esta etapa

- Lo que cada área guarde con el período.
- Las respuestas de formularios. Hoy quien vuelve sigue viendo las que cargó antes, en Formularios. No cambia acá.
- La marca de leído de un pendiente. Es de la cuenta y dura 90 días: si al volver sigue esperando lo mismo, figura leído. No muestra nada de antes.

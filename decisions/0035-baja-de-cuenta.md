---
title: "ADR 0035 · Baja de una cuenta"
sidebarTitle: "Baja de una cuenta"
icon: "circle-check"
---

<Info>
**Estado:** enmendada · **Programada:** sí · **Aceptada:** 2026-09-27
</Info>

## Contexto

Una persona tiene una sola cuenta con dos accesos y puede ser Dueña de organizaciones. Darse de baja no puede dejar una organización sin quien la administre, ni borrar de golpe lo que una empresa necesita conservar.

## Decisión

- **Ciclo:** la baja da 30 días de gracia: `Active → PendingDeletion → Deleted`. Pedirla exige reautenticarse. Revoca todas las sesiones, y si la persona ingresa durante la gracia se le ofrece cancelarla.
- **Baja iniciada por la plataforma:** sobre una cuenta activa, la cuenta pasa a `PendingDeletion` y la persona puede cancelar ingresando antes de la fecha. Sobre una cuenta suspendida, sigue `Suspended` con la fecha y no puede cancelar. Si la reactivan antes de la fecha, pasa a `PendingDeletion`.
- **Quién no puede darse de baja:**
  - el único Dueño de una organización **no cerrada**, incluidas las suspendidas (precisión del 2026-10-03, para la baja que pide la persona y para la que inicia la plataforma);
  - los operadores de plataforma ([0042](/decisions/0042-operadores-de-plataforma)).
- **Qué hace la eliminación:**
  - anonimiza la identidad (la fila queda);
  - borra los métodos de ingreso y el espacio personal;
  - quita las membresías;
  - anonimiza la copia en los datos compartidos;
  - conserva la auditoría.
- **Extensión:** cada módulo suma lo suyo con `IAccountDeletionParticipant`.

## Alternativas descartadas

- **Que bloqueen solo las organizaciones activas:** al reactivar una organización suspendida, nadie podría administrarla.
- **Borrar al instante:** no deja corregir un error ni cancelar.

## Consecuencias

- La baja que pide la persona hoy mira solo las organizaciones activas. Se unifica con la regla «no cerrada» en la consolidación previa a la Etapa 7 (D5), con un test que use una organización suspendida.
- Los avisos de la baja salen por `IAccountNoticeChannel`. El de la baja iniciada por la plataforma tiene dos variantes y su texto lo define el lienzo (Mensajes).
- **Copia compartida (Etapa 7):** `IConsumerBusinessShared` exige `ReplaceConsumerCopy()`. Cada entidad borra todos los datos personales copiados y conserva su resumen y su estado empresarial; repetirlo no cambia el resultado. Un marcador técnico distingue la copia borrada de un nombre que nunca se informó. El lector traduce `Legal.AccountDeletion.DeletedDisplayName`; el texto traducido no se guarda en la copia. Los datos copiados y el marcador llevan `[NotAudited]`.
- **Retención legal:** el módulo registra una política `IRetainedOnConsumerDeletion` en Application con el tipo compartido, un código de motivo y un plazo positivo. Domain no depende de ese puerto. Infrastructure comprueba que el tipo tenga una tabla compartida única en el modelo.
- **Ledger durable:** `identity.ConsumerDataRetentions` conserva sólo la clave `engagement.<tabla>`, los identificadores de la fila y sus partes, el motivo técnico, `RetainUntilUtc` y `CopyReplacedAtUtc`. El vencimiento y el motivo se fijan una vez; una política posterior no los modifica. Se conservan también los registros finalizados para que una reejecución no reprograme la obligación.
- **Purga al vencer:** el worker lista hasta 100 pendientes por corrida y procesa cada una en un scope nuevo, entrando al espacio Personal antes de abrir su UoW, aunque esté cerrado y sin membresía. Bloquea los metadatos con `FOR UPDATE SKIP LOCKED`, relee el vencimiento, reemplaza la copia y marca la finalización en el mismo commit. La lectura conserva EF/RLS `Parties` y omite sólo `SoftDelete`, para incluir copias de filas borradas lógicamente. No abre un lease adicional.
- La conducta vigente, en detalle, está en [`multitenancy.md` §3.2](/architecture/multitenancy) y en la ficha [`identidad.md`](/features/identidad).

## Enmiendas

**2026-10-03.** «No cerrada» incluye las organizaciones suspendidas, tanto en la baja que pide la persona como en la que inicia la plataforma.

**2026-10-06.** La [0045](/decisions/0045-mi-cuenta-sin-codigo-de-confirmacion) cambia el requisito para pedir la baja: alcanza con la sesión iniciada, sin reautenticarse.

**2026-12-25.** Precisiones de la ejecución y la cancelación:

- **Dónde entra:** no recorre todas las organizaciones de la instalación, solo las que tienen algo de la cuenta. Son las de sus membresías, también las quitadas, las que tienen pendiente una invitación a un correo o teléfono suyo y las que declara cada participante con `ListOrganizationsAsync`, que es obligatorio. Lo que solo puede dejar un miembro no se declara: en una organización, la fila de `tenant.Members` se conserva al quitarlo. Recorrerlas todas cumplía lo mismo, pero con muchas organizaciones la reserva vencía antes de terminar. Recorrer solo las de sus membresías dejaría sin limpiar lo que mandó como cliente.
- **La reserva** de 15 minutos se renueva con lo que confirma cada paso.
- **Las retenciones vencidas** se recorren en páginas de 100 hasta terminarlas o agotar los cinco minutos de la corrida, sin el tope de cuentas.
- **Cancelar** revoca las demás pruebas de cancelación de la cuenta. Una prueba anterior al pedido vigente no sirve.

**2026-12-26.** Ya no hay una corrida por hora. Cada baja deja su aviso para la fecha en que se cumple, y cada espacio personal, uno por cada fecha en que se cumplen sus copias retenidas ([avisos con fecha](/architecture/trabajos-de-fondo#avisos-con-fecha)). Al llegar se relee la cuenta: una baja cancelada no encuentra nada que hacer. Si algo falla, hay un intento por hora hasta que se cumpla. Donde los puntos de arriba dicen «corrida» o «worker», es ese aviso.

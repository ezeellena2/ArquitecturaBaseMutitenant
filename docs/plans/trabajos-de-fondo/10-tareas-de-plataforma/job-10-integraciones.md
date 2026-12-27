# E10 · Job 10 · Integraciones

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · El trabajo está partido desde el 26/12/2026: el aviso sale por RabbitMQ y la limpieza queda una vez por día. Falta lo que se elige desde Plataforma, parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

## Cómo funciona

- **Credenciales.** Crear o rotar una deja, en la misma transacción, un [aviso con fecha](../../../architecture/trabajos-de-fondo.md#avisos-con-fecha) para una semana antes de su vencimiento. Si ya entró en esa semana, sale enseguida. Al llegar se relee el módulo, la vigencia y la fecha, y se avisa una sola vez por vencimiento, de a 100 por aviso. El de una credencial rotada o revocada no encuentra nada. Si llega justo cuando alguien la rota, espera a que termine.
- **Con el módulo apagado** no se avisa ni se marca. Prenderlo vuelve a dejar los avisos de las credenciales vigentes.
- **La campana se calcula al leer,** con los permisos de quien mira. Lo único que puede atrasarse es el aviso en vivo. Con la organización suspendida se da por avisado igual, porque nadie puede entrar: al reactivarla, la campana lo muestra.
- **Comentarios.** `integrations.feedback-retention` los borra una vez por día, a las 03:30 UTC, con el plazo `IntegrationFeedbackRetentionDays` de Plataforma (90 días iniciales), también donde el módulo está apagado. Apagar esa limpieza no impide avisar ni prolonga la validez de una credencial.
- **Lo que creó la versión anterior y lo que se pierda con la cola** se vuelve a dejar al arrancar, una hora después y al volver RabbitMQ. También en las organizaciones suspendidas, porque reactivarlas no deja otro aviso.

Lo prueban `IntegrationCredentialExpiryNoticeTests`, `IntegrationCredentialManagementTests` e `IntegrationFeedbackTests`.

## Pendiente

1. **Panel.** Permitir cambiar el horario de la limpieza, apagarla sin plazo y reactivarla desde el [panel de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma). Advertir que se conservarán comentarios antiguos.
2. **Centro de avisos.** El aviso actual sigue hasta el relevo por el [Centro de avisos y comunicaciones](../../notificaciones/plan.md#preparación-y-dependencias-reales). Cuando la anticipación se pueda editar en Plataforma (7 días iniciales), cambiarla tiene que volver a dejar los avisos de las credenciales vigentes.

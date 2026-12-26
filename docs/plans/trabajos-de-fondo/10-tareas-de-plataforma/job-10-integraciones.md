# E10 · Job 10 · Integraciones

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

Separar las responsabilidades de `IntegrationCredentialExpiryJob`. Hasta que todas las copias distingan ambos trabajos, mantener protegido el job mixto. Evitar que dos versiones programen la misma limpieza o dupliquen el aviso.

1. **E10 · Comentarios.** Mantener `IntegrationFeedbackRetentionService` en Hangfire **una vez al día**. Conservar el horario inicial de las 03:30 UTC y el plazo independiente `IntegrationFeedbackRetentionDays` de Plataforma (90 días iniciales). Permitir cambiar el horario, apagar sin plazo y reactivar desde el [panel de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma). Advertir que se conservarán comentarios antiguos. La pausa solo afecta la limpieza.
2. **Centro de avisos · Credenciales.** Conservar el aviso actual hasta el relevo por el [Centro de avisos y comunicaciones](../../notificaciones/plan.md). Al crear o rotar una credencial, registrar en la misma transacción el aviso diferido por RabbitMQ. Calcular la fecha según la anticipación editable en Plataforma (7 días iniciales). Incluir las credenciales existentes al migrar y reprogramar por evento al cambiar el plazo o prender el módulo. La campana se calcula al leer: lo único que puede atrasarse es el aviso en vivo. Si ya entró en la ventana y sigue vigente, evaluar el aviso de inmediato. Encolar solo referencias, sin secretos.
3. **Entrega y corte.** Revalidar organización, módulo, vigencia, revocación, fecha actual de vencimiento, política y permisos de los destinatarios. Descartar entregas obsoletas y deduplicar por organización, credencial y vencimiento, incluida la marca de aviso previa. Preservar el control de acceso al usar la credencial y una única entrada en la campana. Retirar el barrido de avisos al comprobar el relevo, sin otro calendario intermedio.
4. **JP6 y Centro.** Ampliar `IntegrationFeedbackTests` e `IntegrationCredentialExpiryJobTests`. Probar pausa y reactivación de la limpieza, conservación por organización, rotación, revocación, cambio de anticipación, reentrega, dos réplicas y reversión. Verificar que apagar la limpieza no impide avisar ni prolonga la validez de una credencial.

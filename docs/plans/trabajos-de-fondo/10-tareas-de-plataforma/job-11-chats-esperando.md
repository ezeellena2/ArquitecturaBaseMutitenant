# E10 · Job 11 · Chats esperando

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Falta borrar una función en el próximo despliegue y comprobarlo en destino. Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs).

## Señales y avisos

El equipo mantiene su plazo o «No avisar». [Atención](../../../features/whatsapp-atencion.md#equipos-y-atención) describe qué cuenta como espera humana. El panel de Hangfire deja de ofrecer `whatsapp.waiting-notice` cuando ninguna copia viva declara el trabajo y se sincroniza el catálogo. No se borra el calendario de una copia anterior mientras sigue atendiendo.

| Cambio | Qué vuelve a revisar la espera |
|---|---|
| Entra un chat, cambia de equipo o se libera | Se agenda al vencimiento. El chat y la edición del plazo se coordinan para que no quede solo el plazo viejo. |
| Se activa, apaga, renueva o vence el Asistente | Se leen las habilitaciones vigentes en la base y se deja una señal para el último vencimiento si corresponde. Un evento anterior no adelanta el correo. |
| Vuelve WhatsApp o una organización suspendida | Se relee el estado actual y se vuelve a agendar lo que todavía no vence: mientras tanto, sus señales llegaron sin avisar. |
| Se verifica un correo o pasa a ser el principal, o vuelve una cuenta o integrante | Se revisa lo vencido en Plataforma y en las organizaciones activas de esa cuenta. Cada equipo vuelve a comprobar a sus integrantes. Lo que todavía no vence conserva su señal. |
| Alguien recibe un rol, o un rol o un operador suma permisos | Se revisa lo vencido: el equipo donde nadie podía atender no quedó marcado. Editar un rol no agenda otra vez lo que todavía no vence. |
| Se inicia una copia | Deja una segunda revisión a la hora, para cubrir la versión anterior, y recupera las marcas, las esperas, aun futuras, y la fecha del Asistente. Sin calendario. |

`whatsapp.recheck-waiting-notices` distribuye el trabajo desde Plataforma, por páginas de hasta cien organizaciones. `whatsapp.check-waiting-notices` verifica el equipo dentro del ámbito correspondiente. Se guarda la marca con la salida de correo. Lo reciben los integrantes que pueden atender la bandeja. Si no hay ninguno, no se marca. Cada correo se vuelve a comprobar antes de salir: organización activa, WhatsApp prendido y permiso de esa bandeja. Las señales reintentan durante un día y, al agotarse, quedan en la cola de fallidos y el registro. Una entrega incierta del correo requiere conciliación antes de reenviar.

## Corte y reversión

**El correo lleva una clave nueva.** `whatsapp.waiting.customers`, `.internal` y `.platform` dicen qué comprobar antes de mandarlo. Una versión que no las conoce rechaza ese correo y no lo reintenta, y el equipo queda marcado hasta el período siguiente. La [0060](../../../decisions/0060-dos-versiones-conviven.md) pide leer un valor nuevo un despliegue antes de escribirlo. Acá se lee y se escribe en el mismo, como excepción: todavía no hubo ningún despliegue y no hay copias anteriores. Al volver a una imagen sin estas claves, dejá salir antes los correos que esperan en la cola.

La migración `WhatsAppWaitingNoticeRoute` agrega el contrato y el descubrimiento de esperas sin alterar la ruta de los otros mensajes. Al volver atrás, la versión previa conserva su revisión cada 15 minutos y sus marcas. Revertí esa migración recién cuando no quede ninguna copia nueva: sin esa ruta, un cambio que deja la señal no se guarda. Mantener `tenant.list_whatsapp_organizations_with_due_person_waits` mientras conviva la versión anterior. Retirar las consultas anteriores con sus referencias en `StorageCrossings.txt` solo cuando ya no tengan lectores. La pérdida de colas con fechas lejanas sigue el [contrato de mensajería](../10-mensajeria/contrato-tecnico.md).

Las pruebas de referencia son `WhatsAppWaitingNoticeTests`, `WhatsAppMinuteJobsDiscoveryTests` y `WhatsAppWaitingNoticeRouteMigrationTests`. Se comprueban los avisos sin el barrido, dos consumidores, señales tempranas y repetidas, alta y regreso de destinatarios, permisos que se pierden antes de armar el correo o con el correo en la cola, cambios simultáneos, recuperación y reversión. Queda la comprobación del despliegue en destino.

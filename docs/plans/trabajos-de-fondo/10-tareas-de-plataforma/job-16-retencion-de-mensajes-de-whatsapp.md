# E10 · Job 16 · Retención de mensajes de WhatsApp

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decisión aprobada, pendiente de implementación.** Mantener `whatsapp.message-retention` en Hangfire una vez al día, inicialmente a las 03:45 UTC. Permitir cambiar hora y zona, ejecutar con confirmación y pausar hasta siete días con reactivación automática. Impedir la desactivación indefinida. Mostrar próxima ejecución, resultado, pendientes protegidos y cantidades eliminadas. Aplicar el [contrato de retención y simulación](../../despliegue/10-contrato/plan.md#retención-de-whatsapp-y-simulador-de-impacto).

## Defectos actuales

Siguen pendientes. Se resuelven antes de habilitar reducciones de plazo o la pausa.

| Defecto | Hoy |
|---|---|
| Corrida parcial | Si no llega a borrar todo lo vencido, solo queda en el log. El panel tiene que mostrarlo. |
| Agotados | Las entradas que agotaron los intentos conservan su contenido sin plazo y nadie las revisa. |

## Pasos

1. **Bandeja de revisión auditada.** Por cada entrada agotada, y antes de purgarla, registrar una sola incidencia por ámbito y operación con referencia, motivo, intentos, última fecha y estado. La bandeja permite consultar y cerrar con permiso vigente del ámbito, motivo y auditoría de operador y fecha UTC. Sin copiar el contenido ni otorgar acceso por administrar el calendario. Revalidar permisos y versión al resolver. Un resultado incierto requiere conciliación. No reenviar automáticamente ni volver a cobrar. Si falla el registro, conservar el pendiente y declarar resultado parcial.

   Al desactivar el módulo, mantener los pendientes recuperables para la reactivación por evento. Si se alcanza el plazo técnico sin poder resolverlos, derivarlos a la misma bandeja con motivo «módulo deshabilitado», sin sumar una gracia ni reiniciar la antigüedad. Separar la evidencia de revisión del contenido privado. Antes de retirar datos, comprobar cierre o consolidación, revalidar bajo bloqueo y aplicar las bajas. La mera llegada a la bandeja no autoriza destruir una respuesta procesable. Mostrar el atraso y exigir resolución auditada. Probar este recorrido antes de habilitar reducciones.
2. **Estados tardíos y deduplicación.** Antes de purgar la fila original, consolidar en el destino el dueño del mensaje y el mejor estado. Conservar la clave mínima de deduplicación por número, wamid y tipo de evento durante la ventana en que Meta puede reenviar. Contar el uso una sola vez por mensaje en el destino, no según exista la fila `delivered`. Así, un `read` tardío no cuenta dos veces la entrega ni dispara una alerta falsa de respuesta perdida, y la retención del Outbox (job 1) puede superar al plazo técnico sin perder al dueño.
3. **Costo y capacidad.** Los mensajes técnicos y los chats de las organizaciones ya van en dos tandas, cada una con su tiempo: mil organizaciones atrasadas no frenan lo técnico (`WhatsAppMessageRetentionCapacityTests`). Un único predicado SQL por tipo de dato sirve a la purga (con `LIMIT` y bloqueo) y al simulador (con `COUNT` acotado). La política vigente se valida al ejecutar. Medir la capacidad con volumen de difusiones antes de ofrecer reducciones. Sin sondeos ni lecturas por mensaje para estimar impacto.
4. **Pausa con fecha.** Aplicar la [política del job 16](../../despliegue/10-contrato/plan.md#matriz-por-tarea) con `pausedUntilUtc` y un máximo continuo de siete días. Habilitarla cuando todos los ejecutores respeten la versión persistida. El despachador omite el vencimiento automático durante la pausa, incluso tras reiniciar. La pausa demora solo el borrado físico: lectores y descargas siguen aplicando el plazo, y las bajas de datos personales no se omiten. Si no puede comprobar la política, informar fallo sin purgar. La reactivación se audita una sola vez, sin cambiar el cron ni ejecutar pasadas omitidas en bloque.
5. **Pruebas.** Ampliar `WhatsAppRetentionTests`, `WhatsAppChatRetentionCeilingTests` y `WhatsAppFlowSessionRetentionTests`. Probar:
   - descarga de chat en `Retrying` al vencer;
   - historial y descarga durante la pausa;
   - módulo apagado, reactivación antes del plazo, operación agotada o aplazada al vencer y fallo al guardar la incidencia. Verificar una única incidencia, sin datos ajenos ni reenvío, y dos operadores que intentan cerrarla a la vez.
   - pausa de 168 horas y rechazo de un segundo adicional, edición sin extender el máximo, reanudación anticipada y automática, reinicio con versión anterior y política inaccesible. Probar también la ejecución manual confirmada durante la pausa, sin cambiar la fecha de reactivación.
   - `read` tardío tras purgar `accepted` y `delivered`;
   - reactivación, bloqueos, dos réplicas y versiones;
   - fallos aislados por organización y más carga de la que entra en un día, que se informa como parcial.

   Verificar que una respuesta válida se procesa una vez, que no se borra contenido recuperable y que la simulación coincide con la limpieza sobre los mismos datos y fecha de corte. Por probar: la combinación de respuesta de Flow con media y la duplicación concreta por reenvío tardío de Meta.

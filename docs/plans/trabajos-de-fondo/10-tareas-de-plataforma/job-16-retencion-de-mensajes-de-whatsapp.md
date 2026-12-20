# E10 · Job 16 · Retención de mensajes de WhatsApp

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decisión aprobada, pendiente de implementación.** Mantener `whatsapp.message-retention` en Hangfire una vez al día, inicialmente a las 03:45 UTC. Permitir cambiar hora y zona, ejecutar con confirmación y pausar hasta siete días con reactivación automática. Impedir la desactivación indefinida. Mostrar próxima ejecución, resultado, pendientes protegidos y cantidades eliminadas. Aplicar el [contrato de retención y simulación](../../despliegue/10-contrato/plan.md#retención-de-whatsapp-y-simulador-de-impacto).

## Defectos actuales

Están en el código y siguen pendientes. Los de privacidad y protección se corrigen con el calendario actual, antes de habilitar reducciones de plazo o la pausa.

| Defecto | Hoy |
|---|---|
| Vaciado sin protección | `WhatsAppMessageRepository.ListExpiredTextAsync` no excluye filas con reserva (`LeaseId`) ni con próximo intento. La rama `MediaId` no exige que la entrada esté procesada. Recarga cada fila: unas 100 consultas extra por lote de 100. |
| Archivos de chat | `WhatsAppChatFileRepository.RemoveExpiredAsync` elige solo por antigüedad, incluidas las descargas `Pending` o `Retrying`. |
| Copia de Plataforma | `PlatformWhatsAppInboundWriter` no llama a `ClearPersonalData()` después de copiar, a diferencia de `WhatsAppOrganizationInboundWriter`. Con un plazo de chat de Plataforma menor a 90 días, el texto sigue en `identity."WhatsAppMessages"`. |
| Prellenado de sesiones abiertas | `WhatsAppChatRetentionRepository` vacía el prellenado solo por fecha de envío, aunque la sesión siga abierta. |
| Lectura después del plazo | Los lectores de chats y adjuntos (`WhatsAppConversationReader`, `WhatsAppChatFileReadService`) no aplican el plazo efectivo del chat. Si la purga se atrasa o se pausa, el historial vencido sigue visible y descargable. |
| Resultado parcial invisible | `WhatsAppMessageRetentionJob` ignora el `false` de `CleanupDrain.RunAsync`. El carril de mensajes técnicos comparte rondas con un carril por organización vencida, y con muchas organizaciones la capacidad diaria puede quedar por debajo de lo que entra. |
| Agotados | Las entradas fallidas sin reintento se borran sin revisión. `WhatsAppRetentionTests` fija esa conducta. |
| Campos residuales | Verificar al implementar: `FormNoticeName` y `Proposal` se limpian con el contenido retenido pero no figuran en la selección ni en el descubrimiento. |

## Pasos

1. **Proteger antes de borrar.** En `WhatsAppMessageRetentionService` distinguir vigencia operativa de retención. Sustituir el vaciado de pendientes del [ADR 0062](../../../decisions/0062-retencion-de-los-datos-del-ingreso.md) mediante enmienda al implementar. Preservar el contenido necesario mientras haya una reserva, reintento, trabajo recuperable, archivo pendiente de descarga, respuesta de formulario o prellenado de una sesión abierta. Revalidar bajo bloqueo, también al liberar adjuntos. Consolidar resultados en chats y difusiones antes de purgar. Retener fallos de consolidación e inciertos sin reenvío automático. Vaciar la copia de ingreso de Plataforma como la de organización. Incluir todos los campos cifrados en la selección.
2. **Bandeja de revisión auditada.** Antes de purgar una entrada agotada, registrar una sola incidencia por ámbito y operación con referencia, motivo, intentos, última fecha y estado. La bandeja permite consultar y cerrar con permiso vigente del ámbito, motivo y auditoría de operador y fecha UTC. Sin copiar el contenido ni otorgar acceso por administrar el calendario. Revalidar permisos y versión al resolver. Un resultado incierto requiere conciliación. No reenviar automáticamente ni volver a cobrar. Si falla el registro, conservar el pendiente y declarar resultado parcial.

   Al desactivar el módulo, mantener los pendientes recuperables para la reactivación por evento. Si se alcanza el plazo técnico sin poder resolverlos, derivarlos a la misma bandeja con motivo «módulo deshabilitado», sin sumar una gracia ni reiniciar la antigüedad. Separar la evidencia de revisión del contenido privado. Antes de retirar datos, comprobar cierre o consolidación y aplicar las protecciones del paso 1 y las bajas. La mera llegada a la bandeja no autoriza destruir una respuesta procesable. Mostrar el atraso y exigir resolución auditada. Probar este recorrido antes de habilitar reducciones.
3. **Estados tardíos y deduplicación.** Antes de purgar la fila original, consolidar en el destino el dueño del mensaje y el mejor estado. Conservar la clave mínima de deduplicación por número, wamid y tipo de evento durante la ventana en que Meta puede reenviar. Contar el uso una sola vez por mensaje en el destino, no según exista la fila `delivered`. Así, un `read` tardío no cuenta dos veces la entrega ni dispara una alerta falsa de respuesta perdida, y la retención del Outbox (job 1) puede superar al plazo técnico sin perder al dueño.
4. **Visibilidad separada del borrado.** Lectores, descargas y vista previa aplican el plazo efectivo del chat aunque la purga se atrase o esté pausada. La pausa demora solo el borrado físico. No omitir las bajas de datos personales.
5. **Costo y capacidad.** Reemplazar `ListExpiredTextAsync` por una operación de lote con `SKIP LOCKED` y sin recargas, o retirarla si la enmienda del ADR elimina el vaciado de pendientes. Un único predicado SQL por tipo de dato sirve a la purga (con `LIMIT` y bloqueo) y al simulador (con `COUNT` acotado). La política vigente se valida al ejecutar. Informar la corrida como parcial cuando `CleanupDrain` no termina. Borrar en lote las entradas sin Outbox que no requieren consolidación. Medir la capacidad con volumen de difusiones antes de ofrecer reducciones. Sin sondeos ni lecturas por mensaje para estimar impacto.
6. **Pausa con fecha.** Aplicar la [política del job 16](../../despliegue/10-contrato/plan.md#matriz-por-tarea) con `pausedUntilUtc` y un máximo continuo de siete días. Habilitarla cuando todos los ejecutores respeten la versión persistida. El despachador omite el vencimiento automático durante la pausa, incluso tras reiniciar. Si no puede comprobar la política, informar fallo sin purgar. La reactivación se audita una sola vez, sin cambiar el cron ni ejecutar pasadas omitidas en bloque.
7. **Pruebas.** Ampliar `WhatsAppRetentionTests`, `WhatsAppChatRetentionCeilingTests` y `WhatsAppFlowSessionRetentionTests`. Probar:
   - texto residual de Plataforma;
   - reserva activa, próximo intento futuro, media sin procesar y descarga en `Retrying`;
   - sesión abierta con prellenado y vista previa;
   - historial y descarga durante la pausa;
   - módulo apagado, reactivación antes del plazo, operación agotada o aplazada al vencer y fallo al guardar la incidencia. Verificar una única incidencia, sin datos ajenos ni reenvío, y dos operadores que intentan cerrarla a la vez.
   - pausa de 168 horas y rechazo de un segundo adicional, edición sin extender el máximo, reanudación anticipada y automática, reinicio con versión anterior y política inaccesible. Probar también la ejecución manual confirmada durante la pausa, sin cambiar la fecha de reactivación.
   - `read` tardío tras purgar `accepted` y `delivered`;
   - reactivación, bloqueos, dos réplicas y versiones;
   - fallos aislados por organización y más carga de la que entra en un día, que se informa como parcial.

   Verificar que una respuesta válida se procesa una vez, que no se borra contenido recuperable y que la simulación coincide con la limpieza sobre los mismos datos y fecha de corte. Por probar: la combinación de respuesta de Flow con media y la duplicación concreta por reenvío tardío de Meta.

# E10 · Job 16 · Retención de mensajes de WhatsApp

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decisión aprobada, pendiente de implementación.** Mantener `whatsapp.message-retention` en Hangfire una vez al día, inicialmente a las 03:45 UTC. Permitir cambiar hora y zona, ejecutar con confirmación y pausar hasta una fecha con reactivación automática. Impedir la desactivación indefinida. Mostrar próxima ejecución, resultado, pendientes protegidos y cantidades eliminadas. Aplicar el [contrato de retención y simulación](../../despliegue/10-contrato/plan.md#retención-de-whatsapp-y-simulador-de-impacto).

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
2. **Agotados y módulo apagado.** Los casos agotados se resuelven con un destino visible: un cierre auditado o una revisión. Hoy no existe bandeja para `identity."WhatsAppMessages"`, y elegir el destino es una decisión pendiente. Una entrada pospuesta porque el módulo sigue apagado no puede prolongar la retención sin límite. El criterio de cierre también es una decisión pendiente, sin plazo de gracia inventado. Hasta decidir ambos, no habilitar reducciones del plazo técnico. Definir por operación el cierre y su auditoría.
3. **Estados tardíos y deduplicación.** Antes de purgar la fila original, consolidar en el destino el dueño del mensaje y el mejor estado. Conservar la clave mínima de deduplicación por número, wamid y tipo de evento durante la ventana en que Meta puede reenviar. Contar el uso una sola vez por mensaje en el destino, no según exista la fila `delivered`. Así, un `read` tardío no cuenta dos veces la entrega ni dispara una alerta falsa de respuesta perdida, y la retención del Outbox (job 1) puede superar al plazo técnico sin perder al dueño.
4. **Visibilidad separada del borrado.** Lectores, descargas y vista previa aplican el plazo efectivo del chat aunque la purga se atrase o esté pausada. La pausa demora solo el borrado físico. No omitir las bajas de datos personales.
5. **Costo y capacidad.** Reemplazar `ListExpiredTextAsync` por una operación de lote con `SKIP LOCKED` y sin recargas, o retirarla si la enmienda del ADR elimina el vaciado de pendientes. Un único predicado SQL por tipo de dato sirve a la purga (con `LIMIT` y bloqueo) y al simulador (con `COUNT` acotado). La política vigente se valida al ejecutar. Informar la corrida como parcial cuando `CleanupDrain` no termina. Borrar en lote las entradas sin Outbox que no requieren consolidación. Medir la capacidad con volumen de difusiones antes de ofrecer reducciones. Sin sondeos ni lecturas por mensaje para estimar impacto.
6. **Pausa con fecha.** Guardar la pausa y su fecha de reactivación en la política persistida de JP3. El despachador la evalúa al empezar, sin tocar el cron. Sobrevive a reinicios y a una copia anterior, que ante la duda ejecuta la limpieza, el sentido seguro. Al vencer, se reactiva sola y queda auditada. El tope de duración de la pausa es una decisión pendiente.
7. **Pruebas.** Ampliar `WhatsAppRetentionTests`, `WhatsAppChatRetentionCeilingTests` y `WhatsAppFlowSessionRetentionTests`. Probar:
   - texto residual de Plataforma;
   - reserva activa, próximo intento futuro, media sin procesar y descarga en `Retrying`;
   - sesión abierta con prellenado y vista previa;
   - historial y descarga durante la pausa;
   - módulo apagado por largo tiempo;
   - `read` tardío tras purgar `accepted` y `delivered`;
   - reactivación, bloqueos, dos réplicas y versiones;
   - fallos aislados por organización y más carga de la que entra en un día, que se informa como parcial.

   Verificar que una respuesta válida se procesa una vez, que no se borra contenido recuperable y que la simulación coincide con la limpieza sobre los mismos datos y fecha de corte. Por probar: la combinación de respuesta de Flow con media y la duplicación concreta por reenvío tardío de Meta.

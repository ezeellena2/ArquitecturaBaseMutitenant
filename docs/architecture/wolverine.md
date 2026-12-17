# Wolverine · Mensajes y reintentos

**¿Qué pasó después de guardar?** Publicar un formulario o recibir un adjunto puede dejar trabajo pendiente. Wolverine conserva el mensaje y lo entrega al consumidor correspondiente. La pantalla puede haber aceptado la solicitud mientras el resultado todavía está en preparación.

Este recorrido corresponde al perfil manual y al drenaje de entregas anteriores. En el arranque habitual de Aspire, Wolverine y su muestreo de errores están apagados. Si la API detecta pendientes históricos o una reversión, el arranque se interrumpe y requiere `FileDispatch__DrainLegacy=true` para procesarlos. En el [AppHost local con RabbitMQ](../despliegue/base-de-datos.md#arranque-de-la-cola-de-archivos-en-aspire) se debe comprobar también `dispatch.routes` y el historial de ambos transportes. La ruta actual solo indica dónde se guardan las altas nuevas. Una reversión puede dejar avisos anteriores por procesar en RabbitMQ. El [inventario de arranque](../despliegue/base-de-datos.md#escuchas-de-wolverine-y-reversión-en-el-corte-local) permite retirar las diez escuchas de negocio. Los disparos históricos de WhatsApp, incluidos los cierres diferidos, mantienen su escucha hasta el drenaje y un nuevo arranque. Para Archivos también se comprueban las bajas recuperables sin historial de RabbitMQ, aunque no quede un sobre visible. Si una sigue activa, revisá la ruta, los sobres programados y las bandejas compartidas antes de reiniciar. Conservá los datos de los dos transportes.

## 1. Desde el cambio hasta el resultado

1. El servicio guarda el cambio y encola con `IMessageQueue` dentro de la misma transacción. El sobre lleva identificadores y datos de control. El contenido del archivo queda fuera del mensaje.
2. Si se revierte la transacción, se descarta el sobre. Si se confirma, queda persistido en PostgreSQL. Después del commit se despacha. Si la copia se cae en el medio, la recuperación de durabilidad puede retomarlo.
3. El tipo de mensaje determina la cola, los plazos y los reintentos. Consultá el [inventario de mensajes](trabajos-de-fondo.md#2-mensajes) para encontrar el nombre exacto.
4. El consumidor trabaja en el alcance declarado, vuelve a leer el estado vigente y procesa lo pendiente. Una entrega repetida tiene que reconocer el trabajo ya hecho. La cola por sí sola no garantiza que un efecto externo ocurra una sola vez.

## 2. Qué mirar cuando algo tarda

| Síntoma | Comprobación |
|---|---|
| La pantalla muestra un proceso pendiente | Confirmá que se guardó y que el consumidor de esa cola está habilitado. Compará la antigüedad del pendiente con la actividad de la cola. |
| Un intento falló | Revisá la política declarada para ese tipo. Un fallo transitorio puede tener reintentos diferidos. Un fallo permanente va a la cola de errores. |
| Se agotaron los intentos | Buscá el tipo y la hora en la telemetría de Wolverine y en la cola de errores según la [guía de operación](../despliegue/salud-y-ops.md#el-tablero-opshangfire). Conservá el identificador de seguimiento. Evitá reinsertar mensajes a mano. |
| El proceso terminó pero el aviso no llegó | Separá el estado del negocio del estado del envío. El registro de envíos de correo y WhatsApp y el sobre que pide procesarlo cumplen funciones distintas. Comprobá la entrega antes de volver a enviar. |

El tablero de Hangfire muestra las corridas por reloj. Para una publicación, por ejemplo, buscá `forms.execute-publication` en la cola `forms`. No esperes una fila por formulario en ese tablero.

## 3. Un turno de descarga

Si una organización recibe muchas fotos juntas, `whatsapp.download-chat-media` le da un turno en la cola `whatsapp`. El consumidor toma archivos pendientes de esa organización. Deja de tomar nuevos cuando alcanza cinco archivos o el presupuesto de veinte segundos. Ese presupuesto controla cuándo empezar el siguiente archivo, no la duración exacta de una descarga ya iniciada.

Si queda trabajo, puede continuar en otro turno. Un archivo que debe reintentarse guarda su próximo intento. En el perfil local el arranque recupera pendientes. En el perfil anterior, si se pierde el turno completo, interviene el [rescate periódico de Hangfire](hangfire.md#3-ejemplo-de-diagnóstico-con-un-adjunto). El reparto por organización se verifica para este flujo y depende de la declaración de cada mensaje.

## 4. Referencias para desarrollo

- [Cómo definir un mensaje](../rules/trabajos-de-fondo.md) y [criterio de reparto por organización](../decisions/0080-turno-por-organizacion-en-las-colas.md).
- En `Infrastructure/Queues`, consultá `QueuesRegistration`, `QueuedMessageCatalog` y `OrganizationTurnConsumer`. El tamaño y la duración del turno se declaran en `WhatsAppQueuedMessageContributor`.

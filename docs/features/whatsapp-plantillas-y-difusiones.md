# Plantillas y difusiones

**Revisado:** 2026-12-13

Cubre las plantillas de Meta de cada organización y de Plataforma y las difusiones a los contactos que aceptan promociones. Lo común del módulo (rutas, permisos y puertos) está en el [resumen](whatsapp.md).

## Plantillas

- La organización crea Utility o Marketing y se mandan a Meta en la cuenta de cada número vigente; sin uno, 409 `WhatsApp.Template.NumberRequired`. El nombre de Meta sale del visible (minúsculas, sin acentos, con guiones bajos) y es único por organización (`WhatsApp.Template.NameTaken`).
- Una Marketing lleva el botón «No recibir más» en su idioma. La plantilla guarda si se creó con el botón y el envío decide por eso, no por la categoría que Meta le ponga después: una Utility que Meta pasó a Marketing sale sin botón en un chat y no sirve para difusiones.
- Lo que Meta dice de cada plantilla por cuenta vive en `identity.WhatsAppTemplateStates`: lo escriben la creación, los webhooks de estado y categoría y `WhatsAppTemplateSyncJob` (una sola copia por hora, una transacción por cuenta), que además crea las que le falten a una cuenta vigente y trae las del sistema. Una plantilla queda rechazada si alguna cuenta la rechazó, pausada si alguna la pausó y aprobada solo si la aprobaron todas.
- Borrarla la quita de Meta; si una cuenta falla queda `PendingDeletion` y la sincronización reintenta. Un estado que la app no emitió (`IsUnowned`) nunca aprueba una plantilla propia.
- Plataforma ve «Para consultas» (solo Utility) y «Del sistema», solo de lectura. El inventario y los textos para cargar en Meta están en [plantillas del sistema](../operations/whatsapp-plantillas.md).
- Una plantilla con encabezado de documento PDF se crea solo con `WhatsApp:EnableDocumentTemplateCreation` (`WhatsAppTemplateDocumentUpload`).

## Difusiones

- **Crear y estimar:** solo con una Marketing aprobada creada con el botón (si no, 409 `WhatsApp.Broadcast.TemplateWithoutUnsubscribe`) que algún número conectado pueda mandar, y solo a los contactos que aceptan promociones, todos o los de una etiqueta (`WhatsApp.Broadcast.NoRecipients`). La estimación usa la tarifa vigente del país de cada número (`WhatsAppCostResolver`, redondeado a la moneda); sin tarifa, la de respaldo. Los destinatarios se fijan al crearla.
- **Cómo sale:** una señal de Wolverine la dispara a su hora, con `WhatsAppBroadcastJob` de respaldo. El despacho (`WhatsAppBroadcastDispatchService`) la manda en tandas respetando el tope de Meta por 24 horas y vuelve a mirar el consentimiento. Cada mensaje recibe su segundo de salida (80 por segundo, 20 en coexistencia, `WhatsAppFeature`) y, al mandar, un contador compartido por número (`WhatsAppBroadcastPacer`, Redis con respaldo en `platform.RateLimitCounters`) posterga sin gastar intento lo que se pase. Las respuestas, los códigos y los avisos no pasan por ese contador.
- **Baja:** el botón `bot.unsubscribe` o un mensaje que es solo una frase de baja («baja», «stop», «no recibir más»…, sin importar mayúsculas, acentos ni signos de los bordes, `WhatsAppOptOutPolicy`) dan de baja al contacto y al destinatario; escribir en los 7 días siguientes cuenta como respuesta.
- **Pausa:** si el número pide reconectar, está restringido, no tiene medio de pago o dejó de estar disponible, la difusión queda `Paused` con su motivo y lo que estaba en la cola vuelve a pendiente; `WhatsAppCloudClient` no manda un mensaje de una difusión pausada o cancelada. Si Meta no devuelve el tope, la difusión espera a la vuelta siguiente; a la tercera vuelta seguida queda pausada con `ChannelUnavailable` (`WhatsAppBroadcastLimitGuard`; ese contador es de cada copia, distinto del de ritmo).
- **Reanudar** (`POST …/broadcasts/{id}/resume`, con versión) la devuelve a `Sending` solo si la plantilla sigue aprobada y hay un número que la mande (`WhatsApp.Broadcast.NotPaused` si no estaba en pausa). **Cancelar** vale programada o en pausa (`WhatsApp.Broadcast.NotCancellable`); lo que queda en la cola lo retira la vuelta siguiente.
- **Módulo apagado:** la difusión queda en pausa, sin cancelarse; el trabajo retira de la cola lo que no salió (`IOutbox.WithdrawAsync`) y, al prenderlo, sigue sola mirando otra vez el consentimiento y el tope.
- El estado de cada destinatario sale del envío: Mandado, Entregado, Leído, Respondió, Se dio de baja, No llegó o Sin confirmar (que se cuenta aparte en `uncertain` y no se revisa).

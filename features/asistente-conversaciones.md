---
title: "Conversaciones"
icon: "history"
description: "Qué se guarda y por cuánto tiempo."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/asistente/conversaciones) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Los adjuntos y la exportación, la retención y las bajas de conversaciones y cuentas, y la privacidad del contexto histórico. Lo común del módulo (accesos, rutas y errores) está en el [resumen](/features/asistente).

## Adjuntos y exportación

**Cómo se sube un adjunto:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La persona elige un archivo"] --> B["Se miran el cupo y el tope antes de leerlo"]
  B -->|"No alcanza"| C["Se rechaza"]
  B -->|"Alcanza"| D["Se comprueban el tipo real y el tamaño"]
  D -->|"No sirve"| C
  D -->|"Sirve"| E["Se guarda privado, todavía sin mensaje"]
  E -->|"La persona manda el mensaje"| F["Queda unido al mensaje"]
  E -->|"La persona lo quita o 24 h"| G["Se borra"]
```

- **Subir** verifica la firma (PNG, JPEG, WebP, PDF; en Empresa, además DOCX, XLSX y CSV para armar) y el tamaño real, hasta `MaxAttachmentBytes` y `MaxAttachments` por mensaje (`AssistantTechnicalLimits`). El archivo va al almacén del núcleo ([Archivos](/rules/archivos)), privado y sin URL pública.
- **El lugar de subida** (`[AssistantUploadSlot]`, `AssistantUploadOptions`) no gasta la cuota de conversación: un lugar por persona y una cola corta por copia en la que una organización ocupa pocos lugares, con plazo para el cuerpo. Da `Assistant.Attachment.UploadBusy`, `UploadQueueFull` o `UploadTimedOut`.
- **Pendientes:** una conversación acepta hasta `MaxUnboundAttachmentsPerConversation` adjuntos sin mensaje subidos en la ventana `UnboundAttachmentWindow` (`Assistant.Attachment.TooManyPending`); los que quedan sin mensaje pasado `UnboundAttachmentLifetime` los borra la retención.
- **El contexto** (`AssistantTurnContextGuard`) mide el pedido entero antes de cada llamada que se cobra: las imágenes por sus dimensiones reales y los PDF por páginas y flujos, leídos de sus bytes sin abrirlos con una librería; un PDF cifrado o con filtros que no se pueden medir no entra. Si la conversación y sus adjuntos no entran: `Assistant.Provider.ContextTooLarge`, sin llamar al proveedor. Lo que trae una herramienta [no corta la respuesta](/features/asistente-turnos#lo-que-no-entra-en-un-pedido).
- **Exportar** arma Markdown UTF-8 o un PDF A4 con el generador común, solo con los mensajes de la persona y del asistente: sin herramientas, claves ni bytes de adjuntos. Corre local, fuera de la cuota del modelo.

## Conversaciones, retención y bajas

**Cómo se guarda, se borra y vence una conversación:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  N["La persona empieza una conversación"] --> A["Conversación sin guardar"]
  A -->|"La persona toca Guardar"| B["Guardada: no vence"]
  B -->|"Dejar de guardar"| A
  A -->|"Vence o la persona la borra"| C["Se borra con sus mensajes y adjuntos"]
  B -->|"La persona la borra"| C
```

- **Fin de la membresía.** Al quitar a una persona se interrumpe su turno y se borran en conjunto las conversaciones de esa organización, incluidas las guardadas, sus propuestas, reportes, adjuntos, audios y copias de respuesta. Se solicita liberar los archivos y se cierra la reserva de audio pendiente. El turno conserva el trabajo para cerrar su gasto. Se mantienen el consumo y el cupo diario. Desactivar y reactivar conserva el historial. Al borrar la cuenta, el participante de baja hace la limpieza completa en la misma transacción. Lo prueba `AssistantMembershipEndTests`.
- **La retención** (`AssistantRetentionJob`) borra las conversaciones sin actividad pasado el plazo global, también con el módulo apagado, salvo las guardadas. Toma el lock de la conversación y relee si se guardó; leer no renueva la actividad. Al cumplirse el plazo sale de la lista, aunque la limpieza todavía no haya pasado. Por su enlace se sigue leyendo mientras no se borró, y guardarla o escribirle la recupera. Dejar de guardar una no cuenta como actividad: si ya pasó el plazo, la borra la limpieza siguiente. Corre una vez por día.
- **Borrar** una conversación cancela su turno y purga en la misma operación mensajes, adjuntos, audios y lecturas.
- **Los archivos** de lo que se borra, por una persona, por la retención o por una baja, salen del almacén apenas se confirma (`DeleteReleasedAssistantFiles`, por RabbitMQ). Van de a 100 por aviso, y unos pocos que no se pueden borrar no traban a los demás. Si el almacén falla se reintenta durante un día. La limpieza diaria vuelve a pedir lo que haya quedado.
- **El título automático y la actividad** van en una fila aparte, así completar un turno no le da un 409 a quien está renombrando.
- **La repetición de un pedido** (idempotencia) permite recuperar la copia durante 24 horas desde su creación. Al retomar la entrega de un turno terminado se comprueban la vigencia y los permisos antes de devolver su contenido. Al cumplirse el plazo la copia deja de poder leerse, aunque la limpieza física siga pendiente. `AssistantSnapshotRetentionJob` vacía el contenido de la operación y conserva el vínculo técnico para que la misma clave no repita el efecto.
- **Una cuenta borrada** citada en una conversación (`AssistantConversationReadPolicy.InspectAllSubjectsAsync`): sin guardar, la conversación desaparece y responde 404 `Assistant.Conversation.NotFound`; guardada, queda legible y exportable con `hasDeletedAccount`, de solo lectura, y la exportación reemplaza su nombre por «[Cuenta borrada]».
- **Los enlaces** de un mensaje (`AssistantLink`) son de una lista cerrada de pantallas; el historial descarta, al leer, los que la persona ya no puede abrir, sin dejar de mostrar la conversación.
- **La baja de la cuenta** borra también las guardadas y conserva solo la contabilidad agregada, desvinculada de la persona. Vacía además las copias de repetición de otras personas que la citan, también en una organización donde nunca fue miembro.
- **A quién se nombró:** además de `SubjectUserIds`, cada mensaje guarda `SubjectMemberIds`, para quien tiene una invitación y todavía no una cuenta, y los textos con que cada área la nombró (`SubjectLabelsJson`, desde `CapabilitySubject`).
- **Solo una baja bloquea.** Borrar la cuenta hace lo de arriba también con quien no había aceptado su invitación: la baja la cierra con el motivo `AccountDeleted`. Revocar una invitación, o purgar una vencida, no es una baja: la conversación sigue, guardada o no, y solo la exportación deja de nombrar a quien no tenía cuenta, con «[Persona invitada]». Quien la tiene queda invitado y se lo tapa recién si la borra. **Límite:** si después esa persona borra su cuenta, la conversación tampoco se bloquea, porque la organización conserva el correo de su última invitación cerrada ([0062](/decisions/0062-retencion-de-los-datos-del-ingreso)). Lo prueba `AssistantEndedInvitationTests`.
- **Una lectura que muestra a quien ya se dio de baja** (la auditoría, el uso por persona, las cuentas, los dueños y la seguridad de Plataforma) la entrega sin su nombre y sin anotarla. Lo dice el lector con un dato interno: anotarla cortaría la respuesta entera. El control al guardar (`BindSubjectsAsync`) queda para la baja que empieza justo en el medio. Lo prueba `AssistantDeletedAccountReadTests`.
- **Contexto de pantalla:** los mensajes de usuario pueden registrar `ContextJson` (`screen`, `record`, `filtered`, `unsaved`); la exportación muestra la pantalla origen (`Desde …`). Las respuestas guardan `Sources` (enlaces «Ver…») que se filtran al leer según los permisos vigentes.

## Privacidad del contexto histórico

- Cada mensaje del asistente guarda, en una tabla privada, las cuentas que citan sus lecturas (`SubjectUserIds`) y si se conocen (`PrivacySubjectsKnown`). Las registra la consulta rápida, el turno, la propuesta o el reporte; nunca se deducen buscando nombres en el texto.
- Antes de reservar y al tomar el turno se revalidan esas cuentas sobre los mensajes admitidos (`ContextMessageIds`). Una cuenta con la baja empezada, ausente o sin origen verificable rechaza el envío con `Assistant.Conversation.NotFound`, sin llamar al proveedor ni cobrar.
- Un mensaje viejo sin sujetos conocidos no puede alimentar al modelo.

---

*Revisado el 27/12/2026.*

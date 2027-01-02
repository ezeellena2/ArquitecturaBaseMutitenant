---
title: "Privacidad"
icon: "lock"
description: "Qué se cifra, qué se borra y quién puede leer."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/whatsapp/index) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Cubre el vínculo de un chat con la cuenta de la persona, la baja de la cuenta, el contenido cifrado y la retención. Lo común del módulo (rutas, permisos y puertos) está en el [resumen](/features/whatsapp).

## Vínculos y privacidad

**Cómo se vincula y se desvincula un chat con la cuenta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Escribe desde el teléfono verificado de su cuenta"] --> B["«Sin vincular»"]
  B -->|"Bot, o código en Mi cuenta"| C["«Vinculado»: la persona ve los mensajes"]
  C -->|"«Desvincular»: borra copias"| B
  C -->|"Quita ese teléfono"| D["Se borra el vínculo"]
```

- **Vínculo con la cuenta** (`engagement.WhatsAppConversationLinks`, dato compartido con RLS de partes): un mensaje desde el teléfono verificado de una cuenta crea un vínculo `Unlinked`. Se pasa a `Linked` con el botón `bot.link` del bot («Ofrecer vincular su cuenta», una vez por titular del número) o desde Mi cuenta con un código al número de ese chat (`me/whatsapp/chats/{linkId}/code` y `/link`, que comparte el cupo de códigos). Desvincular vuelve a `Unlinked` y borra las copias.
- Solo un `Linked` copia a `engagement.WhatsAppLinkedMessages` lo que escribe la persona, lo que responde la organización y el bot (nunca notas ni autor), y solo mientras el número siga verificado en esa cuenta: un número reciclado no suma nada. La persona lo lee en «Mensajes»; es también la fuente `whatsapp` de `IConsumerInteractionSource`. Mi cuenta muestra hasta cuándo le llegan avisos (`noticesUntilUtc`, último mensaje más 24 h).
- `WhatsAppPhoneLinkObserver` (puerto `IPhoneLinkObserver`) recibe el teléfono ya verificado y vincula solo un contacto libre o el propio; quitar el teléfono en Mi cuenta borra los vínculos de ese número y esa cuenta (`WhatsAppContactRemover.RemoveMethodAsync`).
- **Baja de la cuenta** (`WhatsAppAccountDeletionParticipant`): en cada organización sus respuestas, notas y revisiones quedan sin autor y sus chats tomados quedan sin tomar; en su espacio personal se borran sus vínculos y copias; en el paso global se retiran sus contactos propios y su nombre sale de las consultas de Plataforma. La ubicación o la tarjeta que mandó como cliente, en un mensaje o en un formulario sin terminar, se borra en cada organización que la recibió, aunque nunca haya sido miembro. Una respuesta de formulario que seguía en la cola se cierra sin guardarse. `OriginalUserId` y `OriginalMethodId` quedan como ids técnicos.
- **Contenido cifrado** ([ADR 0065](/decisions/0065-contenido-del-chat-cifrado)): el texto de los mensajes, notas, lo que dijo el bot, los valores de plantillas y la vista previa se guardan en `bytea` cifrados por `WhatsAppChatContentConverter`, atados a la organización (o con su propósito en `platform` y `engagement`). Quedan en claro el nombre y el número del contacto, el autor, las etiquetas y el consentimiento. El contenido no se busca, ordena ni compara en SQL; lo que el anillo ya no abre se lee vacío.
- **Retención:** el contenido de los chats vence con el plazo de su dueño: la organización lo elige en su Configuración de WhatsApp (de 1 día al máximo de Plataforma, `WhatsAppSettingsLimits`), y Plataforma, el de su número y ese máximo. Un mensaje vencido queda como hecho sin contenido. `WhatsAppMessageRetentionJob` (una vez por día) purga cada organización en su alcance con `TenantJobRunner` y los chats de Plataforma en lotes `SKIP LOCKED`; una organización que falla no frena a las demás. Apagar el módulo no borra nada.
- La copia técnica `identity.WhatsAppMessages` se borra entera a los 90 días de recibida, una vez terminada, después de pasar el estado final de cada envío a sus chats y difusiones; lo que la cola todavía procesa conserva la fila sin texto. El outbox borra cada envío a los 30 días de terminado ([ADR 0062](/decisions/0062-retencion-de-los-datos-del-ingreso)).
- La exportación de datos de una persona es planeada (E10); su inventario es el de [datos personales](/rules/datos-personales).

---

*Revisado el 13/12/2026.*

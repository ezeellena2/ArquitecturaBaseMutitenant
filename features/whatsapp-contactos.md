---
title: "Contactos"
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/whatsapp/contactos) · [Recorridos de QA](/manual/pruebas/index)</Tip>

**Revisado:** 2026-12-13

Cubre los contactos de una organización, su importación y «Cargar teléfonos», que invita por WhatsApp. Lo común del módulo (rutas, permisos y puertos) está en el [resumen](/features/whatsapp).

## Contactos

- Cada contacto guarda nombre, etiquetas (hasta `WhatsAppFeature.MaxContactTags`), número y consentimiento de promociones con su origen (`Bot`, `Import`, `Manual`, `Unsubscribe`) y fecha. «Atender clientes» los ve, los edita con versión y cambia el consentimiento a mano; una baja solo la deshace la persona.
- Un contacto sin nombre toma el de su perfil de WhatsApp una sola vez, al pasar a la organización; el nombre del perfil se guarda cifrado.
- La lista filtra por etiqueta y consentimiento y busca por nombre y número. La ficha lista sus conversaciones y las difusiones que le salieron.
- **Importar** (.xlsx, o .csv en UTF-8 separado por coma, punto y coma o tabulación) reconoce las columnas por su encabezado en cualquier cultura habilitada (`SpreadsheetHeaderNormalizer`), interpreta el teléfono con el país de la organización y se revisa antes sin guardar (`import/preview`). Cada fila rechazada lleva su número y su motivo (`WhatsApp.Import.Reason.*`). Sin «Sí» queda «Sin respuesta»; importar no deshace una baja.
- Los topes del archivo son los del escáner común de planillas (`SpreadsheetScanner`) y las filas, `WhatsAppFeature.MaxImportRows`; pasado uno, 400 `WhatsApp.Import.InvalidFile` o `WhatsApp.Import.TooManyRows`.
- El alta de contactos de una organización se serializa con un lock por organización, y la entrada y la importación bloquean la fila que actualizan.

## Cargar teléfonos

- `phone-imports/preview` decide por fila, sin guardar: un teléfono verificado de un miembro activo «ya es miembro»; uno inactivo, inválido, repetido o de un país no habilitado no se carga; cualquier otro se invita. Un número con cuenta que no es miembro se ve igual que uno sin cuenta.
- `phone-imports` invita en una transacción con la plantilla `invitacion_organizacion`, la empresa y los roles elegidos (los roles van solo con empresa); una invitación pendiente de ese teléfono se reemplaza. Pide `consentConfirmed: true` (400 `WhatsApp.PhoneImport.ConsentRequired`) y guarda quién lo confirmó y cuándo.
- Sin el número de Plataforma o sin su medio de pago responde 503 `Invitations.Invitation.ChannelUnavailable`. El pedido admite hasta `WhatsAppFeature.MaxPhoneImport` teléfonos.
- Las invitaciones por WhatsApp tienen dos topes de 24 horas móviles, por organización y de toda la plataforma (`WhatsAppQuotaOptions`, contados en `identity.MessageQuotaBuckets` por `WhatsAppPhoneImportQuotaGuard`): si no entra, 429 `WhatsApp.PhoneImport.DailyLimit` con `retryAfter`; una carga mayor que el menor de los dos, 400 `WhatsApp.PhoneImport.TooManyInvitations`. Reenviar una invitación por WhatsApp desde Usuarios o una empresa cuenta igual (`IInvitationAdmission`). Cuándo subirlos: [WhatsApp y Meta](/despliegue/whatsapp-y-meta).

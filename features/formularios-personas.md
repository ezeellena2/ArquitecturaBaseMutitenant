---
title: "Datos de personas"
sidebarTitle: "Datos de las personas"
icon: "contact"
description: "Qué se guarda de quien responde."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/formularios/datos-de-las-personas) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Los datos que la organización carga de cada miembro y los filtros por destinatario que limitan las opciones de una pregunta con esos datos. Lo común del módulo (rutas, permisos, carpetas y tests) está en el [resumen](/features/formularios).

## Datos de las personas y filtros por destinatario

- Un dato de las personas es de texto o de un catálogo a mano activo, con una clave que no cambia; el tope por organización da `Forms.PersonData.TooMany`, también al reactivar.
- Un dato que filtra una pregunta del borrador o de la versión activa no cambia de tipo ni de fuente ni se da de baja (`Forms.PersonData.InUse`, que nombra las preguntas solo a quien tiene `forms.read`).
- Cambiar tipo o fuente de un dato con valores pide confirmar cuántas personas los pierden (`ValueRemovalNotConfirmed`, con `count`). `FormPersonDataEditor` bloquea las definiciones, el dato y su catálogo fuente antes de leer.
- Los valores van en una fila por persona (`FormPersonDataValues`, jsonb) que `FormPersonDataValueEditor` carga por delta. Guardar sin cambios no escribe ni audita. Son datos de la organización y del miembro, nunca de la cuenta.
- Cuando termina una membresía, `FormsMembershipEndParticipant` borra su fila ([Organizaciones y empresas](/features/organizaciones)).
- **Tener un valor cargado evita que la persona salga sola.** `FormsMembershipRetentionParticipant` conserva a quien no entró y tiene la invitación vencida hace más del plazo, también con el módulo apagado ([ADR 0062](/decisions/0062-retencion-de-los-datos-del-ingreso)). Cuenta el valor de un dato dado de baja, que se guarda por si vuelve. No cuenta la fila sin valores que queda al vaciarlos.
- La purga toma el mismo bloqueo de la persona que quien carga sus valores. Si el valor se guardó primero, la persona se queda. Si la purga llegó primero, cargarlo responde 404 `Forms.PersonData.MemberNotFound` y no se guarda nada. Lo prueba `FormsMembershipEndTests`.
- **Filtros por destinatario:** un campo de papel Filtro limita las opciones de una pregunta con un valor fijo o con el dato de quien la recibe (`recipientFilters`, `FormRecipientFilterPolicy`).
- Al mandar, `FormOfferBuilder` arma la oferta en SQL con los datos del miembro real. Un filtro que dejó de funcionar frena el envío (`Forms.Offer.RecipientDataMissing`, `FilterUnavailable`, `NotForCustomers`); nunca se saltea ni manda la lista entera.
- Al publicar avisan `MaxOptionsPerRecipient`, `NoOptionsForRecipients` y `PeopleWithoutData`. «Como si lo recibiera» (`POST catalogs/{id}/offer-previews`) y `offer-maximums` cuentan con los filtros sin guardar, sin escribir ni bloquear.
- La persona de ejemplo cuenta solo para quien ya ve los datos de las personas (`FormCatalogFiltersPolicy.CanReadPersonDataAsync`); los demás ven la vista oficial.

---

*Revisado el 25/12/2026.*

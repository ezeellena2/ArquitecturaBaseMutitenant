---
title: "Reglas y aprobaciones"
icon: "git-branch"
description: "Qué pasa después de una respuesta."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/formularios/aprobar) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Lo que pasa después de una respuesta: las reglas y sus ejecuciones, la aprobación de un nivel y el comprobante en PDF. Lo común del módulo (rutas, permisos, carpetas y tests) está en el [resumen](/features/formularios).

## Reglas, aprobaciones y comprobantes

**Cómo se aprueba una respuesta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega una respuesta que pide aprobación"] -->|"Nadie del rol puede decidir"| E["Queda por resolver, y se reintenta"]
  A -->|"Hay quién"| B["Queda «Por aprobar»"]
  B -->|"Aprueba"| C["Aprobada"]
  B -->|"Rechaza"| D["Rechazada, con motivo si se pide"]
  B -->|"Otro decidió antes"| X["409: vale la primera decisión"]
```

- Las reglas se guardan por revisión, aparte del diseño, y se aplican sin volver a publicar; una respuesta conserva la revisión con la que se creó. Los topes son de `FormRuleSet` y `FormPdfDesignPolicy`.
- Las ejecuciones se guardan con la respuesta y las toma el turno de la organización (mensaje `ExecuteFormAction` en la cola `forms`, [ADR 0080](/decisions/0080-turno-por-organizacion-en-las-colas)); `FormActionSafetyNetParticipant` rescata turnos perdidos. Lo incierto se reconsulta y una acción trabada avisa.
- Un rol sin personas que puedan decidir deja la acción `RoleWithoutMembers`, por resolver y con reintento; quien dejó el rol queda `NoLongerInRole` sin frenar a los demás.
- Citar respuestas, adjuntar el PDF o tomar de la respuesta el correo de destino requiere además `formrecords.read`.
- **Aprobación** de un nivel: una sola tarea abierta por respuesta (índice único); decidir a la vez da 409. La tarea sella «Puede decidir quien cargó» y «Exigir motivo al rechazar», y decidir valida versión, permiso y rol en la misma transacción que registra quién decidió. «Por aprobar» sale de `FormApprovalQueueService`.
- Con «Puede decidir quien cargó» apagada, se excluye a quien respondió, a quien pasó el documento y a todas las personas que corrigieron la respuesta, aunque otra haya hecho la última corrección. La apertura, el reintento, la cola, los contadores personales, los avisos, los botones y la decisión usan la misma cadena de revisiones de la organización y el formulario. Si está prendida, siguen siendo obligatorios el rol y el permiso. Lo comprueba `FormActionExecutionTests.Earlier_correctors_follow_the_sealed_rule_on_both_copies`.
- **PDF:** el diseño tiene su propia revisión (`pdf-design`); cada copia es fija, por idioma, con su vínculo privado (`forms:pdf`). Los correos usan la cola de salida, y los avisos por WhatsApp van por `IStructuredRecordActionChannel` ([WhatsApp](/features/whatsapp)).

---

*Revisado el 28/12/2026.*

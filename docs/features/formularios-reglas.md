# Reglas y aprobaciones

**Revisado:** 2026-12-13

Lo que pasa después de una respuesta: las reglas y sus ejecuciones, la aprobación de un nivel y el comprobante en PDF. Lo común del módulo (rutas, permisos, carpetas y tests) está en el [resumen](formularios.md).

## Reglas, aprobaciones y comprobantes

**Cómo se aprueba una respuesta:**

```mermaid
flowchart TD
  A["Llega una respuesta que pide aprobación"] -->|"Nadie del rol puede decidir"| E["Queda por resolver, y se reintenta"]
  A -->|"Hay quién"| B["Queda «Por aprobar»"]
  B -->|"Aprueba"| C["Aprobada"]
  B -->|"Rechaza"| D["Rechazada, con motivo si se pide"]
  B -->|"Otro decidió antes"| X["409: vale la primera decisión"]
```

- Las reglas se guardan por revisión, aparte del diseño, y se aplican sin volver a publicar; una respuesta conserva la revisión con la que se creó. Los topes son de `FormRuleSet` y `FormPdfDesignPolicy`.
- Las ejecuciones se guardan con la respuesta y las toma el turno de la organización (mensaje `ExecuteFormAction` en la cola `forms`, [ADR 0080](../decisions/0080-turno-por-organizacion-en-las-colas.md)); `FormActionSafetyNetParticipant` rescata turnos perdidos. Lo incierto se reconsulta y una acción trabada avisa.
- Un rol sin personas que puedan decidir deja la acción `RoleWithoutMembers`, por resolver y con reintento; quien dejó el rol queda `NoLongerInRole` sin frenar a los demás.
- Citar respuestas, adjuntar el PDF o tomar de la respuesta el correo de destino requiere además `formrecords.read`.
- **Aprobación** de un nivel: una sola tarea abierta por respuesta (índice único); decidir a la vez da 409. La tarea sella «Puede decidir quien cargó» y «Exigir motivo al rechazar», y decidir valida versión, permiso y rol en la misma transacción que registra quién decidió. «Por aprobar» sale de `FormApprovalQueueService`.
- **PDF:** el diseño tiene su propia revisión (`pdf-design`); cada copia es fija, por idioma, con su vínculo privado (`forms:pdf`). Los correos usan la cola de salida, y los avisos por WhatsApp van por `IStructuredRecordActionChannel` ([WhatsApp](whatsapp.md)).

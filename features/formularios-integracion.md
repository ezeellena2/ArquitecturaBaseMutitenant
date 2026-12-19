---
title: "Integración"
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/formularios/index) · [Recorridos de QA](/manual/pruebas/index)</Tip>

**Revisado:** 2026-12-13

Cómo se enchufa el módulo con el resto: las acciones del Asistente, los datasets de reportes, MCP, los puertos neutrales con el núcleo y el retiro de datos. Lo común del módulo (rutas, permisos, carpetas y tests) está en el [resumen](/features/formularios).

## Asistente, reportes y MCP

- Las acciones del Asistente las declaran las fuentes `Form*ActionSource` del módulo (catálogos, propuestas de catálogo, datos de las personas, ciclo de vida, configuración, anular respuestas y documentos); la persona confirma en la pantalla o el diálogo habitual ([ADR 0068](/decisions/0068-acciones-del-asistente)).
- Datasets ([Reportes](/features/reportes)): `form_catalogs` (`FormCatalogDatasetSource`, `formcatalogs.read`) y las respuestas (`FormSubmissionDatasetSource`). Las preguntas de archivo llevan solo cantidad y si se respondieron.
- MCP expone esas acciones y datasets por el catálogo común ([MCP](/features/mcp)).

## Puertos con el núcleo y retiro

- Los puertos neutrales (`IStructured*`) tienen su versión apagada (`Disabled*`) para cuando falta Formularios, WhatsApp o el Asistente.
- `IStructuredFormDocumentSource`, `IStructuredNoticeDeliveryGuard` e `IStructuredActionSettlementObserver` no tienen versión apagada: sus consumidores los resuelven como opcionales (una lista vacía o un servicio que puede faltar).
- La baja de una cuenta la atienden `FormsAccountDeletionParticipant` y `FormDocumentAccountDeletionParticipant`: retiran documentos y avisos que copiaron sus datos y conservan las respuestas. `FormsPersonalDataPurgeTests` dice quién purga cada tabla.
- Los mensajes durables del módulo los declara `FormsQueuedMessageContributor` ([ADR 0076](/decisions/0076-mensajeria-y-trabajos-programados)): la publicación sola en `formpublications`; acciones y documentos en `forms`.

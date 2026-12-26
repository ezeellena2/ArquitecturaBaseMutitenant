---
title: "Integración"
icon: "plug"
description: "Cómo habla con WhatsApp y con el resto."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/formularios/index) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Cómo se enchufa el módulo con el resto: las acciones del Asistente, los datasets de reportes, MCP, la ayuda embebida, los puertos neutrales con el núcleo y el retiro de datos. Lo común del módulo (rutas, permisos, carpetas y tests) está en el [resumen](/features/formularios).

## Asistente, reportes, ayuda y MCP

- Las acciones del Asistente las declaran las fuentes `Form*ActionSource` del módulo (catálogos, propuestas de catálogo, datos de las personas, ciclo de vida, configuración, anular respuestas, documentos y carpetas — `FormFolderActionSource` con las 7 acciones de crear, editar, mover, borrar, asignar formularios a una carpeta y asignar carpetas a un formulario o catálogo); la persona confirma en la pantalla o el diálogo habitual ([ADR 0068](/decisions/0068-acciones-del-asistente)).
- Lecturas de capacidades (`FormReadSource` y `FormFolderReadSource`): `org_forms` (con filtro `folderId`/`withoutFolder` y chips de carpetas), `org_form_folders`, `org_form_folder`, `org_form_folder_menu` y `org_form_catalogs` (con filtro por carpeta o sin carpeta).
- Ayuda embebida: los artículos `forms/folders.es.md` y `.en.md` (`topicKey: forms.folders`) se ofrecen al Asistente interno (`help_article`) y a clientes MCP externos (`org_help_v1` y recursos `help://forms.folders`), siempre filtrados y revalidados por permisos y módulo `forms` encendido.
- Datasets ([Reportes](/features/reportes)): `form_catalogs` (`FormCatalogDatasetSource`, `formcatalogs.read`) y las respuestas (`FormSubmissionDatasetSource`). Las preguntas de archivo llevan solo cantidad y si se respondieron.
- MCP expone las lecturas, las acciones de escritura (incluido `FormFolderMcpWriter`), los datasets y la ayuda por el catálogo común ([MCP](/features/mcp)).

## Puertos con el núcleo y retiro

- Los puertos neutrales (`IStructured*`) tienen su versión apagada (`Disabled*`) para cuando falta Formularios, WhatsApp o el Asistente.
- `IStructuredFormDocumentSource`, `IStructuredNoticeDeliveryGuard` e `IStructuredActionSettlementObserver` no tienen versión apagada: sus consumidores los resuelven como opcionales (una lista vacía o un servicio que puede faltar).
- La baja de una cuenta la atienden `FormsAccountDeletionParticipant` y `FormDocumentAccountDeletionParticipant`: retiran documentos y avisos que copiaron sus datos y conservan las respuestas. También donde solo respondió como cliente: esas organizaciones salen de la ubicación que mandó. `FormsPersonalDataPurgeTests` dice quién purga cada tabla.
- Los mensajes durables del módulo los declara `FormsQueuedMessageContributor` ([ADR 0076](/decisions/0076-mensajeria-y-trabajos-programados)): la publicación sola en `formpublications`; acciones y documentos en `forms`.

---

*Revisado el 25/12/2026.*

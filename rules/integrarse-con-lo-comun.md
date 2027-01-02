---
title: "Integrarse con lo común"
icon: "file-text"
---

<Info>
**Regla:** todo desarrollo contesta, por cada pieza común, si le sirve, cómo se integra o por qué no: al planificar y otra vez al cerrar. Quien entrega una pieza común nueva les pregunta lo mismo a todas las áreas, en el mismo PR. Lo que falta queda pendiente con su tarea anotada.
</Info>

Una **pieza común** es algo que se hizo una vez y sirve en todos lados, como la campana o la ayuda. Un **área** es una parte del producto: cuenta, organización, marca, usuarios, empresas, página pública, personal, plataforma y cada módulo.

## Cómo se hace
1. **Recorré la tabla** con tu área en mente, al planificar y al cerrar: un «no» de entonces puede haber cambiado. Si la pregunta te da que sí, integrate copiando el ejemplo.
2. **Anotá la respuesta** en [`CommonPieces.txt`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/CommonPieces.txt), una línea por pieza y área: `sí` con la clase, `no` con el motivo o `pendiente` con su KAN o su plan. Si no está en ningún plan, va al [backlog](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/backlog.md), contado desde lo que ganaría una persona.

### Preguntate
| Si alguien querría… | Pieza | Con qué se integra | Copiá de |
|---|---|---|---|
| preguntárselo a la IA o leerlo desde otro programa | `preguntar` | `IReadCapabilitySource`: la toman el Asistente y MCP | `RoleReadSource.cs` |
| pedirle a la IA que lo haga | `hacer` | `IAssistantActionSource`: la IA prepara y la persona confirma ([receta](/guides/agregar-una-accion-al-asistente)) | `RoleActionSource.cs` |
| contarlo, agruparlo o bajarlo en una planilla | `reportes` | `IReportDatasetSource` ([Reportes](/features/reportes)) | `MemberDatasetSource.cs` |
| que le expliquen cómo se usa | `ayuda` | un artículo en es y en, con su entrada en `index.json` | `Help/Articles/forms/folders.es.md` |
| preguntarle a la IA por lo que tiene en pantalla, sin explicarle qué es | `icono` | `IAssistantScreenSource`: la dirección de cada pantalla, sus permisos y con qué lectura se relee ([receta](/guides/agregar-una-herramienta-al-asistente)) | `RoleScreenSource.cs` |
| revisar una acción en el Asistente, Claude u otra IA compatible | `vista` | Por cada operación de la pantalla, indicar qué se puede preparar y confirmar, con qué identidad, o el motivo de exclusión. Reutilizar la vista de acción sin duplicar el formulario | [E3 y F7](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/inteligencia-artificial/etapas/ia-base-comun/spec-parte-tareas.md#front) |
| recibirlo o contestarlo en el teléfono | `whatsapp` | los canales `IAccountNoticeChannel` e `IInvitationChannel`, sin nombrar WhatsApp | `AccountNoticeIssuer.cs` |
| enterarse de que algo espera su decisión | `resolver` | `IPendingGroupSource` para «Para resolver», `INotificationSource` para la campana | `OrganizationUserPendingItems.cs` |
| verlo apenas entra | `inicio` | `IModuleHomeCardSource`; lo de una persona, `IConsumerInteractionSource` | `WhatsAppModuleHomeCardSource.cs` |
| ver el cambio de otro sin recargar | `en-vivo` | `ILiveNoticeOutbox`, en la misma transacción, y su `ILiveNoticeTopicGuard` | `FormDocumentNoticeIssuer.cs` |
| pedir datos con un formulario que arma la organización | `formularios` | `IStructuredFormSource` e `IStructuredRecordSink`; prevé que esté apagado | `WhatsAppFormSendService.cs` |
| subir o bajar un archivo | `archivos` | `IFileUseContributor` ([Archivos](/rules/archivos)) | `FormsFileUseContributor.cs` |
| cerrar su cuenta sin dejar datos suyos | `baja-de-cuenta` | `IAccountDeletionParticipant` ([datos personales](/rules/datos-personales)) | `WhatsAppAccountDeletionParticipant.cs` |
| irse y volver sin recuperar lo privado de la organización | `fin-de-membresia` | Guardá lo privado con el [período vigente](/guides/agregar-un-area#cuando-el-área-guarda-datos-privados-de-una-membresía) de `IMemberReader` y limpiá con `IMembershipEndParticipant` | `MemberReader.cs` y `AssistantMembershipEndParticipant.cs` |
| prenderlo solo para algunas organizaciones | `modulo` | `IFeatureDefinitionContributor` y `[FeatureGate]` ([módulos](/rules/modulos-habilitados)) | `AssistantFeatureDefinitionContributor.cs` |
| que Plataforma vea un horario o un pedido trabado | `paneles` | `IScheduledJob`, `IQueuedMessageContributor`, `IWorkFunctionContributor` y, si quedan pendientes fuera de la cola, `IWorkBacklogReader` ([catálogo](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/trabajos-de-fondo/10-tareas-de-plataforma/spec-parte-catalogo.md)) | `NotificationReadCleanupJob.cs`, `MessagingQueuedMessageContributor.cs` y `StoredFileBacklogReader.cs` |
| que se haga después, sin esperar mirando | `trabajos` | `IQueuedMessageContributor` ([colas](/rules/rabbitmq)) | `InvitationQueuedMessageContributor.cs` |
| saber quién lo cambió y cuándo | `auditoria` | `IAuditable` y sus palabras, con `IAuditTextSource` en un módulo ([auditoría](/rules/auditoria)) | `FormsTexts.cs` |
| tocar dos veces sin que se haga dos veces | `no-repetir` | `[Idempotent]` ([No duplicar](/rules/idempotencia)) | `RolesController.cs` |

**Un área bien integrada.** Cuando una credencial de Integraciones está por vencer, un aviso con fecha despierta al módulo, la campana se lo muestra a quien la administra y la pantalla se actualiza sola. Integraciones no armó nada de eso: usó `trabajos`, `resolver` y `en-vivo`. A `whatsapp` le dijo que no, con su motivo: se avisa con semanas de margen.

### Si entregás una pieza nueva
En el mismo PR: sumá su fila acá, declarala en `CommonPieceIntegrationTests` y contestá por **todas** las áreas. La que gana algo y no entra en ese PR queda `pendiente`, con su tarea. Lo que viene en camino, para tenerlo en cuenta al planificar:

| Pieza | Para qué | Plan |
|---|---|---|
| Novedades | encontrar después lo que ya pasó | [N1](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/etapas/n01-bandeja/plan.md) |
| Recordatorios y demoras | «recordame esto» y «avisame si se demora» | [N2](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/etapas/n02-escalamientos/plan.md) |
| Soporte | pedir ayuda o reportar una falla desde donde estás | [Soporte](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/soporte/plan.md) |
| Marca | los colores y el logo de cada organización | [Marca](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/marca/plan.md) |
| Ofrecer y pedir módulos | ver qué hay, hasta cuándo, y pedir otro | [Módulos](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modulos-y-suscripciones/plan.md) |
| Exportar mis datos | bajar lo propio desde Mi cuenta | [KAN-65](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-despliegue/exportar-mis-datos.md) |

## Prohibido
- Armar uno propio de algo que ya existe: otra campana, otro guardado de archivos, otro reloj.
- Dejar una pregunta sin contestar, o contestar «más adelante» sin una tarea anotada.
- Integrarse nombrando a otro módulo: se usa su puerto, y todo anda si el otro no está ([módulos](/rules/modulos)).

## Copiá de
- `Application/Services/Roles/RoleReadSource.cs` y `Application/Services/Roles/RoleActionSource.cs`: preguntar y hacer. Para el ejemplo de arriba, `Application/Modules/Integrations/Services/IntegrationCredentialExpiryService.cs`.

## Lo verifica
- `premisas.test.mjs` exige decidir sobre `vista` en el paso 7 y al cerrar. `puertas.test.mjs` contrasta la [matriz de canales](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md#reglas-del-cambio). Si una versión personal comparte ruta con otra para MCP, declaralas en [acciones.json](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverage/acciones.json) con la ruta y el motivo exacto del catálogo. Acción, módulo, operación y permiso deben coincidir. Los vetos de ruta se mantienen. `CommonPieceIntegrationTests` detecta si falta una respuesta, un «sí» sin clase, un «no» que el código desmiente, un motivo vacío, un `pendiente` sin tarea, o un módulo o una carpeta nueva sin contestar.
- `ModuleIsolationTests`: nadie nombra a otro módulo. El control que corre antes de cada commit avisa si entra un puerto del núcleo que otros podrían usar y nadie tocó la lista. A mano, en la revisión: que el motivo sea cierto.
## Detalle
[Condición de cierre](/guides/condicion-de-cierre) · [empezar un desarrollo](/guides/nuevo-desarrollo) · [módulos](/rules/modulos)

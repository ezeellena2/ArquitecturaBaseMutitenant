# Lo que quedó para después

**Estado:** en curso · comprobado contra el código el 26/12/2026.

Acá se anota lo que alguien vio al revisar o probar y **no frena nada**: un detalle de una pantalla, una prueba que falta, un arreglo interno. Sirve para que no se pierda. No es el plan de trabajo: lo que sigue está en la [hoja de ruta](plans/plan-de-desarrollo.md).

| Si sos… | Mirá |
|---|---|
| quien decide el producto | [Para decidir](#para-decidir). Lo demás no te pide nada |
| quien tiene WhatsApp real, un teléfono o Excel a mano | [Para probar a mano](#para-probar-a-mano) |
| quien va a cambiar un área | su sección, y llevate lo que toque tus archivos: [Formularios](#formularios) · [WhatsApp](#whatsapp) · [Asistente](#asistente) · [Cuentas, organizaciones y Plataforma](#cuentas-organizaciones-y-plataforma) · [Pantallas en general](#pantallas-en-general) |
| quien cuida el código | [Por dentro](#por-dentro): no lo nota nadie que use la aplicación |

**Cómo se mantiene.** Cada punto empieza por lo que notaría una persona y sigue con la causa y el archivo. Quien lo resuelve lo borra en el mismo PR. Quien encuentra algo nuevo lo suma en su área, si no está ya. `F/` es el front.

## Para decidir

Se pregunta cada una cuando se trabaja esa parte. La única con fecha es la primera.

| Qué hay que decidir | Qué pasa hoy | Dónde |
|---|---|---|
| **Cuánto tiempo se guardan las respuestas de formularios.** Antes de salir a producción | Se guardan para siempre | [Formularios](features/formularios.md) |
| Si las fotos que alguien sube en un formulario pierden el lugar y el equipo con que se sacaron | Se guardan como llegaron, y quien ve la respuesta puede bajarlas con esos datos. En una inspección pueden servir de prueba | `FormsFileUseContributor.cs`, con `ImageSanitization` ([archivos](rules/archivos.md)) |
| Si alguien bloqueado por códigos mal puestos, que entró con Google, puede aceptar una invitación o vincular Google | No, hasta que termina el bloqueo | `InvitationAcceptanceGuard.cs`, `InvitationFlowContext.cs` y `GoogleMethodLinker.cs` |
| Si se puede entrar con la huella o la cara del teléfono (passkeys) | Solo con código o con Google | [Identidad](features/identidad.md), [ADR 0033](decisions/0033-metodos-de-ingreso.md) |
| Si quien administra una organización puede sumar un segundo paso al ingresar | Solo lo tiene Plataforma | [Identidad](features/identidad.md) |
| Si se avisa por correo cuando alguien entra desde un equipo nuevo | No se avisa | [Identidad](features/identidad.md) |
| A quién atiende un número de WhatsApp que se reconecta sin elegir empresa | A toda la organización, aunque antes atendiera a una empresa | `WhatsAppChannel.Reconnect` (KAN-42) |
| Si se le pide el PIN a quien conecta el número de Plataforma desde la configuración | Queda sin PIN guardado | `WhatsAppChannelBootstrapService` (KAN-42) |
| Qué pasa con los chats de quien pidió la baja de su cuenta | Siguen a su nombre hasta que la baja se ejecuta | `WhatsAppAccountDeletionParticipant.OnRequestedAsync` (KAN-82) |
| Si el aviso «El proveedor rechazó la clave» lleva a la configuración del Asistente | Dice qué falló, sin enlace. Lleva dibujo | `F/src/modules/assistant/components/AssistantThread.tsx` |
| Si Auditoría muestra cuántos eventos hubo en el período | Solo «Cargar más»: contarlos recorre toda la tabla | Maqueta de Auditoría |
| Qué se muestra en «Datos de las personas» de alguien invitado que todavía no tiene cuenta | El nombre vacío | `FormPersonDataReader.ListValuesAsync` |
| Si al reactivar un formulario van juntas la ayuda de la baja y la de la publicación | Se ven las dos; el dibujo tiene una | `PublicationBand.tsx`, `FRM-Editor-Baja` |
| Si hace falta un menú para mirar una opción sin elegirla (G046) | Su detalle se lee en la misma fila | `EntryField.tsx` |
| Qué texto queda cuando un país no tiene WhatsApp | «WhatsApp no está habilitado para ese país.»; el dibujo dice «Todavía no mandamos códigos a números de ese país.» | Tablero Cuenta-Agregar |
| Si valen tres diferencias con el dibujo | Una respuesta vacía dice «Sin respuesta» y no «—»; el panel de la campana está en otro lugar; «Por aprobar \| Por resolver \| Todas» puede partirse en dos renglones a 1440 | Galería de la E21 |
| Si «Administración» queda fija abajo del menú aunque haya muchas carpetas | Con unas ocho carpetas, en una pantalla de 900 de alto, hay que bajar el menú para verla. Así sale del dibujo | `F/src/layouts/components/Sidebar.tsx`, tablero CM1 |
| Si «catálogo», dicho sin «de un», alcanza para que el Asistente no pida revisar | Pide revisar | `FormPersonDataActionSource.cs` (`TypeNamed`) |
| Si Plataforma puede entrar a ayudar a una organización por un rato, y si hay una página con las credenciales por vencer (F141 y F142) | No existen. El vencimiento lo avisa la campana | — |

## Para probar a mano

<a id="verificación-de-la-etapa-arreglos-revision"></a><a id="verificación-de-la-etapa-12-catalogos"></a><a id="para-después-de-la-etapa-14-formularios"></a><a id="para-después-de-la-etapa-16-datos-de-las-personas"></a><a id="para-después-de-la-etapa-17-ciclo-de-vida"></a><a id="para-después-de-la-etapa-18-fotos-y-documentos"></a><a id="para-después-de-la-etapa-19-condiciones-calculos-y-lineas"></a><a id="para-después-de-la-etapa-20-cargar-desde-la-web"></a><a id="para-después-de-la-etapa-22-biblioteca"></a><a id="verificación-de-la-etapa-22-biblioteca"></a><a id="verificación-de-la-etapa-23-asistente"></a><a id="verificación-de-la-etapa-24-varios-asistentes"></a><a id="verificación-de-la-etapa-25-documentos"></a>

El recorrido completo ya se hizo en la PC con WhatsApp y la IA simulados. Esto es lo que falta mirar.

### Controles con Meta real pendientes

Van con el despliegue (I1 de la E10), con el número de una organización de prueba y abriendo cada caso en un celular. La referencia está en [Lo que exige Meta en un Flow](features/whatsapp.md#lo-que-exige-meta-en-un-flow).

**Formularios**

1. Uno con los siete tipos, «elegir varias» de 1 a 3 y un título de sección (`TextSubheading`): Meta confirma `PUBLISHED`, un solo Flow, llamado como «Visita a cliente · v1 · ab63a1f9» en el administrador de WhatsApp.
2. Mandarlo a una cuenta en inglés: el formulario llega como se escribió, y el mensaje sin texto del operador, el botón, la ayuda de los números y «Elegí hasta N», en inglés. Abrirlo en Android y en iPhone.
3. Completar dejando vacía una opcional, con `12.50` en el número y dos opciones marcadas: el número de la respuesta aparece tras recargar y las opciones quedan en su orden.
4. Mirar qué manda Meta para una opcional vacía y para «elegir varias» sin marcar, y que `12.50` y `12,50` se guardan iguales.
5. Una cuenta de WhatsApp sin medio de pago, si se puede: queda `AccountUnavailable` visible, no «Sin confirmar» para siempre.
6. Un catálogo a mano, con y sin detalle: la respuesta guarda el texto, el detalle, el código y el catálogo, y se ven igual tras recargar.
7. «Elegir varias» con un catálogo, de 1 a 3: se marcan dos y quedan en su orden.
8. Un catálogo de miembros con filtros, vacío y con opciones, con «Sin incluir a quien lo recibe», y uno de contactos para elegir a un cliente.
9. Una opción dada de baja después de mandar: la respuesta se rechaza sin número, y «Mandar de nuevo» da el número siguiente, sin saltos.
10. Un catálogo de 200 opciones con detalle viaja y vuelve con los ids intactos.
11. Un catálogo con el CUIT en la descripción y una pregunta con presentación propia se ven así en el celular; lo respondido queda sellado aunque cambie el catálogo.
12. Un `Dropdown` con datos y sin endpoint, y un mensaje de unos 35 KB con 331 opciones, en preguntas de catálogo de hasta 200.
13. El `flow_token` de 128, el cuerpo de 1024 y mandar un formulario por su `flow_name` en lugar de su `flow_id`.
14. Un cliente que vinculó su cuenta ve la tarjeta de su respuesta en «Mensajes».
15. «Ver vista oficial» abre la versión publicada en su diálogo, cada catálogo trae sus primeras 20 opciones, una opción con `%` («2 4 D 100%») se ve bien y el marco carga con la política de seguridad de la Api.
16. Dos zonas, una persona sin el dato y una que está en dos organizaciones: llegan solo las opciones de su zona, y a quien no tiene «Zona» no se le puede mandar.
17. Dar de baja «Relevamiento de obra» con un envío abierto y responderlo: cuando vencen los envíos, sus Flows quedan deprecados en Meta y la ⓘ dice «Deprecados el …». Reactivarlo crea un Flow nuevo y sigue la numeración. Borrar un publicado sin respuestas depreca los suyos. Una copia con catálogo y filtro se publica y se responde.
18. Preguntas condicionales: el bloque al final, la visibilidad y el salto de una pantalla de archivo, y una respuesta de unos 40 KB.
19. El pedido y la recepción de la ubicación.
20. Una copia hecha desde la Biblioteca, enviada desde Internos y respondida en un teléfono.
21. La publicación con la red cortada contra la API real de Flows.
22. Al habilitar la [conversación y las plantillas fuera de las 24 horas](plans/traspasos/22/spec.md) (317 y 321), con sus [recorridos aprobados](plans/traspasos/22/spec.md#diseño-aprobado-del-traspaso-22): el modo por versión, la corrección y la confirmación única, la plantilla aprobada para el Flow exacto y que se reanude solo tras una entrada válida.

**Chats, avisos y archivos**

- Un mensaje escrito desde la aplicación del celular aparece en la bandeja (hace falta un número en coexistencia).
- Un contacto nuevo que escribe sin nombre toma el de su perfil de WhatsApp.
- Meta confirma la entrega (`delivered`) y el CUIT se lee bien en la descripción.
- [Plantillas con documento](operations/whatsapp-plantillas.md#plantillas-con-documento): alta con PDF en el encabezado, envío y el código de una variable con salto de línea. Después se prende `WhatsApp:EnableDocumentTemplateCreation`.
- El aviso con documento de una aprobación llega al teléfono, también pasadas las 24 horas, y no llega el recordatorio de una aprobación anulada.
- El aviso `131052` de una foto que no llegó: guardar un ejemplo firmado y contrastar `recipient_id` y BSUID con la decisión 300, también si se pierde en el mismo segundo del envío.
- Un documento de 100 MB mientras se piden códigos de ingreso. Si los demora, revisar juntos el plazo de entrega de 15 s, la reserva y el apagado, o preparar `/media` fuera del drenaje común.
- Con la IA y Meta a la vez: los Casos, varios asistentes, el Flow r14 en el celular y la respuesta que omite el original precargado.

### Con la IA real

- Un mensaje que pide un formulario y además pregunta otra cosa: el asistente propone solo el formulario (decisión 154).
- Los perfiles de leer y de armar documentos, con su costo.
- Las pantallas rediseñadas del Asistente.

### En un teléfono y con Excel

- **Con TalkBack o VoiceOver y el zoom del teléfono,** las pantallas de V7B a V7G. La emulación del navegador no lo reemplaza.
- **Cargar un formulario desde un Android:** una foto con la cámara, dos ítems en sus recuadros y la ubicación. Cómo conectarlo: [probar en el celular](guides/e2e-whatsapp.md#desde-el-celular).
- **Abrir en Microsoft Excel** lo que baja «Exportar a Excel», la planilla filtrada y la completa: sin pedir reparación, con «Proveedor · CUIT» al lado de «Proveedor», las varias separadas por «; » y las vacías en blanco. En WPS abrió bien antes de KAN-839, que cambió cómo se escribe el archivo: falta volver a abrirlo ahí.

### En el navegador, con WhatsApp y la IA simulados

- Importar tal cual el archivo de ejemplo de contactos, mandar una difusión de punta a punta y pasar el tope de «Cargar teléfonos».
- Un mensaje «Enviado desde el celular», comparado con el dibujo del chat; la respuesta a una plantilla que mandó un operador; y suspender a alguien con chats tomados, que vuelven a «Sin tomar».
- Una consulta al Asistente con un PDF adjunto.
- Editar un catálogo en dos páginas y guardar una sola vez. Comparar Catálogos con sus dibujos: de noviembre quedaron 24 diferencias, y la pantalla se rediseñó después.
- El primer clic después de cerrar un diálogo, y el ⋮ de la tabla «Datos» de las personas: en las pruebas automáticas a veces no abría.
- A 1024 px, que «Solo en la app» entre en su tarjeta.
- Los correos en Gmail, Outlook y otros programas.
- `/ops/hangfire`: un operador con `platform.audit.read` ve los trabajos con su horario, uno sin permiso ve un 404 y una cuenta de empresa va a `/plataforma`.

### Al desplegar

**Antes de abrir el servicio**

- **Quien no puede entrar a su cuenta no tiene cómo recibir sus datos.** Los demás los van a pedir desde [Mi cuenta](plans/despliegue/10-despliegue/exportar-mis-datos.md), que entra antes de abrir. El [procedimiento manual](operations/runbook.md) manda detenerse si no hay una herramienta autorizada, y no la hay.
- **Al cerrar una organización, sus respuestas y archivos quedan guardados.** La decisión 23 de la [hoja de ruta](plans/formularios/hoja-de-ruta.md) dice que se borran. `PlatformTenantStateWriter` solo cambia el estado. Va con KAN-573, que hoy mira la pérdida de un módulo y no el cierre.

<a id="verificación-de-la-etapa-2026-12-07-base-wolverine-hangfire"></a><a id="verificación-de-la-etapa-2026-12-07-migracion-trabajos-de-fondo"></a>

- Dos copias de verdad no hacen dos veces el mismo trabajo programado.
- **Medir en reposo, durante 10 minutos:** las consultas por minuto de Hangfire y de los trabajos (la meta es menos de 300), que no crezcan con las organizaciones, y cuánto tarda un mensaje. El correo del código tiene que salir en menos de 1 s. Los números van a la [ADR 0076](decisions/0076-mensajeria-y-trabajos-programados.md).
- El consumidor del aviso `131052` con más de 1.000 envíos abiertos y uno manual a la vez, y dos copias con Redis caído.

## Espera otra etapa

No son arreglos sueltos: cada uno llega con el desarrollo que nombra.

### Rediseño (V7B a V7H)

Las claves son las parejas de la [tabla del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/estudio/V7A/README.md). Qué se probó está en el [resultado del cierre](plans/modernizacion-visual/README.md#resultado-del-cierre).

| Parejas | Qué falta | Qué espera |
|---|---|---|
| D57–D64 | Tareas automáticas de Plataforma: lista, horario, ejecución e historial | [JP5](plans/trabajos-de-fondo/10-tareas-de-plataforma/plan.md) |
| E26, situaciones 25 a 36 | Exportar mis datos desde Mi cuenta | [KAN-65](plans/despliegue/10-despliegue/exportar-mis-datos.md) |
| F114–F116 | Revisar, responder o descartar lo que quedó sin atender con WhatsApp apagado | [KAN-825, decisión 323](plans/modulos-y-suscripciones/spec-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp) |
| F143 y F144 | Permisos de conexiones salientes en el rol y en la cuenta de Plataforma | [KAN-476](decisions/0079-conexiones-mcp-salientes-del-asistente.md) y F141 |
| F145 y F146 | Elegir proveedor y calificar modelos por finalidad | Decisión 318 y [P2](plans/inteligencia-artificial/etapas/ia-p2-proveedores/spec.md) |
| G033 | **Probar lectura** con un documento de muestra | Un ticket propio: necesita servidor y gasta IA |
| G041 y G051–G053 | Elegir la modalidad y cargar por conversación | [Decisión 317](plans/traspasos/22/spec.md#conversación-y-ventana) |
| G090 y G094–G096 | Crear y editar una plantilla oficial desde el celular. En la computadora ya se puede | Que el contrato [reciba el motivo](features/formularios-diseno.md#biblioteca-de-plantillas) |

G035 y G056 no tienen trabajo: en el celular son pantallas de WhatsApp.

### Lo demás

<a id="queda-afuera-de-la-segunda-parte-de-la-base"></a><a id="de-la-pieza-de-archivos-adr-0075"></a><a id="lo-que-vio-la-prueba-integral-de-arquitecturabase"></a><a id="de-la-revisión-del-plan-de-la-etapa-10-contra-el-código-2026-12-12"></a>

| Qué falta | Qué espera |
|---|---|
| El aviso de errores 500 y su destino en producción. El registro con la persona y la organización ya está ([logs](rules/logs.md)) | [E10](plans/despliegue/10-despliegue/plan.md) |
| Al apagar el servicio, el turno del Asistente que quedó a medias lo dice en el chat (`Assistant.Turn.Interrupted`) y lo que no empezó vuelve a pendiente (KAN-120, [ADR 0064](decisions/0064-reglas-de-toda-la-ia.md) §8) | B6 de la E10 |
| Con dos versiones a la vez, una salida de WhatsApp que esta versión no entiende vuelve a pendiente para otra copia, hasta 10 minutos ([ADR 0060](decisions/0060-dos-versiones-conviven.md)) | B6 de la E10 |
| **Archivos en producción:** el almacén en la nube y el antivirus. Hoy solo Formularios se frena si no hay almacén; WhatsApp no lo mira, y el disco local queda registrado en todo entorno (`LocalFileStorageStatus.cs`). Borrar por el ETag del listado va en ese mismo adaptador | B3 de la E10 |
| Lo que falta de KAN-462, el canal de Plataforma en `SharedCache` (KAN-425) y el filtro «solo equipos con espera» (KAN-419) | El primer despliegue y la B6 de la E10 |
| Los adjuntos del Asistente en la pieza común de archivos: se van `AssistantFileCleanup`, su limpieza y `AssistantFileResults` ([ADR 0075](decisions/0075-archivos-en-el-nucleo.md)) | Una tarea propia |
| Conectar el Asistente a otros sistemas (KAN-476) y a bases externas (KAN-477) | [ADR 0079](decisions/0079-conexiones-mcp-salientes-del-asistente.md) y [túnel](plans/integraciones/bases-externas-por-tunel/plan.md) |
| Conservar la prueba del envío tras un corte (KAN-667) al sumar el envío por plantilla | [Decisión 321](plans/traspasos/22/spec.md#secuencia-de-implementación) |
| Listas que dependen de otra respuesta dentro de WhatsApp (94). El tope de 200 de Meta es por valor del campo, no por catálogo (O31) | Una etapa propia |

## Formularios

<a id="para-después-de-la-etapa-13-campos"></a><a id="para-después-de-la-etapa-21-reglas-y-aprobacion"></a><a id="verificación-de-la-etapa-18-fotos-y-documentos"></a>

**Cargar y revisar respuestas**

- **«Enviada» no dice si quedó por aprobar o por resolver.** La respuesta del envío no trae el estado (O23). `FormEntryResponses.cs`, `EntrySent.tsx`.
- **Si te sacan solo el permiso de aprobar mientras corregís desde la planilla, la pantalla se arma de nuevo y perdés lo escrito.** `FormRecordsPage.tsx`.
- **Si se corta la conexión al guardar una corrección y la repetís cambiada, dice que fue otra persona.** El servidor no dice quién la reemplazó. `RecordCorrection.tsx`.
- **En el celular, al volver de «Por aprobar» aparecés en la primera página.** `ApprovalQueue.tsx`.
- **Si un número no entra, el error no dice en qué pregunta está.** `FormDocumentReviewService.Prepare`, la salida por `InvalidFieldIds`.
- **Después de guardar reglas sin permiso, en el celular el motivo queda arriba, fuera de vista.** Editor de reglas.
- **Un número del tablero puede no cerrar con otro si entran respuestas mientras lo mirás.** Lee en varias consultas: va una transacción de solo lectura `RepeatableRead`. `ListDashboardAsync`, `ListDashboardBreakdownAsync`.
- **Con miles de opciones distintas, el tablero tarda más.** Trae todas y se queda con cinco: el límite va en SQL, con el mismo orden. `FormDashboardBuilder`.
- **Con decenas de miles de clientes, buscar por nombre en «Cargó» y «Empresa» puede ir lento.** Lee todos los ids que aparecen, sin tope. `FormRecordReader.Facets.cs`, `FormRecordFacetsBuilder.cs`.

**Armar y publicar**

- **Si publicar falla siempre por el mismo motivo, la pantalla queda en «Publicando la versión…» y no deja publicar otra.** Falta contar los intentos y cerrarla como fallida. `FormPublicationRunner.cs`, `FormPublicationService.ClaimCoreAsync`.
- **Si se corta justo al marcar «Salió», sigue pidiendo revisión como si nadie hubiera decidido.** Hay que guardar la decisión antes de llamar al canal (columna y migración). `FormPublicationService.ResolveAsync`, `WhatsAppFlowPublicationService.ResolveAsync`.
- **Con un filtro «según quien lo recibe» y un catálogo de más de 200, se publica sin avisos y falla al mandar.** Revisa solo las primeras 200. `FormPublicationPolicy.cs`.
- **El aviso de que un filtro no vale para clientes sale bajo el texto de la pregunta y no en el filtro.** `FormFieldError` no lleva el código. `F/src/modules/forms/errors.ts`, `RecipientFiltersZone.tsx`.
- **Si diste de baja todos tus formularios, la lista dice «Todavía no hay formularios.».** Ningún dibujo tiene ese caso. `FormsPage.tsx`.
- **Usar una plantilla enorme (40 catálogos de 200 opciones) tarda entre 4,5 y 7 s.** Casi todo es el commit: `sync_form_catalog_option_counts` actualiza el catálogo por cada opción. Contar por sentencia toca el conteo común de catálogos.
- **Un formulario admite 40 títulos de sección, y el contrato dice 50.** Solo lo nota un programa externo. `FormDraft.MaxTitles`, `FormLimits.MaxSectionTitles` y `formLimits.titles` del front: dejar uno.

**Catálogos y datos de las personas**

- **En la lista de catálogos, los que salen de usuarios o contactos no dicen cuántas opciones tienen.** Contarlas choca con el orden en SQL y suma una consulta por fila. `FormCatalogReader`.
- **Al revisar una importación, las opciones nuevas no muestran su detalle.** `FormCatalogImportAddedRow` no lo trae. `ImportDialog`.
- **La fecha de una opción se escribe a mano, sin calendario.** Va `DateField`; hay que decidir cómo se conserva una fecha a medio escribir. `OptionsDialog.tsx`, `OptionsSection.tsx`.
- **Un catálogo que se apoya en muchos otros tarda en exportar o importar.** Hasta tres lecturas por fuente; conviene una para todas. `FormCatalogImportService.AddExportTextsAsync` e `ImportOptionsAsync` (KAN-168).
- **Buscar una opción se pone más lento a medida que todas las organizaciones cargan catálogos.** Los índices `IX_FormCatalogItems_Search_*` no llevan `TenantId`, y resolver un nombre recorre la fuente (14 ms cada 10.000). Una columna `TextNormalized`, en dos despliegues, lo resuelve.
- **El cartel de un catálogo de contactos dice «WhatsApp no está disponible.», y el dibujo, «La organización no tiene WhatsApp.».** `F/src/modules/forms/locales/{es,en}/enums.json`.
- **Si otra persona cambió para qué se usa un campo, la comparación no lo muestra.** `CatalogConflictDialog.tsx` (`fieldSummary`).
- **En la Biblioteca de la organización no se pueden ordenar los catálogos por cantidad de opciones;** en Plataforma, sí. `TemplatePage.tsx`.

**Carpetas** (de la revisión de la E26)

- **Al pasar de «Respuestas» a «Diseño», las migas dejan de nombrar la carpeta por la que entraste.** Las pestañas navegan sin llevar de dónde se vino. `FormRecordsPage.tsx`, `FormEditorPage.tsx`, `folderNavigation.ts`.
- **Si alguien le cambia el nombre a una carpeta, el menú se actualiza solo pero las etiquetas de «Cargar», «Pendientes» y «Catálogos», no.** Se corrigen al volver a la ventana. El tema `forms` no refresca esas listas. `F/src/shared/api/liveNotices.ts`.
- **En «Más», la primera vez, las carpetas aparecen tarde y corren «Mi cuenta» y «Cerrar sesión».** No se guarda el lugar mientras se leen. `MorePage.tsx`, `FormsFolderMoreSection.tsx`.
- **Si borrás un catálogo con el panel de su carpeta abierto, editar la carpeta avisa que cambió, y la cambiaste vos.** Borrar un catálogo no manda aviso ni refresca las carpetas. Hoy solo se puede en desarrollo. `CatalogDeletionDialog.tsx`, `FormCatalogDeletionService.cs`.
- **Una plantilla estándar se queda con tu carpeta del mismo nombre, y ya no la podés mover ni borrar.** Falta avisarlo antes en el diálogo y devolver su id en la propuesta. Hoy ninguna plantilla la usa: va con ARCA. `FormTemplateFolderWriter.cs`.
- **Pedirle al Asistente o por MCP que ponga cientos de formularios en una carpeta por su nombre tarda.** Cada nombre es una búsqueda entera; por identificador se leen juntos. `FormFolderActionSource.cs`.

## WhatsApp

<a id="para-después-de-la-etapa-arreglos-revision"></a>

**Mandar y recibir formularios**

- **Si la persona escribe «1.500» en un número, la respuesta no se guarda y nadie le avisa.** La pregunta queda marcada para el equipo, pero falta mandarle el mensaje o el formulario otra vez, como hace ArquitecturaBase (O30). `WhatsAppFlowReplyClaimWriter.cs`.
- **Una pregunta que pide dos archivos o más y ya tiene uno guardado no se puede completar.** El selector se oculta y la verificación rechaza (O38). Confirmarlo con una prueba. `WhatsAppFlowReplyVerifier.Files.cs`, `WhatsAppFlowBuilder.DocumentData.cs`.
- **Si el formulario cambió justo antes de mandarlo, «demasiadas opciones» puede no decir el máximo.** El error no lleva `maxOptions`. `WhatsAppFormSendService.OfferProblemError`, `SendFormDialog.tsx`.
- **Si el envío se rechaza, el motivo aparece bajo «En WhatsApp» y no en la pregunta que falló.** El 409 no lleva `fieldId`. `SendFormDialog.tsx`.

**Chats y atención**

- **El ofrecimiento de vincular la cuenta puede salir antes que la bienvenida** (3 de 150 veces, simulado). `WhatsAppAttentionBotWriter.cs`.
- **Mientras conviven dos versiones, un correo de la nueva puede perderse.** Si la copia anterior toma uno de «Chats esperando» o del tope del Asistente, no conoce la clave con la que se vuelve a comprobar y lo descarta sin reintentar. La [0060](decisions/0060-dos-versiones-conviven.md) pide que vuelva a la cola con espera y tope. Hace falta antes del segundo despliegue. `EmailChannelSender.cs`.
- **Si al suspender a alguien falla la liberación de sus chats, no se reintenta** y hay que pasarlos a mano. `WhatsAppAccountSuspensionObserver.cs` (KAN-82).
- **En la ficha de un contacto no se puede ordenar por quién atendió.** El módulo no lee identidad: hace falta un puerto del núcleo o guardar el nombre en el chat. `WhatsAppContactReader.cs`.
- **Un caso puede decir «No se pudo leer el nombre» si hay muchos formularios.** El servidor manda solo su identificador. `AgentCaseFields.tsx`.
- **Si se perdiera la clave de cifrado, dejarían de entrar los mensajes en lugar de verse vacíos.** Falta `TryUnprotect` en el nombre y el texto ([ADR 0065](decisions/0065-contenido-del-chat-cifrado.md) §6). `WhatsAppOrganizationInboundWriter.cs`.
- **La (i) del plazo de los chats se abre hacia arriba y tapa el título.** `WhatsAppSettingsPage.tsx`.

**Números, plantillas y difusiones**

- **Con el apagado de emergencia de la configuración (`FeatureManagement:whatsapp=false`), los trabajos sin sesión siguen andando:** la cola de entrada, el aviso de espera y el webhook. La [regla](rules/modulos-habilitados.md) dice que manda sobre todo. `WhatsAppModulePolicy.cs` (KAN-497).
- **Si Plataforma cambia su número por otro de la misma cuenta de Meta, sus plantillas quedan pendientes para siempre.** `WhatsAppChannelCreator.cs`, `ConnectPlatformAsync`.
- **Si reconectás un número sobre otra cuenta de Meta, quedan trabadas las plantillas de la anterior.** `WhatsAppChannelCreator.cs`.
- **Un número recién reconectado puede volver a pedir «Reconectar».** Un `TokenInvalid` tardío no se compara con la credencial de ahora. `OutboxDeliveryReceipt`, `WhatsAppChannelUsageWriter`.
- **Al terminar una restricción, el número se ve bien aunque falte el pago,** hasta el próximo rechazo o «Comprobar». `WhatsAppChannel.ApplyPayment`.
- **Conectar o quitar un número tarda si Meta está lento:** la suscripción va después del commit, pero dentro del pedido. `WhatsAppNumberService`, `PlatformWhatsAppNumberService` (KAN-107).
- **Una difusión puede quedar en pausa aunque el número ya se haya recuperado, y hay que reanudarla a mano.** `WhatsAppBroadcastDispatchService.ApplyAsync`.
- **La pausa puede mostrar un motivo viejo, y «Reanudar» fallar por otro:** la plantilla sin aprobar en la otra cuenta. `WhatsAppBroadcastService`.
- **Al cancelar una difusión, un mensaje que ya estaba saliendo puede llegar igual.** La ventana es de milisegundos. `WhatsAppCloudClient`.
- **En Números no se puede ordenar la lista.** La ruta no acepta `sort`. `NumbersPage.tsx`.
- **Evaluar la versión 5 del alta de números de Meta** antes del despliegue ([versiones](https://developers.facebook.com/documentation/business-messaging/whatsapp/embedded-signup/versions)). Se usa la 4. En la 5 la versión va en `extras` y el alta desde la aplicación WhatsApp Business viene prendida. `F/src/modules/whatsapp/numbers/signup/embeddedSignup.ts`.
- **Se acepta con pocas copias, y se revisa si se pasa de dos:** el estado del número de Plataforma puede quedar 30 s viejo.

## Asistente

<a id="para-después-de-la-etapa-catalogo-y-reportes"></a><a id="verificación-de-kan-341"></a>

- **El Asistente puede seguir bloqueado aunque el cupo del día ya se haya renovado.** Con más de 10 consultas libres, el servidor manda `remainingMessages` vacío y la pantalla no se destraba. Sale de leer el código. `useAssistantRuntime.ts`, `AssistantLimitGuard.cs`.
- **Con Formularios apagado, puede ofrecer un enlace a Catálogos que no abre.** `AssistantConversationPolicy.cs` no mira el módulo en esa ruta.
- **Un reporte ordenado por persona, rol o empresa parece desordenado:** se ordena por el identificador y después se pone el nombre. `SemanticReportExecutor.Query.cs`, `ReportDatasetQuery.cs`.
- **Si un reporte tarda demasiado, dice «No se pudo cargar» y reintentar falla igual.** La descarga ya explica que hay que filtrar más; falta en la tarjeta. `AssistantReportCard.tsx`.
- **Puede contestar que «la consulta devolvió una lista parcial»** en lugar de preguntar cuál querés (O59). Revisar las herramientas con tope y sumar el caso a la batería.
- **En una conversación muy larga puede perder la última propuesta sin avisar.** Falta `ProposalTooLarge` ([ADR 0064](decisions/0064-reglas-de-toda-la-ia.md)).
- **Un PDF chico con un filtro poco común se rechaza por «demasiado grande».** Ver si `LZWDecode` y `Crypt` se cuentan por su largo. `AssistantTurnContextGuard.Pdf.cs`.
- **Cuando cita una fuente se ve solo un enlace, sin sus datos ni «Consultado …».** Hay que guardar las filas y la hora (TC4-A, decisión 291).
- **Si el audio se transcribe mal, no se puede corregir el texto.** Tampoco hay buscador en el historial ni confirmación antes de descargar un reporte.
- **«Revisá» dice que hay opciones parecidas sin nombrarlas,** en roles y en catálogos. La duda viaja sin los nombres: es un cambio de contrato. `AssistantProposalResponse.cs`.
- **Al armar una acción ve solo las primeras 20 opciones,** sin poder pedir las que dependen de otra, como los roles de la empresa elegida. `AssistantActionTools.ReadAsync` ([ADR 0068](decisions/0068-acciones-del-asistente.md) §7).
- **Puede equivocarse al sacarle un rol a alguien:** nadie le explica cómo se pide (`{op, value}`). Va en la descripción de la herramienta. `Assistant.resx`.
- **Puede nombrar opciones en otro idioma que el tuyo.** `ListChoicesAsync` no recibe la cultura. `IAssistantActionSource.cs`.
- **La tarjeta aplicada de dar de baja un formulario no tiene «Ver el formulario».** `F/src/modules/forms/registration.ts`.
- **La propuesta de un formulario queda angosta en una tableta,** y «Nueva» va debajo del nombre, contra la decisión 263. Pide un diseño. `ProposalPreviewBody.tsx`.
- **La lista de modelos dice «US$ 0,13» y el editor «US$ 0,125».** `ModelCatalog.tsx`.
- **No se puede ordenar por columnas el uso del Asistente ni el catálogo de modelos.** Las rutas no aceptan `sort`. `AssistantUsageRows.tsx`, `ModelCatalog.tsx`.
- **Quien solo puede ver la configuración de WhatsApp no recibe la ayuda «Administrar WhatsApp».** Pide `whatsapp.manage`. `Help/Articles/index.json`.
- **Si se apaga el inglés o se suma otro idioma, la ayuda por MCP no se entera.** Tiene fijos `es` y `en`: van `ICultureCatalog` y `CultureProfiles`, como en el Asistente. `McpHelpTool.cs`.
- **Una conversación guardada puede fallar mientras conviven dos versiones:** el turno nuevo no saltea un rol o un estado que no conoce ([ADR 0064](decisions/0064-reglas-de-toda-la-ia.md) §6). `AssistantTurnWriter.cs`.
- **Un programa que exporta un reporte sin decir el formato recibe un Excel y no un error.** `AssistantReportExportHttpRequest.cs`.
- **Quien administra se entera por correo de que el gasto del mes llegó al 80 %, y no en la campana.** Si no abre el correo, el Asistente se corta sin que lo haya visto venir. Falta su `INotificationSource`. `AssistantBudgetAlertService.cs`.
- **En la auditoría, un cambio en un asistente dice «un registro» y no qué se cambió.** Al módulo le falta su `IAuditTextSource`. Pasa lo mismo con los equipos, las plantillas y las difusiones de WhatsApp, que tiene la pieza pero no esas palabras. `AssistantModule.cs`, `WhatsAppTexts.resx`.
- **Volver a una respuesta en camino tardó una vez casi 9 segundos,** con la red lenta simulada.

## Cuentas, organizaciones y Plataforma

<a id="verificación-de-kan-475"></a>

- **Después de un código equivocado, escribir encima de una casilla puede no hacer nada** (O5). Confirmarlo con el teclado.
- **Un correo con acentos o ñ en el dominio puede salir cambiado o rechazado.** `type="email"` lo altera y no normaliza a NFC. `EmailField`.
- **Un número internacional de 7 dígitos no se puede cargar,** aunque es válido. `PhoneNumber`.
- **En el Inicio, con un panel del menú abierto a 1440, «Borrador» se parte en dos renglones en «Para resolver».** A la columna Estado le quedan unos 77 px. `F/src/areas/business/home/components/ToResolve.tsx`.
- **En la auditoría de la organización, la baja de un formulario puede salir sin categoría y sin nombre.** El núcleo no lee formularios. `OrganizationAuditCategories.cs`, `OrganizationAuditReader.cs`.
- **Al ordenar Empresas por zona horaria, el orden no sigue las ciudades que ves.** Ordena por el id IANA. `CompanyReader.cs`.
- **No se le puede preguntar al Asistente «¿qué dominio tenemos verificado?» ni «¿qué zona horaria usamos?».** Hay que entrar a Configuración. Falta una lectura con el permiso de esa pantalla. `Application/Services/OrganizationSettings/`.
- **No se le puede preguntar al Asistente «¿está publicada nuestra página y qué teléfono muestra?».** Hoy solo cuenta si quedó en borrador o despublicada, entre lo pendiente. Falta su lectura. `Application/Services/PublicSite/`.
- **Los dominios de una organización solo se ordenan por dominio,** no por Estado ni TXT. `TenantDomainReader.cs`.
- **«Datos de las personas» no está junto a Usuarios y Roles en el menú, como en el dibujo.** Un módulo no puede sumar enlaces a una sección del núcleo. `useNavigation.ts`.
- **Si se borra `Email:AppName`, cambia el nombre que muestran las aplicaciones autenticadoras nuevas.** Darle su clave propia. `PlatformFactorSecrets.cs`.
- **En el tablero de Hangfire, el contador «Failed» incluye corridas que ya no existen.** Hangfire vence el conjunto entero. Sacar los miembros vencidos en la limpieza de KAN-399. `SkipWhenRunningAttribute.OnStateApplied`.

## Pantallas en general

- **Si se cierra tu sesión mientras escribís en un cuadro, como el motivo de un rechazo, lo perdés.** Un cuadro abierto no cuenta como algo sin guardar; en un mantenimiento y con términos nuevos, sí. `F/src/auth/AuthProvider.tsx` (`keepScreen`).
- **Si pegás un texto más largo que el permitido, se corta sin avisar** (O26). Es de toda la aplicación. `F/src/shared/ui/input.tsx`, `textarea.tsx`, `FormField`.
- **En el celular no se puede escribir una fecha u hora:** se abre el teclado de números, sin «/» ni «:». `DateField`, `DateTimeField`, `TimeField`.
- **Un número se ve redondeado y se guarda entero:** escribís 1,23456, se ve 1,235. `NumberField`, `PercentField`.
- **«Ver lo nuevo» puede dejar a la vista lo que habías escrito mal.** El borrador inválido tapa el valor nuevo. Los seis campos con borrador.
- **Quedan botones chicos para el dedo, de menos de 44 px:** íconos, casillas, quitar un filtro e (i).
- **Si los datos de referencia vinieran mal, la aplicación quedaría en blanco.** `FormatProvider` falla fuera de toda `ErrorBoundary`.
- **Si el servidor contesta algo que no es JSON, la pantalla no avisa.** Se reintenta y se pierde. `httpClient`.
- **En la computadora, el ⋮ va a la izquierda de los botones y el dibujo lo pone a la derecha;** en el celular, «Dar de baja» va a la derecha y el dibujo lo tiene a la izquierda. Son piezas de toda la aplicación. `Page.tsx`, `ConfirmDialog.tsx`.
- **Hoy no se notan, pero siguen en la pieza:** `MoneyField` cambia la moneda al vaciar el importe; `PhoneField` y `TaxIdField` quedan inválidos al vaciar un opcional; `TaxIdField` oculta un tipo fiscal dado de baja; `CountrySelect` suelto se anuncia «País» y no con su rótulo; `useMediaQuery` no se actualiza al cambiar la consulta.

## Por dentro

Nada de esto lo nota quien usa la aplicación.

**Guardar, buscar y rendir**

- **Si algo falla justo después de guardar, un reintento puede crear dos veces.** Una excepción o un 5xx después del commit libera la clave de idempotencia. La respuesta repetida, además, solo repone `Location`.
- **El envío de correos y mensajes va de a uno por copia** (`OutboxDrain.cs`), y `messaging.drain-outbox` no declara su plazo: en un pico puede cortarse a los 60 s y reintentar.
- **El Inicio vuelve a consultar cada empresa al revalidar, y el chat cuenta todos sus mensajes.** `OrganizationUserPendingItems.cs`, `WhatsAppConversationReader.cs`.
- **Las búsquedas con RLS no usan los índices de trigramas:** el directorio tarda 163 ms con 200.000 fichas y el filtro de contactos por etiqueta, 20 ms con 20.000. Descartado hasta que una medición real lo pida (KAN-277). Las salidas: una excepción `SECURITY DEFINER` y una tabla de etiquetas con `(TenantId, TagLower, CustomerId)`.
- **Faltan dos índices:** uno por `StorageKey` para limpiar los adjuntos del Asistente (KAN-18), y uno parcial de entradas sin procesar sobre `identity."WhatsAppMessages"`, con `CREATE INDEX CONCURRENTLY` (KAN-187).
- **La lista de formularios une con las respuestas aunque quien mira no las vea.** `FormListBuilder`.
- **Cada mensaje de una difusión hace una consulta por clave primaria.** Medirla si se sube el ritmo. `WhatsAppCloudClient`.
- **Un guardado del tablero en vuelo puede quedar después de la baja de la cuenta,** solo con tarjetas ocultas y conteos. Volver a mirar la cuenta en la transacción.
- **La búsqueda recibe caracteres invisibles sin normalizar,** y un instante en la dirección sin offset daría un 500 (hoy ninguna ruta recibe uno).
- **`MoneyJsonConverter` acepta importes que ni el front ni `numeric(19,4)` pueden guardar.**
- **Quedan tablas de contadores separadas:** `RateLimitCounters`, `MessageQuotaBuckets`, `WhatsAppCodeQuotas`, `FormMetaCallCounters` y los cupos diarios de IA (KAN-461). Los hashers ya son uno.
- **`RemoveByAccountAndPhoneAsync` cambia `app.tenant_id` con `set_config` dentro de la transacción de quitar un teléfono** (KAN-13). Está acotado y probado por `WhatsAppPhoneLinkObserverTests`. Decidir si se escribe como excepción en [multitenancy](rules/multitenancy.md) o se guarda el número en el vínculo y se borra después del commit, que pierde la atomicidad.
- **`FormVersionCreator` edita publicaciones que ya existen.** Hay que partir `FormPublicationService`, que está en el tope de 8 dependencias.
- **La revisión de una importación copia la respuesta del servidor a `useState`.** Pasarla a `useQuery` es un rearmado con riesgo. `useCatalogImport.ts`.

**Datos, claves y formatos**

- `mt_app` puede escribir en los once catálogos globales de `platform`, porque el arranque los siembra con ese rol. Cerrarlo pide sembrar con `mt_owner`. `RestrictRuntimeReferenceAndAuditPrivileges`, `RuntimeRoleTableGrantsTests`.
- El diff de auditoría oculta por el nombre del campo, no por su tipo.
- Una respuesta pública cambia según `Accept-Language` sin `Vary`, y `If-None-Match` no admite listas ni ETag débiles.
- La metadata de un `Error` puede repetir `status`, `title` o `type` en el ProblemDetails.
- Un `DateTime` sin tipo sale con Z, y uno local se convierte con la zona del servidor.
- `DisplayFormatter` cubre 5 de los 23 formatos; los demás se exponen cuando un correo o WhatsApp los necesite.
- `Culture.Create` rechaza separadores de miles que son espacios: sumar `fr-FR`, `pt-PT`, `ru-RU` o `pl-PL` frena el arranque.
- `LongDatePattern` ya no se usa: se borra en un despliegue posterior ([ADR 0060](decisions/0060-dos-versiones-conviven.md)). `cultures.source.json`, `generar.mjs`, `Culture.cs`, `CultureConfiguration.cs`, `ReferenceDataHttpResponse.cs`.
- El importador de secretos los pasa por la línea de comandos y no copia el ClientId de Google ni la cuenta de Gmail (`importar-desde-arquitecturabase.ps1`). `verificar.ps1` no revisa las tres contraseñas de la base.
- La fuente Contactos no publica su definición, y el front fija la versión 1. `useCatalogFilters.ts`.

**Módulos y trabajos de fondo**

- **Nadie recibe un aviso si un mensaje termina en `failed.*`.** El chequeo de salud mira la conexión, no esas colas. El vigía anterior era de Wolverine (KAN-428).
- **Una copia que muere mientras sincroniza el catálogo de trabajos frena el arranque de las demás hasta 10 minutos.** Ante `DistributedLockTimeoutException`, seguir sin sincronizar. `ScheduledJobCatalogSync.StartAsync`.
- La retención de comentarios del MCP borra de a 1.000 por organización: con mucho volumen, medir y acotar el descubrimiento.
- Falta el retiro de prueba de WhatsApp con su [guía](guides/quitar-whatsapp.md), que además no cuenta dos tablas. Sin el Asistente o sin los dos módulos, dos controles quedan sin caso (`ModuleLimitArchitectureTests`).
- Los servicios de bot y de números de Organización y Plataforma siguen duplicados en su forma (T01-03).
- El conductor puede lanzar una tarea que ya tomó otro chat. `carril.mjs`, `etapa.js`.
- Si una acción del Asistente usara filas (`Items`), sus campos le llegarían al modelo sin rótulo traducido. Hoy ninguna las usa. `AssistantActionTools.Describe`.
- `SpreadsheetScanner` no usa un sufijo de la lista de [capas y flujo](rules/capas-y-flujo.md).

**Pruebas**

- **Controles que dejan pasar algo:** `NoManualFormattingTests` no ve `$"{monto}"`; `SensitiveToStringLoggingTests` no mira respuestas, nombres ni listas; `VersionedContractTests` no ve un DELETE sin cuerpo; nadie frena `: any`; el chequeo de `double` solo mira subclases de `Entity`; `ErrorCodeTests` no detecta claves huérfanas; las guardas de guardado no ven `TransactionScope` ni SQL por ADO; la de formato no ve `toLocaleTimeString`, `Date()` ni `toPrecision`; y `SearchIndexTests` no incluye WhatsApp ni el Asistente.
- **Pruebas que faltan o que podrían frenar más:** que cada zona del catálogo exista en el servidor; los hooks compartidos; `0,082` y «8,2 %» en los dos repos; `decimalText` en `format-cases.json`; una acción `dialog` sin su diálogo (`coverage.test.ts`); en `FormRecordsTests`, el 404 con un formulario propio y el total real; en `FormRecordsVolumeTests`, las tandas siguientes del Excel.
- **Quitar Formularios de una copia no se probó con las carpetas.** Se probó entero una vez, en la E14. La [guía](guides/quitar-formularios.md) está al día y `ModuleRemovalGuideTests` controla que no le falte ningún archivo.
- **Pueden fallar de a ratos:** `ScheduledJobClusterTests`, por sus esperas fijas; `FormPublicationsTests`, porque un host procesa publicaciones de otras clases; las de plan de consulta, que dependen de lo que sembraron otras; y las del front con la PC cargada (`src/test/setup.ts` espera 3 s).
- **Ejemplos del contrato:** faltan los de `recipientFilters` (`NotReachableYet`) y los avisos de datos de las personas; `identity.json` no es una respuesta grabada y obliga a `fragmentExamples`. `ProblemDetails` está escrito a mano aunque ya se genera.
- **Herramientas:** `verificar.mjs --clase` pide el nombre completo y, si no encuentra la clase, dice «0 de 0». Los `e2e-completo-*.mjs` todavía usan selectores viejos del ⋮, y a la galería de la 8b le falta `dailyResetTimeZoneId`.
- Escribir en [tests](rules/tests.md) cuándo se usa `ManualJobsFixture`, y en [paginado y búsqueda](rules/paginado-y-busqueda.md), que resolver un nombre no pasa por `ApplySearch`.

**Documentación y dibujos**

- La skill `arquitectura-ia` todavía nombra `IAssistantTool`, que ya no existe. Falta nombrar `EditableTable` donde se dice que «una tabla es DataTable o List».
- La compilación reescribe `docs/contracts/*.json` con otros finales de línea, y Git los muestra como cambiados. Se arregla en `.gitattributes`.
- `InvitationPage` pasa el enlace de la invitación a estado local en un efecto: `oxlint` lo avisa. El token no puede llegar a la primera consulta mientras siga en la dirección.
- **Dibujos que faltan:** la tarjeta de una acción mientras lee y con error; al importar un catálogo, pegar en uno tipado, las listas vacías y «Aplicar» sin errores; el «+» apagado con 20 datos y «Datos» vacío o cargando; el Excel con «Por resolver»; la organización en mantenimiento y la que ya terminó y pide recargar, en compu y en celular (`Perfil-Suspendido` y `M-Perfil-Suspendido` dibujan solo la suspendida, la que está en revisión y la cerrada). `FRM-Respuestas-21` enlaza a un tablero que no existe.
- Los hallazgos bajos de la revisión externa del 27/11 que ninguna tarea tomó están en `.local/antigravity/verificacion/00-verificacion.md`, fuera de Git.

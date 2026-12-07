# E17 · Ciclo de vida: dar de baja, reactivar, borrar y copiar (spec)

**Estado:** cerrado · se cerró el 2026-12-07 con el código listo ([hoja de ruta](../2026-09-27-plan-de-desarrollo.md)); falta la verificación, el segundo hito, que sigue la [sección del backlog](../../backlog.md#verificación-de-la-etapa-17-ciclo-de-vida), y la prueba con Meta va en la I1 de la 10. Lo que vale hoy está en [Formularios](../../features/formularios.md#ciclo-de-vida-y-copiar-e17) y, el retiro de los Flows, en [WhatsApp](../../features/whatsapp.md); su plan se retiró al cerrar y queda en la historia de git. Era la spec de la etapa 17 del bloque (decisiones 34, 74 y 78), con el [formato](plantilla.md) de las etapas. En ArquitecturaBase está programado y revisado; copiar no existe allá.

## Qué leer

Antes de empezar, en este orden:

1. **Lo anterior:** la [spec de la E14](14-formularios.md): T4, T7, T8, la §3 (`FormDefinitionStates`, `FormPublications` y `WhatsAppFlowBindings`), la §6, puntos 4 y 6, y la §14 (errores de Meta); la [E15](15-respuestas.md): las dos rutas de la lista, y la [E16](16-datos-de-las-personas.md): los filtros por destinatario, que se copian.
2. **Decisiones** de la hoja de ruta: 23, 34, 35, 43, 74, 78, 79, 88, 112, 131, 132, 175, 186, 225, 261 a 264, 269 (los principios del traspaso 17), 270 (ninguna regla de negocio fija en el código) y 275.
3. **Fichas:** [guardado](../../rules/guardado.md), [concurrencia](../../rules/concurrencia.md), [multitenancy](../../rules/multitenancy.md), [modulos-habilitados](../../rules/modulos-habilitados.md), [modulos](../../rules/modulos.md), [persistencia-ef](../../rules/persistencia-ef.md), [idempotencia](../../rules/idempotencia.md), [auditoria](../../rules/auditoria.md), [api-http](../../rules/api-http.md), [permisos](../../rules/permisos.md), [result-y-errores](../../rules/result-y-errores.md), [textos-y-traducciones](../../rules/textos-y-traducciones.md), [logs](../../rules/logs.md) y [tests](../../rules/tests.md), y la [0068](../../decisions/0068-acciones-del-asistente.md) con su [receta](../../guides/agregar-una-accion-al-asistente.md), por las acciones del asistente.
4. **Código para copiar:** la columna «Copia de» de los [pasos](#pasos).
5. **Referencia de producto,** solo para leer: en `git show 022f3686:docs/plans/2026-10-23-traspaso-multitenant/`, el anexo C §4 (V-01 a V-07), el anexo D (`BA1-A` a `BA5`) y el anexo E §2.4 (R1021a). Lo que dice de Meta está en `src/ArquitecturaBase.Domain/Modules/WhatsApp/WhatsAppFlowBinding.Deprecation.cs` y en `WhatsAppFlowClient.Deprecation.cs`, solo para leer.

## Qué se construye

**Dar de baja:**
- guarda quién y cuándo, y deja de ofrecer el formulario. Pide `forms.publish`;
- conserva la versión activa, que usa la planilla. Los envíos abiertos conservan su versión y se responden hasta vencer. Las respuestas y la numeración siguen igual: una respuesta que llega después de la baja se guarda;
- con una publicación abierta, responde `Forms.Publication.InProgress`;
- **un solo filtro de disponibilidad** deja de ofrecer los dados de baja y los borrados. Hoy lo usa el envío desde el chat, y toda etapa que ofrezca formularios usa el mismo;
- no borra nada, y se puede seguir editando el borrador.

**Reactivar** es publicar el borrador actual: versión nueva y Flows nuevos aunque el borrador no cambie, porque los Flows viejos no se pueden recuperar. Sigue dado de baja hasta que se confirma la versión nueva, y si falla, sigue dado de baja. La numeración continúa. Pide `forms.publish`. Publicar desde un editor abierto antes de la baja no la deshace sin querer: el chequeo dice que reactiva y el servidor responde 409 si quien publica no lo sabe (decisión del usuario del 2026-12-07).

**Borrar:**
- dice «Borrar» en el ⋮, «¿Borrar «…»?» en el diálogo y «Borramos «…».» en el aviso. Nunca «Eliminar»;
- es lógico, y solo se puede sin respuestas, sin envíos abiertos ni respuestas en proceso, y sin publicación en curso. Pide `forms.manage`;
- no borra versiones ni evidencias del canal. Si llegó a publicarse, sus Flows se deprecan;
- el prefijo queda reservado dentro de la organización;
- un formulario borrado no frena quitar un campo, borrar una opción, dar de baja un catálogo ni cambiar o dar de baja un dato de las personas, y sale de «Lo usan», también del de un dato. Uno dado de baja sigue contando.

**Copiar** (74): crea uno nuevo en borrador con el borrador del original, nombre y prefijo propuestos, que se pueden cambiar. Pide `forms.manage`, y sirve también con uno dado de baja. **Copia el borrador tal cual, con sus identidades:** un `FieldId` vale solo dentro de su formulario, así todo lo que apunta a una pregunta sigue apuntando bien. Las preguntas de catálogo apuntan a los mismos catálogos, sin duplicarlos, con su presentación propia y sus filtros. No copia versiones, respuestas ni publicaciones. Copiar no exige que el borrador esté completo: eso se comprueba al publicar.

**Deprecar los Flows en Meta:**
- **es de WhatsApp:** Forms no llama a Meta ni escribe en WhatsApp;
- **Forms dice qué versiones ya no se usan:** las reemplazadas, las de una publicación `Failed`, que pudo dejar un Flow publicado en otra WABA, también una descartada a mano (225), que pudo dejarlos publicados en todas, y las de un formulario dado de baja o borrado. Una publicación abierta del formulario suspende esa respuesta: si falla, la versión activa sigue en uso;
- WhatsApp espera a que no queden sesiones vigentes ni respuestas recibidas a tiempo sin capturar. Nunca lo deduce porque no ve sesiones: lo comprueba bajo el bloqueo del binding;
- cada binding se deprecia con su reserva, su número de turno y su estado. Lo incierto queda «Sin confirmar» y se consulta por id, nombre técnico y WABA antes de repetir. Todo 4xx también se consulta;
- cada respuesta de Meta se clasifica en definitiva, transitoria o desconocida. Un rechazo no se repite para siempre: se intenta cuatro veces, con esperas de 5, 15 y 30 minutos entre una y otra, y después del cuarto rechazo queda «No se pudo», a la vista, y no frena nada del formulario.

**La lista «Formularios»** (79): el filtro «Estado», la pieza con su botón y sin cantidades (262), suma «Dados de baja», junto a Activos (publicados y borradores), Publicados y Borradores. No es una vista aparte. Al ordenar por el estado, los dados de baja van después de los activos, al final de su circuito (264). Quien solo ve respuestas también lo tiene, porque si no, no llegaría a las respuestas de un dado de baja.

## Pantallas

Aprobados en el lienzo v151, con el armado de ArquitecturaBase (131 y 132), y redibujados con los traspasos 10 (v168), 15 (v175) y 18, que suma las preguntas del editor con el tipo y «Obligatoria» en sus columnas (263) y el panel en dos grupos (275); la v169 lleva la hoja «Filtros» del teléfono a pantalla completa y sin cantidades (144 y 164). Los vigentes son los del lienzo v187, aprobados el 2026-11-26 (decisión 286). El ciclo completo va como recorrido de la guía, `dar-de-baja-y-reactivar`. Muestran solo lo que existe hasta acá (78).

| Tablero | Qué muestra |
|---|---|
| `FRM-Formularios-17` y `M-FRM-Formularios-17` | la lista, con «Dados de baja» en el filtro «Estado» y el ⋮ de cada fila |
| `FRM-Editor-Baja` y `M-FRM-Editor-Baja` | el formulario dado de baja: el estado en la banda, con su ⓘ, lo que pasa en WhatsApp, «Reactivar» en el lugar de «Publicar», el ⋮ y «Agregar título» (88) |
| `FRM-Dar-De-Baja` | el diálogo, en dos columnas, «Deja de pasar» y «Se conserva» (con los envíos abiertos, que se pueden responder hasta que vencen), y debajo, lo que pasa en WhatsApp (213) |
| `FRM-Reactivar-Eliminar` | reactivar y borrar, sobre el formulario. El nombre del tablero queda |
| `FRM-Copiar` | el diálogo, con el nombre y el prefijo propuesto |

**El formulario dado de baja:** la banda dice «De baja · versión 2», y su ⓘ, «Lo dio de baja Ana Gómez el 09/10/2026, 10:12.» y qué pasa en WhatsApp (175). «Sin confirmar en WhatsApp» y «No se pudo deprecar en WhatsApp» van al lado, en la banda. Sin cartel en el cuerpo (avisos, 25/10).

**Al reactivar, la etiqueta** dice, como en la E14: «Publicando la versión 3», «Sin confirmar · versión 3», «Necesita revisión · versión 3» o «No se pudo publicar la versión 3», con «Consultar publicación», «Repetir el mismo intento», «Salió», «No salió» y, con «Sin confirmar», «Descartar esta publicación» (225) en la banda solo cuando hacen falta; descartar la deja dada de baja; «Salió» y «No salió» piden confirmar, como en la E14 (186). «Reactivar» apagado dice su motivo, como «Publicar en WhatsApp». La ⓘ sigue diciendo quién lo dio de baja, y con la versión confirmada, por la consulta o por «Salió», la etiqueta pasa a «Publicado · versión 3».

**Reactivar (131):** se abre en el formulario, también desde la lista. «Problemas», si hay alguno, con «Ir a la pregunta», y «Qué se publica»: Próxima respuesta, Borrador, Preguntas y lo que cambió. El botón dice «Reactivar con la versión 3» y queda grisado si hay problemas.

**Borrar:** «¿Borrar «…»?», con una frase (213): «Deja de aparecer en la lista, no se puede volver a usar y el prefijo REC queda reservado.». Si llegó a publicarse suma «En WhatsApp no se deshace: sus Flows se deprecan cuando no queden envíos abiertos.». Si cambió la situación, lo dice en la franja y «Borrar» queda grisado. Con respuestas, en el ⋮ queda grisado con «Tiene respuestas y no se puede borrar.» (132), y con envíos abiertos, con «Tiene envíos abiertos y no se puede borrar.» (43 y 132).

**Estados dibujados:** la lista con sus filtros y las acciones de un publicado, un borrador, un dado de baja y mientras se publica; «Solo puede publicar», «Solo lectura», «Quien solo ve respuestas» y sus dados de baja. El dado de baja, ya deprecado, sin confirmar y «No se pudo deprecar»; reactivando: publicando, sin confirmar, en revisión y que no salió (175). Dar de baja con y sin envíos abiertos, consultando, mientras trabaja y con error. Reactivar con y sin cambios, comprobando, con algo que corregir y mientras trabaja. Borrar un borrador, un publicado, mientras trabaja y con error. Copiar, sin nombre, con el prefijo ocupado y mientras copia.

**Mandan sobre esta spec en:**
- **Una acción que no se puede usar** queda grisada, con el motivo en su tooltip, también en el ⋮ (43); en el teléfono lo abre un toque, sin texto debajo (211). Sin el permiso, no se dibuja.
- **Si no se sabe si la baja o el borrado salió,** la pantalla vuelve a leer sola, sin pisar lo escrito (43).
- **Las fichas del front:** la fecha y la hora completas, y sin rótulos que expliquen.
- **Copiar** abre el editor del formulario nuevo.
- **Valen las de toda la app** (160 a 164, 173 a 175 y 180): lo que carga no salta, decidir a propósito, ninguna elección se descarta en silencio, mucho texto con jerarquía, sin parecer plantilla y con la escala de ArquitecturaBase, el texto largo entero y el estado dicho una vez.

## Contrato

Son rutas de `/api/organization/forms`, con `[Access(Access.Business)]` y `[FeatureGate("forms")]`. Van en `FormsContractContributor.cs`, con ejemplos exportados de una corrida real.

| Ruta | Permiso | Pide | Devuelve |
|---|---|---|---|
| `GET /{id}/lifecycle` | `forms.read` | — | `{openSends, lastExpiresAtUtc?, recordCount?, retirement?{state, deprecatedAtUtc?}}`: lo que muestran los diálogos, leído al abrirlos; `recordCount` es `null` sin `formrecords.read` |
| `POST /{id}/deactivation` | `forms.publish` | — | 200 `{deactivatedAtUtc}` |
| `DELETE /{id}` | `forms.manage` | `version` | 204 |
| `GET /{id}/copy-proposal` | `forms.manage` | — | 200 `{name, prefix}` |
| `POST /{id}/copies` | `forms.manage` | `{name, prefix}`, con `[Idempotent]` | 201 `FormDetailResponse` + Location |

`retirement.state` es `Pending`, `Uncertain`, `Deprecated` o `NeedsAttention`; `null` si nunca hubo un Flow. Entre varias versiones prima `NeedsAttention`, después `Uncertain` y después `Pending`.

**Dar de baja no lleva `version`:** la baja va en la fila de estado, que no es `IVersioned` (T7), y la protege el estado, bajo su bloqueo: dos a la vez dan `AlreadyDeactivated`.

**Rutas que cambian:**

| Ruta | Qué suma |
|---|---|
| `GET /` y `GET /filter-counts` | `status` suma `deactivated`, y `all` son los activos; `filter-counts` suma `deactivated`, para el resumen («4 activos · 1 dado de baja»). `sort=status` pone los dados de baja al final (264). Cada fila suma `deactivatedAtUtc?` y `hasRecords` (`LastRecordNumber > 0`); una publicada o dada de baja, `openSends`, para el motivo de «Borrar», y una dada de baja, `retirement?` |
| `GET /overview` | suma `status` (`active`, `deactivated`), y cada fila, `deactivatedAtUtc?` |
| `GET /{id}` | suma `deactivated?{byName, atUtc}`, `hasRecords` y `retirement?` |
| `POST /{id}/publication-checks` y `POST /{id}/publications` | sobre un dado de baja, `NothingToPublish` no aplica. `publication-checks` suma `nextRecordNumber`, la próxima respuesta, y `reactivates`; `publications` suma `reactivate` (409 `General.ConcurrencyConflict` si no coincide). Reactivar se sigue con `GET /{id}/publications/{publicationId}`, sin cambios |

**Puertos** (en `Application/Interfaces/Integrations/StructuredData/`):

```csharp
// WhatsApp → Forms (suma a IStructuredFormSource, implementa Forms)
Task<IReadOnlyList<Guid>> FilterRetiredAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct);
// Forms → WhatsApp (suma a IStructuredFormChannel, implementa WhatsApp)
Task<IReadOnlyList<StructuredRetirementState>> GetRetirementAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct);
```

`StructuredRetirementState(VersionId, OpenSends, LastExpiresAtUtc?, State, DeprecatedAtUtc?)`. Sin WhatsApp devuelve una lista vacía; sin Forms, ninguna versión está retirada y no se depreca nada. Las dos se leen fuera de toda transacción.

**Errores** (en `Domain/Forms/FormDefinitionErrors.cs`, con sus textos en `FormsTexts.resx` y `.en.resx`):

| Código | Tipo | Cuándo |
|---|---|---|
| `Forms.Definition.AlreadyDeactivated` | Conflict | ya está dado de baja |
| `Forms.Definition.NotPublished` | Conflict | dar de baja uno sin versión activa |
| `Forms.Definition.HasRecords` | Conflict | borrar uno con respuestas |
| `Forms.Definition.HasOpenSends` | Conflict | borrar con envíos abiertos o respuestas en proceso |

`Forms.Publication.InProgress` vale también para dar de baja y borrar. En copiar valen los de la E14: `Forms.Definition.PrefixTaken` y `PrefixInvalid`. Borrar con otra versión da `General.ConcurrencyConflict`, y un formulario borrado responde `Forms.Definition.NotFound`.

## Datos

Dos migraciones aditivas, `FormLifecycle` y `FormLifecycleDeprecationIndex`. Sus columnas se agregan y se escriben en el mismo despliegue: es la excepción de la [0060](../../decisions/0060-dos-versiones-conviven.md), anotada en la migración, porque todavía no hay despliegue (la E10 va después del bloque, 123) y volver a la imagen anterior no aplica.

| Tabla | Columna | Tipo | Regla |
|---|---|---|---|
| `FormDefinitionStates` | `DeactivatedAtUtc`, `DeactivatedByUserId` | timestamptz?, uuid? | van acá por T7: dar de baja no le da un 409 falso a quien edita. Reactivar los limpia en la UoW que activa la versión. Por `DeactivatedByUserId`, la tabla entra en `FormsPersonalDataPurgeTests` [E12]: se conserva como la autoría, igual que los `*ByUserId` de la E14 |
| `FormDefinitions` | `IsDeleted`, `DeletedAtUtc`, `DeletedBy` | bool, timestamptz?, uuid? | `ISoftDeletable`. El índice único del prefijo no se filtra: queda reservado |
| `WhatsAppFlowBindings` | `DeprecationState` | texto? | `Pending`, `Uncertain`, `Deprecated` o `NeedsAttention` |
| `WhatsAppFlowBindings` | `DeprecationInFlight` | bool | se commitea antes de llamar a Meta |
| `WhatsAppFlowBindings` | `DeprecationFence` | bigint | el número de turno de cada reserva |
| `WhatsAppFlowBindings` | `DeprecationLeaseExpiresAtUtc`, `DeprecationNextCheckAtUtc`, `DeprecatedAtUtc` | timestamptz? | — |
| `WhatsAppFlowBindings` | `DeprecationFailureCount` | int | cuenta los rechazos: espera 5, 15 y 30 minutos, y con el cuarto queda `NeedsAttention` |

Índice parcial en `WhatsAppFlowBindings` sobre `(TenantId, DeprecationNextCheckAtUtc)`, solo lo publicado y sin deprecar, para que el worker no recorra lo que ya terminó. La baja no pasa por el interceptor de auditoría, así que el servicio la registra con `IAuditLog`.

## Pasos

Abreviaturas: `D/`, `A/`, `I/` y `P/` son las capas del back; `F/`, el front, y `[E14]`, un archivo que deja esa etapa.

**Back:**

| # | Qué hace | Archivos | Copia de | Test |
|---|---|---|---|---|
| B1 | Columnas, dominio, errores y los textos de los permisos | suma a `D/Forms/FormDefinition.cs`, `FormDefinitionState.cs` y `FormDefinitionErrors.cs` [E14]; `I/…/Configurations/`; la migración; en `Permissions{,.en}.resx`, `forms.manage` suma «copiarlos y borrarlos» y `forms.publish`, «darlo de baja y reactivarlo» | `D/Assistant/AssistantOrganizationSettings.cs` | transiciones; prefijo reservado después de borrar; hacia atrás; `PermissionTextsTests` |
| B2 | El filtro de disponibilidad, uno solo: decide en memoria, y el mismo filtro en SQL es privado del reader, porque Application no expone expresiones ([capas-y-flujo](../../rules/capas-y-flujo.md)) | `A/Modules/Forms/Services/FormAvailabilityPolicy.cs`, `I/Modules/Forms/Persistence/Readers/FormAvailabilityQueryFilters.cs`; suma a `FormStructuredSource.cs`, `IFormReader.cs` y `FormReader.cs` [E14] | `FormCatalogFiltersPolicy.cs` [E12], `FormRecordQueryFilters.cs` [E15] | dado de baja y borrado no se ofrecen; la captura de un envío abierto se guarda; la política y el filtro dan lo mismo |
| B3 | Dar de baja, bajo el bloqueo de la fila de estado, con `IAuditLog` | suma a `FormDefinitionService.cs` [E14] | `FormPublicationService.cs` [E14] | publicación abierta; dos a la vez; un editor abierto no recibe 409 |
| B4 | Reactivar | suma a `FormPublicationService.cs` y `FormVersionCreator.cs` [E14] | esos mismos | sin cambios publica igual; sigue de baja hasta confirmar; «Salió» también la confirma; si falla, sigue de baja; numeración continua |
| B5 | Borrar: lo del canal se lee antes de la UoW, y lo de Forms se comprueba bajo el bloqueo | suma a `FormDefinitionService.cs` | esos mismos | con respuestas, con envíos, con publicación; borrador y publicado; `usedByCount`, `FieldInUse`, `ItemInUse`, `Forms.PersonData.InUse` y «Lo usan» no cuentan lo borrado; un envío que se cruza queda `Rejected`, a la vista |
| B6 | Copiar | `A/Modules/Forms/Services/FormDefinitionCopyCreator.cs`; suma a `FormPrefixResolver.cs` [E14] | `FormVersionCreator.cs` [E14] | identidades, catálogos, presentación y filtros iguales; prefijo ocupado; idempotencia; de un dado de baja; sin versiones ni respuestas |
| B7 | Decir qué versiones ya no se usan | suma a `FormStructuredSource.cs` e `IFormReader.cs` | `FormStructuredSource.cs` [E14] | reemplazada, `Failed`, de baja y borrada; la activa no; una publicación abierta suspende |
| B8 | Binding: reservar, marcar, registrar y verificar | suma a `D/WhatsApp/WhatsAppFlowBinding.cs` [E14] y a `D/WhatsApp/WhatsAppErrors.cs` | las transiciones de publicación del binding [E14] | un turno viejo no escribe; `InFlight` se vuelve «Sin confirmar»; los cuatro intentos y sus tres esperas |
| B9 | La deprecación en sus fases, cada una con una UoW | `A/Modules/WhatsApp/Interfaces/Services/IWhatsAppFlowDeprecationService.cs`, `WhatsAppFlowDeprecationService.cs` | `IWhatsAppFlowPublicationService.cs` [E14] | sesión vigente; respuesta a tiempo sin capturar; otra WABA; sin token; el token no entra en la identidad |
| B10 | Hablar con Meta | suma a `I/Modules/WhatsApp/WhatsAppFlowClient.cs` [E14] | el mismo | 2xx, 4xx, 5xx, 429, timeout y cuerpo ilegible; clasificación; ya deprecado |
| B11 | El worker, por organización | `I/Modules/WhatsApp/WhatsAppFlowDeprecationWorker.cs` | `WhatsAppBroadcastWorker.cs` y `TenantJobRunner.cs` | una organización con falla no frena a las demás; con el reloj de prueba al vencer; con WhatsApp apagado no llama a Meta, y al prenderlo depreca; una copia con otro anillo no toma nada |
| B12 | Rutas y puertos | suma a `P/Modules/Forms/Controllers/BusinessFormsController.cs`, `Contracts/CopyFormHttpRequest.cs`, `FormsContractContributor.cs`, los apagados `I/StructuredData/DisabledStructuredFormSource.cs` y `DisabledStructuredFormChannel.cs` y `WhatsAppStructuredFormChannel.cs` | esos mismos [E14] | cada ruta con 401, 403, feature apagada = 404, 409; dos permisos distintos; ejemplos exportados; aislamiento, en `Modules/Forms/RouteIsolationMatrixTests.cs` |
| B13 | Acciones del asistente: `forms.deactivate@1` (`Dialog`, `FRM-Dar-De-Baja`) y `forms.remove@1` (`RemoveConfirmation`), con su efecto en WhatsApp | `A/Modules/Forms/Services/FormDefinitionActionSource.cs`, nueva (la E14 no declara acciones), registrada en `FormsModule.cs`; sus textos `Action.*` en `FormsTexts{,.en}.resx`; su escenario | `RoleActionSource.cs` | los de arquitectura de las acciones y la batería genérica |

**Front:**

| # | Qué hace | Archivos | Copia de | Test |
|---|---|---|---|---|
| F1 | Tipos y llamadas | suma a `F/src/modules/forms/api/forms.ts` [E14] | la API de la E16 | zod estricto con los ejemplos |
| F2 | La lista: filtro y ⋮ | suma a la lista [E14] | su tablero | las acciones por estado y permiso; Borrar grisado con respuestas; «Reactivar» abre el formulario con su diálogo; quien solo ve respuestas |
| F3 | Los diálogos | `components/LifecycleDialogs.tsx` | su tablero | releer si no se sabe si salió; error en el diálogo; botones según la 43 |
| F4 | Copiar | `components/CopyFormDialog.tsx` | su tablero | prefijo ocupado en su campo; abre el editor |
| F5 | El formulario dado de baja | suma al editor [E14]: la ⓘ con la baja en una frase, «Reactivar» y el ⋮ | su tablero | los cuatro estados de WhatsApp; al reactivar, la etiqueta de cada estado de la publicación y el motivo de «Reactivar» apagado (175); se edita y se guarda |
| F6 | Las propuestas del asistente (B13) | `useAssistantProposal` en `LifecycleDialogs.tsx` | el adaptador de Roles | todo lo propuesto se ve, y se manda lo que se ve |

## Qué verificar al arrancar

K0 lo confirmó contra el código el 2026-12-06: `CompleteAsync` y «Salió» (`ResolveAsync`) activan la versión en una UoW, donde se limpia la baja; se sabe si un binding tiene sesiones `Pending` vigentes y respuestas sin capturar; un formulario dado de baja se captura y uno borrado se rechaza; `GET /` y `GET /overview` filtran en una sola función; los filtros de una pregunta viven en el borrador y se copian solos; Meta depreca solo un Flow publicado (`POST {flow}/deprecate`), y uno `DEPRECATED` no vuelve; y como `Enter` borra `TenantKind` (#51), el worker no consulta permisos ni `IFeatureService`, que responde por una sesión: alcanza `TenantJobRunner`, y `WhatsAppModulePolicy` dice si WhatsApp está prendido.

## Lo que ya se pagó allá (no repetir)

Cada punto lleva su test, escrito durante la etapa:
1. **Un 4xx al deprecar, leído como «sin efecto»,** repetía el POST cada pocos segundos, sin que se viera (R1021a #1). Todo 4xx se consulta antes de repetir.
2. **Definiciones borradas** rompían una lectura o se contaban (#2, #3 y #12).
3. **Falta de invalidación** después de borrar o dar de baja (#4 y #7): el front invalida la lista, el formulario y el chat.
4. **El texto enviado** quedaba en la caché de mutaciones (#14).

## Decisiones tomadas (no se vuelven a preguntar)

- **El ciclo de vida entra al bloque** como E17 (34).
- **Permisos:** dar de baja y reactivar piden `forms.publish`; borrar y copiar, `forms.manage`.
- **La deprecación es por WABA de la organización,** con su token.
- **No se borran respuestas desde un formulario.**
- **Reactivar no tiene ruta propia:** es publicar, y mientras avanza la etiqueta dice el estado de la publicación (175).
- **La baja se dice en una frase** («Lo dio de baja Ana Gómez el …»), en la ⓘ de la banda (175).
- **El worker no entra con `ExecutionActor`:** deprecar no depende de los permisos de una persona, que pueden cambiar antes de que venza el último envío.
- **La cola es de WhatsApp,** sin un registro global: Forms contesta qué versiones ya no se usan.
- **Los intentos de deprecar y sus esperas** son técnicos y quedan en el código (270).
- **Lo que se hace con un formulario** va en el ⋮ de su fila (261), y su nombre abre el editor (275); el filtro es la pieza, sin cantidades (262), y toda columna ordena (264).

## Acciones del asistente

Las de B13 ([0068](../../decisions/0068-acciones-del-asistente.md)): `forms.deactivate@1` y `forms.remove@1`; un nombre parecido a varios devuelve `Forms.Definition.Ambiguous` al modelo. Copiar y reactivar no son acciones: copiar nace en borrador, y reactivar es publicar, que la IA nunca hace (0057).

## Fuera de esta etapa

- Borrar respuestas por antigüedad: rige la decisión 23.
- Lo que las etapas siguientes suman a la copia, al filtro de disponibilidad y al diálogo de dar de baja.
- Un botón para reintentar lo que quedó «No se pudo».

## Cómo se cierra

Código listo el 2026-12-07, con el conductor ([conducir una etapa](../../guides/conducir-una-etapa.md)); la verificación sigue la [sección del backlog](../../backlog.md#verificación-de-la-etapa-17-ciclo-de-vida). La **prueba real con Meta** queda pendiente hasta la I1 de la 10 (123), con el número de una organización de prueba y el tiempo para contestar en 1 hora, en su Configuración de WhatsApp (270):
1. dar de baja un formulario con un envío abierto, y responder ese envío;
2. al vencer, ver los Flows deprecados en el administrador de Meta;
3. reactivar: versión nueva, Flow nuevo y el número de respuesta siguiente;
4. borrar un formulario en borrador, y borrar uno publicado sin respuestas, que también deprecia sus Flows.

El recorrido suma copiar un formulario con un catálogo y un filtro, y publicar la copia.

| Qué | Resultado |
|---|---|
| Build del back | 0 errores y 0 advertencias (back `309a106d`) |
| Tests del back | 5989 de 5992, con Docker. `ModuleRemovalGuideTests` y `NoManualFormattingTests` se arreglaron en `64dc9ed4` y `4889437e`; `PlatformAuditOrganizationsTests` falla también sin la E17 y quedó en el backlog |
| Front | build y lint sin errores (front `d5e1840d`); 4934 de 4936: `submit-buttons` y `error-usage` se arreglaron en `3b0cfdfe` y `61943fea`, y `RecordFiltersMenu` venció por la carga y pasó solo |
| Contrato | `contracts:check` con 329 ejemplos |
| Detectores | `conformidad` dio `Forms.Definition.Ambiguous`, que ya nombran las acciones; `realinear-docs` en 0 y `estado-docs` sin nada de la etapa, con este cierre |
| Revisión | 11 revisores y los tests enteros, 31 hallazgos (2 repetidos): en el back, 13 arreglados y 7 descartados de 23, en 9 commits (`4889437e` a `5a63182a`); en el front, 7 arreglados y 1 descartado de 8, en 5 commits (`61943fea` a `5b498e8a`) |
| Última revisión | nada arreglado y 1 al backlog |
| Pregunta de producto | la de [Reactivar](#qué-se-construye), resuelta el 2026-12-07 (back `3f57cb09` y front `78c931ac`) |

### Lo que deja

- **Back:** `FormAvailabilityPolicy` y `FormAvailabilityQueryFilters`, el único filtro de disponibilidad; `FormLifecycleWriter`, `FormDefinitionCopyCreator` y `FormRetirementBuilder`; los puertos `FilterRetiredAsync` y `GetRetirementAsync`, con `StructuredRetirementState` y `StructuredRetirementRules`; `IWhatsAppFlowDeprecationService` y `WhatsAppFlowDeprecationWorker`; `StoredInstant`, en el núcleo, y las columnas de [Datos](#datos).
- **Contrato:** las rutas y los campos de [Contrato](#contrato), y las acciones `forms.deactivate@1` y `forms.remove@1`.
- **Front:** `LifecycleDialogs.tsx`, con el diálogo de dar de baja en dos columnas, a las que las etapas siguientes suman sus líneas; `CopyFormDialog.tsx` y `DeactivationDetailsDialog.tsx`.
- **Al bloque `e14/ia`** ([0074](../../decisions/0074-ia-integral-reportes-y-mcp.md)): las lecturas de formularios en el catálogo de KAN-335, con `deactivated` y `lifecycle`; al MCP (KAN-341), el ejecutor de las dos acciones.
- **Lo pendiente:** la prueba con Meta y lo que quedó para después, en la [sección del backlog](../../backlog.md#para-después-de-la-etapa-17-ciclo-de-vida).

### Cambios al contrato

- **K0 y K1 (2026-12-06):** los nombres de la etapa anterior están en el código; faltaban `AssistantActionScreen.Forms` y `AssistantRouteKey.BusinessForms` (`business.forms`), que suma B13. Los modelos van en `FormLifecycleModels.cs`, y el filtro de `overview` es `FormOverviewStatusFilter`. `StructuredRetirementState.State` es `null` mientras la versión no se marcó retirada, y una versión sin Flow no aparece.
- **Back:** `FormDefinitionState.Deactivate` devuelve `NotPublished` o `AlreadyDeactivated`, y la auditoría lleva `Deactivated` o `Reactivated`. Un turno viejo del binding es `WhatsApp.FlowBinding.StaleFence`, y el índice parcial `IX_WhatsAppFlowBindings_DeprecationDue` cubre lo publicado sin deprecar. `nextRecordNumber` es el `displayNumber` de `LastRecordNumber + 1`. El retiro vuelve a mirar una versión en uso a los 15 minutos, y una captura o una reserva, a los 5. `forms.deactivate@1` es de clase `other`, con el efecto `ChangesWhatsApp`; una propuesta `other` queda aplicada sin versión cuando su destino ya no resuelve, y `target` trae `{id, label, version}`.
- **Front:** `useIdempotentMutation` acepta `gcTime`; `formLifecycleQuery(id)`, `formPublishDisabledReason`, `offeredFormsQueryPart` e `invalidateOfferedForms` son compartidos, y `generate-contracts.mjs` acepta la clase `other`.
- **La revisión:** sin cambios HTTP; una respuesta capturada mientras se borra el formulario vuelve con `Forms.Definition.NotFound`. Internos: `IWhatsAppChannelReader.ListAccountNumbersAsync(wabaId)`, `StructuredRetirementRules.Combine`, `StoredInstant.Truncate` y `WhatsAppFlowBinding.MayBePublishedInMeta`.
- **La revisión, con la decisión del usuario del 2026-12-07:** `reactivates` en `publication-checks` y `reactivate` en `publications`, con su 409 `General.ConcurrencyConflict`.

## Requisitos previos

La E16 cerrada.

## En el multitenant

- **Datos de la organización:** la baja y el borrado van en tablas `ITenantOwned` con RLS.
- **Workers:** el de deprecación es de WhatsApp y entra por organización con `TenantJobRunner`, sin transacción abierta, con la WABA y el token de cada una (E11).
- **Permisos y cuotas:** sin permisos nuevos (`forms.manage` y `forms.publish` completan su texto), y las rutas cuentan en las cuotas generales.

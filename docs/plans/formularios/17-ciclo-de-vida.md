# E17 · Ciclo de vida: dar de baja, reactivar, borrar y copiar (spec)

**Estado:** pendiente · spec de la etapa 17 del bloque (decisiones 34, 74 y 78), con el [formato](plantilla.md) de las etapas. En ArquitecturaBase está programado y revisado; copiar no existe allá. `/plan-etapa` la contrasta con el código real cuando le toque, después de la E16.

## Qué leer

Antes de empezar, en este orden:

1. **Lo anterior:** la [spec de la E14](14-formularios.md): T4, T7, T8, la §3 (`FormDefinitionStates`, `FormPublications` y `WhatsAppFlowBindings`), la §6, puntos 4 y 6, y la §14 (errores de Meta); la [E15](15-respuestas.md): las dos rutas de la lista, y la [E16](16-datos-de-las-personas.md): los filtros por destinatario, que se copian.
2. **Decisiones** de la hoja de ruta: 23, 34, 35, 43, 74, 78, 79, 88, 112, 131, 132, 175, 186, 225, 261 (lo que se hace con una fila, en su ⋮), 262 (una sola pieza para elegir), 263 (nada debajo de otro dato), 264 (el orden de las tablas), 269 (los principios del traspaso 17), 270 (ninguna regla de negocio fija en el código) y 275 (el panel en dos grupos, y el nombre abre el editor).
3. **Fichas:**

   | Ficha | Por qué acá |
   | --- | --- |
   | [guardado](../../rules/guardado.md) y [concurrencia](../../rules/concurrencia.md) | todo bajo el bloqueo de la fila de estado; el 409 de borrar |
   | [multitenancy](../../rules/multitenancy.md) y [modulos-habilitados](../../rules/modulos-habilitados.md) | el worker entra por organización, sin transacción abierta, y salta la que tiene WhatsApp apagado |
   | [modulos](../../rules/modulos.md) | Forms y WhatsApp, por puertos neutrales |
   | [persistencia-ef](../../rules/persistencia-ef.md) | el borrado lógico y las columnas nuevas |
   | [idempotencia](../../rules/idempotencia.md) | copiar crea; dar de baja y borrar no se repiten por el estado |
   | [auditoria](../../rules/auditoria.md) | la baja vive en una fila sin auditoría: se registra a mano |
   | [api-http](../../rules/api-http.md), [permisos](../../rules/permisos.md) y [result-y-errores](../../rules/result-y-errores.md) | rutas y errores |
   | [textos-y-traducciones](../../rules/textos-y-traducciones.md) | «Dar de baja», «Reactivar» y «Borrar», nunca «Eliminar» |
   | [logs](../../rules/logs.md) y [tests](../../rules/tests.md) | el worker y qué lleva test |
   | [0068](../../decisions/0068-acciones-del-asistente.md) y su [receta](../../guides/agregar-una-accion-al-asistente.md) | las acciones del asistente de dar de baja y borrar |

4. **Código para copiar:** la columna «Copia de» de los [pasos](#pasos).
5. **Referencia de producto,** solo para leer: en `git show 022f3686:docs/plans/2026-10-23-traspaso-multitenant/`, el anexo C §4 (V-01 a V-07), el anexo D (`BA1-A` a `BA5`) y el anexo E §2.4 (R1021a). Lo que dice de Meta está en `src/ArquitecturaBase.Domain/Modules/WhatsApp/WhatsAppFlowBinding.Deprecation.cs` y en `WhatsAppFlowClient.Deprecation.cs`, solo para leer.

## Qué se construye

**Dar de baja:**
- guarda quién y cuándo, y deja de ofrecer el formulario. Pide `forms.publish`;
- conserva la versión activa, que usa la planilla. Los envíos abiertos conservan su versión y se responden hasta vencer. Las respuestas y la numeración siguen igual: una respuesta que llega después de la baja se guarda;
- con una publicación abierta, responde `Forms.Publication.InProgress`;
- **un solo filtro de disponibilidad** deja de ofrecer los dados de baja y los borrados. Hoy lo usa el envío desde el chat, y toda etapa que ofrezca formularios usa el mismo;
- no borra nada, y se puede seguir editando el borrador.

**Reactivar** es la publicación de siempre con el borrador actual: versión nueva y Flows nuevos. Usa las rutas de publicar, y `NothingToPublish` no aplica, porque los Flows viejos no se pueden recuperar. Sigue dado de baja hasta que se confirma la versión nueva, y si falla, sigue dado de baja; mientras tanto, la etiqueta dice el estado de la publicación, como en la E14 (175). La numeración continúa. Pide `forms.publish`. Publicar desde un editor abierto antes de la baja no la deshace sin querer: el chequeo dice que reactiva y el servidor responde 409 si quien publica no lo sabe (decisión del usuario del 2026-12-07).

**Borrar:**
- dice «Borrar» en el ⋮, «¿Borrar «…»?» en el diálogo y «Borramos «…».» en el aviso. Nunca «Eliminar»;
- es lógico, y solo se puede sin respuestas, sin envíos abiertos ni respuestas en proceso, y sin publicación en curso. Pide `forms.manage`;
- no borra versiones ni evidencias del canal. Si llegó a publicarse, sus Flows se deprecan;
- el prefijo queda reservado dentro de la organización. Con respuestas, Borrar queda grisado, con el motivo (132);
- un formulario borrado no frena quitar un campo, borrar una opción, dar de baja un catálogo ni cambiar o dar de baja un dato de las personas, y sale de «Lo usan», también del de un dato. Uno dado de baja sigue contando.

**Copiar** (74): crea uno nuevo en borrador con el borrador del original, nombre y prefijo propuestos, que se pueden cambiar. Pide `forms.manage`, y sirve también con uno dado de baja. **Copia el borrador tal cual, con sus identidades:** un `FieldId` vale solo dentro de su formulario, así todo lo que apunta a una pregunta sigue apuntando bien. Las preguntas de catálogo apuntan a los mismos catálogos, sin duplicarlos, con su presentación propia y sus filtros. No copia versiones, respuestas ni publicaciones. Copiar no exige que el borrador esté completo: eso se comprueba al publicar.

**Deprecar los Flows en Meta:**
- **es de WhatsApp,** por cada WABA de la organización y con su token. Forms no llama a Meta ni escribe en WhatsApp;
- **Forms dice qué versiones ya no se usan:** las reemplazadas, las de una publicación `Failed`, que pudo dejar un Flow publicado en otra WABA, también una descartada a mano (225), que pudo dejarlos publicados en todas, y las de un formulario dado de baja o borrado. Una publicación abierta del formulario suspende esa respuesta: si falla, la versión activa sigue en uso;
- WhatsApp espera a que no queden sesiones vigentes ni respuestas recibidas a tiempo sin capturar. Nunca lo deduce porque no ve sesiones: lo comprueba bajo el bloqueo del binding;
- cada binding se deprecia con su reserva, su número de turno y su estado. Lo incierto queda «Sin confirmar» y se consulta por id, nombre técnico y WABA antes de repetir. Todo 4xx también se consulta;
- cada respuesta de Meta se clasifica en definitiva, transitoria o desconocida. Un rechazo no se repite para siempre: se intenta cuatro veces, con esperas de 5, 15 y 30 minutos entre una y otra, y después del cuarto rechazo queda «No se pudo», a la vista, y no frena nada del formulario;
- corre por organización, como las difusiones, sin una persona detrás (lo dice «Decisiones tomadas»).

**La lista «Formularios»** (79): el filtro «Estado», la pieza con su botón y sin cantidades (262), suma «Dados de baja», junto a Activos (publicados y borradores), Publicados y Borradores. No es una vista aparte. Al ordenar por el estado, los dados de baja van después de los activos, al final de su circuito (264). Quien solo ve respuestas también lo tiene, porque si no, no llegaría a las respuestas de un dado de baja.

## Pantallas

Aprobados y publicados en el lienzo v151, con el armado de ArquitecturaBase (131 y 132). El ciclo completo va como recorrido de la guía, `dar-de-baja-y-reactivar`. Muestran solo lo que existe hasta acá (78).

| Tablero | Qué muestra |
| --- | --- |
| `FRM-Formularios-17` y `M-FRM-Formularios-17` | la lista, con «Dados de baja» en el filtro «Estado» y el ⋮ de cada fila |
| `FRM-Editor-Baja` y `M-FRM-Editor-Baja` | el formulario dado de baja: el estado en la banda, con su ⓘ, lo que pasa en WhatsApp, «Reactivar» en el lugar de «Publicar», el ⋮ y «Agregar título» (88) |
| `FRM-Dar-De-Baja` | el diálogo, en dos columnas, «Deja de pasar» y «Se conserva» (con los envíos abiertos, que se pueden responder hasta que vencen), y debajo, lo que pasa en WhatsApp (213) |
| `FRM-Reactivar-Eliminar` | reactivar y borrar, sobre el formulario. El nombre del tablero queda |
| `FRM-Copiar` | el diálogo, con el nombre y el prefijo propuesto |

**Redibujados con el traspaso 10, aprobados y publicados en el lienzo v168:** `FRM-Editor-Baja` y `M-FRM-Editor-Baja`, con la baja en una frase, la etiqueta de la publicación al reactivar (175) y «Agregar título» al lado de «Agregar pregunta» (88).

**Del traspaso 15** (v175): `FRM-Editor-Baja` y `M-FRM-Editor-Baja`, con «Descartar esta publicación» al reactivar (225).

**Se redibujan con el traspaso 18, tanda 2** (262 a 264 y 275):
- `FRM-Formularios-17` y su teléfono: el filtro «Estado», con su botón y sin cantidades (262), y el orden de las columnas (264);
- `FRM-Editor-Baja` y su teléfono: las preguntas, con el tipo y «Obligatoria» en sus columnas, como el editor de la E14 (263);
- los dos, con el panel de «Gestión de formularios» en dos grupos (275);
- `M-FRM-Formularios-17` y `M-FRM-Editor-Baja`: el motivo de «Borrar» apagado, en el tooltip que abre el toque, sin texto debajo (211).

**Redibujados y aprobados el 2026-11-26** (lienzo v187; decisión 286).

**Corregido en el lienzo v169:** en `M-FRM-Formularios-17`, «Reactivar» se abre sobre el formulario, como en `M-FRM-Editor-Baja` (131), y la hoja «Filtros» va a pantalla completa y sin cantidades (144 y 164).

**El formulario dado de baja:** la banda dice «De baja · versión 2», y su ⓘ dice la baja en una frase, «Lo dio de baja Ana Gómez el 09/10/2026, 10:12.», y qué pasa en WhatsApp (175). «Sin confirmar en WhatsApp» y «No se pudo deprecar en WhatsApp» van al lado, en la banda. Sin cartel en el cuerpo (avisos, 25/10).

**Al reactivar, la etiqueta dice el estado de la publicación** (175), como en la E14: «Publicando la versión 3», «Sin confirmar · versión 3», «Necesita revisión · versión 3» o «No se pudo publicar la versión 3», con «Consultar publicación», «Repetir el mismo intento», «Salió», «No salió» y, con «Sin confirmar», «Descartar esta publicación» (225) en la banda solo cuando hacen falta; descartar la deja dada de baja, y sus Flows se retiran como los de una versión que ya no se usa; «Salió» y «No salió» piden confirmar, como en la E14 (186). «Reactivar» apagado dice su motivo, como «Publicar en WhatsApp». La ⓘ sigue diciendo quién lo dio de baja, y con la versión confirmada, por la consulta o por «Salió», la etiqueta pasa a «Publicado · versión 3».

**Reactivar (131):** se abre en el formulario, también desde la lista. «Problemas», si hay alguno, con «Ir a la pregunta», y «Qué se publica»: Próxima respuesta, Borrador, Preguntas y lo que cambió. El botón dice «Reactivar con la versión 3» y queda grisado si hay problemas.

**Borrar:** «¿Borrar «…»?», con una frase (213): «Deja de aparecer en la lista, no se puede volver a usar y el prefijo REC queda reservado.». Si llegó a publicarse suma «En WhatsApp no se deshace: sus Flows se deprecan cuando no queden envíos abiertos.». Si cambió la situación, lo dice en la franja y «Borrar» queda grisado. Con respuestas, en el ⋮ queda grisado con «Tiene respuestas y no se puede borrar.» (132), y con envíos abiertos, con «Tiene envíos abiertos y no se puede borrar.» (43 y 132).

**Estados dibujados:** la lista con sus filtros y las acciones de un publicado, un borrador, un dado de baja y mientras se publica; «Solo puede publicar», «Solo lectura», «Quien solo ve respuestas» y sus dados de baja. El dado de baja, ya deprecado, sin confirmar y «No se pudo deprecar»; reactivando: publicando, sin confirmar, en revisión y que no salió (175). Dar de baja con y sin envíos abiertos, consultando, mientras trabaja y con error. Reactivar con y sin cambios, comprobando, con algo que corregir y mientras trabaja. Borrar un borrador, un publicado, mientras trabaja y con error. Copiar, sin nombre, con el prefijo ocupado y mientras copia.

**Mandan sobre esta spec en:**
- **Una acción que no se puede usar** queda grisada, con el motivo en su tooltip, también en el ⋮ (43). Sin el permiso, no se dibuja.
- **Si no se sabe si la baja o el borrado salió,** la pantalla vuelve a leer sola, sin pisar lo escrito (43). Reactivar sigue lo de publicar de la E14, con «Repetir el mismo intento» (175).
- **Lo dado de baja** es una opción del filtro «Estado», no una vista aparte.
- **Las fichas del front:** la fecha y la hora completas, y sin rótulos que expliquen; quién dio de baja y cuándo van en una frase (175).
- **Copiar** abre el editor del formulario nuevo.
- **Valen las de toda la app** (160 a 164, 173 a 175 y 180): lo que carga no salta, decidir a propósito, ninguna elección se descarta en silencio, mucho texto con jerarquía, sin parecer plantilla y con la escala de ArquitecturaBase, el texto largo entero y el estado dicho una vez.

## Contrato

Son rutas de `/api/organization/forms`, con `[Access(Access.Business)]` y `[FeatureGate("forms")]`. Van en `FormsContractContributor.cs`, con ejemplos exportados de una corrida real.

| Ruta | Permiso | Pide | Devuelve |
| --- | --- | --- | --- |
| `GET /{id}/lifecycle` | `forms.read` | — | `{openSends, lastExpiresAtUtc?, recordCount?, retirement?{state, deprecatedAtUtc?}}`: lo que muestran los diálogos, leído al abrirlos; `recordCount` es `null` sin `formrecords.read` |
| `POST /{id}/deactivation` | `forms.publish` | — | 200 `{deactivatedAtUtc}` |
| `DELETE /{id}` | `forms.manage` | `version` | 204 |
| `GET /{id}/copy-proposal` | `forms.manage` | — | 200 `{name, prefix}` |
| `POST /{id}/copies` | `forms.manage` | `{name, prefix}`, con `[Idempotent]` | 201 `FormDetailResponse` + Location |

`retirement.state` es `Pending`, `Uncertain`, `Deprecated` o `NeedsAttention`; `null` si nunca hubo un Flow. Entre varias versiones prima `NeedsAttention`, después `Uncertain` y después `Pending`.

**Dar de baja no lleva `version`:** la baja va en la fila de estado, que no es `IVersioned` (T7), y la protege el estado, bajo su bloqueo: dos a la vez dan `AlreadyDeactivated`.

**Rutas que cambian:**

| Ruta | Qué suma |
| --- | --- |
| `GET /` y `GET /filter-counts` | `status` suma `deactivated`, y `all` son los activos; `filter-counts` suma `deactivated`, para el resumen («4 activos · 1 dado de baja»). `sort=status` pone los dados de baja al final (264). Cada fila suma `deactivatedAtUtc?` y `hasRecords` (`LastRecordNumber > 0`); una publicada o dada de baja, `openSends`, para el motivo de «Borrar», y una dada de baja, `retirement?` |
| `GET /overview` | suma `status` (`active`, `deactivated`), y cada fila, `deactivatedAtUtc?` |
| `GET /{id}` | suma `deactivated?{byName, atUtc}`, `hasRecords` y `retirement?` |
| `POST /{id}/publication-checks` y `POST /{id}/publications` | sobre un dado de baja, `NothingToPublish` no aplica. Publicar sobre un dado de baja es reactivar. `publication-checks` suma `nextRecordNumber`, la próxima respuesta, y `reactivates`; `publications` suma `reactivate` (409 `General.ConcurrencyConflict` si no coincide) |
| `GET /{id}/publications/{publicationId}` | sin cambios: reactivar se sigue igual |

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
| --- | --- | --- |
| `Forms.Definition.AlreadyDeactivated` | Conflict | ya está dado de baja |
| `Forms.Definition.NotPublished` | Conflict | dar de baja uno sin versión activa |
| `Forms.Definition.HasRecords` | Conflict | borrar uno con respuestas |
| `Forms.Definition.HasOpenSends` | Conflict | borrar con envíos abiertos o respuestas en proceso |

`Forms.Publication.InProgress` vale también para dar de baja y borrar. En copiar valen los de la E14: `Forms.Definition.PrefixTaken` y `PrefixInvalid`. Borrar con otra versión da `General.ConcurrencyConflict`, y un formulario borrado responde `Forms.Definition.NotFound`.

## Datos

Una migración, `<fecha>_FormLifecycle.cs`, aditiva. Sus columnas se agregan y se escriben en el mismo despliegue: es la excepción de la [0060](../../decisions/0060-dos-versiones-conviven.md), anotada en la migración, porque todavía no hay despliegue (la E10 va después del bloque, 123) y volver a la imagen anterior no aplica.

| Tabla | Columna | Tipo | Regla |
| --- | --- | --- | --- |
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
| --- | --- | --- | --- | --- |
| B1 | Columnas, dominio, errores y los textos de los permisos | suma a `D/Forms/FormDefinition.cs`, `FormDefinitionState.cs` y `FormDefinitionErrors.cs` [E14]; `I/…/Configurations/`; la migración; en `Permissions{,.en}.resx`, `forms.manage` suma «copiarlos y borrarlos» y `forms.publish`, «darlo de baja y reactivarlo» | `D/Assistant/AssistantOrganizationSettings.cs` | transiciones; prefijo reservado después de borrar; hacia atrás; `PermissionTextsTests` |
| B2 | El filtro de disponibilidad, uno solo: decide en memoria, y el mismo filtro en SQL es privado del reader, porque Application no expone expresiones ([capas-y-flujo](../../rules/capas-y-flujo.md)) | `A/Modules/Forms/Services/FormAvailabilityPolicy.cs`, `I/Modules/Forms/Persistence/Readers/FormAvailabilityQueryFilters.cs`; suma a `FormStructuredSource.cs`, `IFormReader.cs` y `FormReader.cs` [E14] | `FormCatalogFiltersPolicy.cs` [E12], `FormRecordQueryFilters.cs` [E15] | dado de baja y borrado no se ofrecen; la captura de un envío abierto se guarda; la política y el filtro dan lo mismo |
| B3 | Dar de baja, bajo el bloqueo de la fila de estado, con `IAuditLog` | suma a `FormDefinitionService.cs` [E14] | `FormPublicationService.cs` [E14] | publicación abierta; dos a la vez; un editor abierto no recibe 409 |
| B4 | Reactivar | suma a `FormPublicationService.cs` y `FormVersionCreator.cs` [E14] | esos mismos | sin cambios publica igual; sigue de baja hasta confirmar; «Salió» también la confirma; si falla, sigue de baja; numeración continua |
| B5 | Borrar: lo del canal se lee antes de la UoW, y lo de Forms se comprueba bajo el bloqueo | suma a `FormDefinitionService.cs` | esos mismos | con respuestas, con envíos, con publicación; borrador y publicado; `usedByCount`, `FieldInUse`, `ItemInUse` con `uses: forms`, `Forms.PersonData.InUse` y el «Lo usan» de un dato no cuentan lo borrado; un envío que se cruza queda `Rejected`, a la vista |
| B6 | Copiar | `A/Modules/Forms/Services/FormDefinitionCopyCreator.cs`; suma a `FormPrefixResolver.cs` [E14] | `FormVersionCreator.cs` [E14] | identidades, catálogos, presentación y filtros iguales; prefijo ocupado; idempotencia; de un dado de baja; sin versiones ni respuestas |
| B7 | Decir qué versiones ya no se usan | suma a `FormStructuredSource.cs` e `IFormReader.cs` | `FormStructuredSource.cs` [E14] | reemplazada, `Failed`, de baja y borrada; la activa no; una publicación abierta suspende |
| B8 | Binding: reservar, marcar, registrar y verificar | suma a `D/WhatsApp/WhatsAppFlowBinding.cs` [E14] y a `D/WhatsApp/WhatsAppErrors.cs` | las transiciones de publicación del binding [E14] | un turno viejo no escribe; `InFlight` se vuelve «Sin confirmar»; los cuatro intentos y sus tres esperas |
| B9 | La deprecación en sus fases, cada una con una UoW | `A/Modules/WhatsApp/Interfaces/Services/IWhatsAppFlowDeprecationService.cs`, `WhatsAppFlowDeprecationService.cs` | `IWhatsAppFlowPublicationService.cs` [E14] | sesión vigente; respuesta a tiempo sin capturar; otra WABA; sin token; el token no entra en la identidad |
| B10 | Hablar con Meta | suma a `I/Modules/WhatsApp/WhatsAppFlowClient.cs` [E14] | el mismo | 2xx, 4xx, 5xx, 429, timeout y cuerpo ilegible; clasificación; ya deprecado |
| B11 | El worker, por organización | `I/Modules/WhatsApp/WhatsAppFlowDeprecationWorker.cs` | `WhatsAppBroadcastWorker.cs` y `TenantJobRunner.cs` | una organización con falla no frena a las demás; con el reloj de prueba al vencer; con WhatsApp apagado no llama a Meta, y al prenderlo depreca; una copia con otro anillo no toma nada |
| B12 | Rutas y puertos | suma a `P/Modules/Forms/Controllers/BusinessFormsController.cs`, `Contracts/CopyFormHttpRequest.cs`, `FormsContractContributor.cs`, los apagados `I/StructuredData/DisabledStructuredFormSource.cs` y `DisabledStructuredFormChannel.cs` y `WhatsAppStructuredFormChannel.cs` | esos mismos [E14] | cada ruta con 401, 403, feature apagada = 404, 409; dos permisos distintos; ejemplos exportados; aislamiento, en `Modules/Forms/RouteIsolationMatrixTests.cs` |
| B13 | Acciones del asistente: `forms.deactivate@1` (`Dialog`, `FRM-Dar-De-Baja`, con `forms.publish`) y `forms.remove@1` (`RemoveConfirmation`, con `forms.manage`), con su efecto en WhatsApp declarado | `A/Modules/Forms/Services/FormDefinitionActionSource.cs`, nueva (la E14 no declara acciones), registrada en `FormsModule.cs`; sus textos `Action.*` en `FormsTexts{,.en}.resx`; su escenario | `RoleActionSource.cs` | los de arquitectura de las acciones y la batería genérica |

**Front:**

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| F1 | Tipos y llamadas | suma a `F/src/modules/forms/api/forms.ts` [E14] | la API de la E16 | zod estricto con los ejemplos |
| F2 | La lista: filtro y ⋮ | suma a la lista [E14] | su tablero | las acciones por estado y permiso; Borrar grisado con respuestas; «Reactivar» abre el formulario con su diálogo; quien solo ve respuestas |
| F3 | Los diálogos | `components/LifecycleDialogs.tsx` | su tablero | releer si no se sabe si salió; error en el diálogo; botones según la 43 |
| F4 | Copiar | `components/CopyFormDialog.tsx` | su tablero | prefijo ocupado en su campo; abre el editor |
| F5 | El formulario dado de baja | suma al editor [E14]: la ⓘ con la baja en una frase, «Reactivar» y el ⋮ | su tablero | los cuatro estados de WhatsApp; al reactivar, la etiqueta de cada estado de la publicación y el motivo de «Reactivar» apagado (175); se edita y se guarda |
| F6 | Las propuestas del asistente (B13) | `useAssistantProposal` en `LifecycleDialogs.tsx` | el adaptador de Roles | todo lo propuesto se ve, y se manda lo que se ve |

**Al cerrar:** `docs/features/formularios.md` suma la sección, y `docs/features/whatsapp.md`, la deprecación. `AGENTS.md` de la carpeta del módulo nombra el worker. La galería va en `../ArquitecturaBaseMutitenantFront/scripts/capturas/etapa-17.json`.

**Archivos que los pasos no nombran:** las configuraciones `I/Modules/Forms/Persistence/Configurations/FormDefinitionConfiguration.cs` y `FormDefinitionStateConfiguration.cs` [E14]; los tests `Domain.UnitTests/Forms/FormDefinitionStateTests.cs` y `Domain.UnitTests/WhatsApp/WhatsAppFlowBindingDeprecationTests.cs`, y en `Api.IntegrationTests/Modules/`, `Forms/FormLifecycleTests.cs`, `Forms/FormCopyTests.cs` y `WhatsApp/WhatsAppFlowDeprecationTests.cs`; el escenario de las acciones, en `Api.IntegrationTests/TestFeatures/AssistantActions/`.

## Qué verificar al arrancar

| Marca | Qué hay que confirmar | Qué asume esta spec |
| --- | --- | --- |
| [E14] | La fila de estado y el flujo de publicar. | `CompleteAsync` y «Salió» (`ResolveAsync`) activan la versión en una UoW, y ahí se limpia la baja. |
| [E14] | Las transiciones de `WhatsAppFlowBinding` y las rutas de sesión. | Se puede saber si hay sesiones `Pending` vigentes y respuestas sin capturar. |
| [E14] | Cómo se lee una sesión al capturar. | Un formulario dado de baja se captura, y uno borrado se rechaza. |
| [E15] | Las dos rutas de la lista. | `GET /` y `GET /overview`, con sus filtros en una sola función. |
| [E16] | Dónde viven los filtros de una pregunta. | En el borrador, así que se copian solos. |
| [Meta] | `POST {flow}/deprecate` y el estado `DEPRECATED`, contra la documentación vigente. | El Flow tiene que estar publicado, y un Flow deprecado no vuelve. |
| #51 | `Enter` borra `TenantKind`. | El worker no consulta permisos ni `IFeatureService`, que responde por una sesión: alcanza `TenantJobRunner`, y si WhatsApp está prendido lo dice `WhatsAppModulePolicy`, como en la cola de entrada. |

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

La revisión, con su lista de control; el recorrido, en la prueba integral; y una **prueba real con Meta**, que queda pendiente hasta la I1 de la 10 (123), con el número de una organización de prueba y el tiempo para contestar en 1 hora, en su Configuración de WhatsApp (270):
1. dar de baja un formulario con un envío abierto, y responder ese envío;
2. al vencer, ver los Flows deprecados en el administrador de Meta;
3. reactivar: versión nueva, Flow nuevo y el número de respuesta siguiente;
4. borrar un formulario en borrador, y borrar uno publicado sin respuestas, que también deprecia sus Flows.

El recorrido suma copiar un formulario con un catálogo y un filtro, y publicar la copia.

## Requisitos previos

La E16 cerrada.

## En el multitenant

- **Datos de la organización:** la baja y el borrado van en tablas `ITenantOwned` con RLS.
- **Workers:** el de deprecación es de WhatsApp y entra por organización con `TenantJobRunner`.
- **Feature `forms`:** las rutas llevan `[FeatureGate("forms")]`.
- **Permisos de organización:** sin permisos nuevos. `forms.manage` y `forms.publish` completan su texto.
- **WhatsApp (E11):** la deprecación usa la WABA y el token de cada organización.
- **Cuotas:** las rutas cuentan en las cuotas generales.

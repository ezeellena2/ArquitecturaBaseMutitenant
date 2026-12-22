# N4 · Políticas, plantillas y aprobaciones (spec)

_Consolidación · 2026-12-20 · Clave `n4-politicas`_

**Estado:** pendiente · [Plan de ejecución](plan.md) · [Programa de notificaciones](../../plan-maestro.md)

## Qué leer

1. [N3 · Correo, resúmenes y diagnóstico](../n03-correo/spec.md). Confirmar las capacidades usadas en K0.
2. Leer el [contrato común](../../contratos.md), las [decisiones aprobadas](../../plan-maestro.md#decisiones-y-alcance) y [orígenes e integraciones](../../../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [permisos](../../../../rules/permisos.md), [auditoria](../../../../rules/auditoria.md), [textos-libres](../../../../rules/textos-libres.md), [textos-y-traducciones](../../../../rules/textos-y-traducciones.md), [validacion](../../../../rules/validacion.md). Aplicar además las [reglas por frontera](../../verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Application/Services/Platform/PlatformSettingsService.cs`, `Api/Authorization/RecentPlatformProof.cs`, `src/areas/platform/settings/pages/PlatformSettingsPage.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

5. [Reglas y avisos](../../reglas-y-avisos.md), [creación asistida](../../creacion-asistida.md) y [entrega programada](../../entrega-programada.md). Aplicar al alcance de N4 y a las funciones ya disponibles.

## Qué se construye

Configurar desde los paneles mínimos de riesgo, canales, máximos, plantillas multilingües y los dos modos de aprobación.

Una empresa con una sola administradora puede confirmar dentro de su límite. Para un alcance superior queda pendiente hasta que exista evidencia admisible o alguien independiente.

**Condición de seguridad.** Sellar contenido, audiencia, reglas referenciadas, dominio, costo, moneda, vigencia, canal y versión de política. Comparar contra lo efectivamente mostrado. Rechazar mutaciones indirectas. El autor no se convierte en revisor por cambiar de rol.

## Pantallas

**Alcance visual del 20/12 · [AV-04C](#aceptación-de-contrato) · F6–F9.** Tres vistas nuevas para el emisor en F9. «Avisos puntuales» abre el historial filtrado y las revisiones. «Crear aviso» admite entrada desde Centro o ficha, vista previa y revisión interna antes de solicitar aprobación. «Seguimiento del aviso» resume recibos y saldo cancelable. Volver a 11/12 para los intentos. La copia propia en 01 muestra solo el contenido accesible y el acuse del receptor. En 15–22 conservar política, textos protegidos es/en de 19, comparación D7 y aprobación humana de 20/21 según ámbito. [Criterio de Diseño](../../diseno/general.md#avisos-puntuales-internos).

**[NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado).** `avisos` con `NA-Revision`, `NA-Crear`, `NA-Seguimiento`. `variantes` con `NA-Aprobacion`, `NA-Impacto`, `NA-AprobacionP`, `NA-ImpactoP`, `NA-Baja`, `NA-Protegida`. Cada ID incluye su par `M-` en las cuatro marcas del inventario. Los pares de Plataforma se usan solo para su propia política, revisión y plantillas. N12 completa el cruce con guardia.

**Presentación de base.** [V3C](../../diseno/n4-n6.md) aprobada el 17/12/2026 para 15–22 en Genérico, Nexobyte, Tower Travel y Del Sud. Pasos 1–8 de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/recorridos/v3c-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/recorridos/v3c-telefono.json). Usar `V3C-Politicas`, `V3C-Controles`, `V3C-Plantillas`, `V3C-Plantilla`, `V3C-Servicio`, `V3C-Aprobaciones`, `V3C-Operadores`, `V3C-Ensayo` y sus pares con prefijo `M-` en el [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/estudio/V3C-Notificaciones/canvas.json). Los identificadores originales de abajo conservan la trazabilidad funcional.

[Seguimiento de Diseño](../../diseno/general.md). [Versión aprobada del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/estudio/NT-Bandeja/canvas.json) (front `f94dcf70`). Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/recorridos/avisos-n04-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/recorridos/avisos-n04-telefono.json).

**Aprobación de producto del 16/12/2026.** Pantallas 15–22 en Genérico, Nexobyte, Tower Travel y Del Sud. Escritorio de 1440 × 900 y teléfono de 390 × 844. Incluye la vista principal y los casos alternativos del recorrido vinculado en cada tamaño. Quedan fuera las copias, otras marcas y revisiones posteriores. La implementación y las pruebas de aplicación siguen pendientes.

Pares aprobados en orden de recorrido · `Plat-NT-Politicas` / `M-Plat-NT-Politicas` · `NT-Politicas` / `M-NT-Politicas` · `NT-Plantillas` / `M-NT-Plantillas` · `NT-Plantilla` / `M-NT-Plantilla` · `Plat-NT-Plantillas` / `M-Plat-NT-Plantillas` · `NT-Aprobaciones` / `M-NT-Aprobaciones` · `Plat-NT-Aprobaciones` / `M-Plat-NT-Aprobaciones` · `NT-Ensayo` / `M-NT-Ensayo`.

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `Plat-NT-Politicas` | Configuración → Riesgo. Seleccionar finalidad, canal y tramo de volumen o costo, definir mínimo de aprobación, máximo, frecuencia, retención y vigencia. Simular impacto, ingresar motivo y confirmar con prueba de Plataforma. | En móvil mostrar primero el valor efectivo. Rechazar huecos, solapamientos ambiguos y cambios sin motivo. Publicación concurrente fuerza comparación. |
| `NT-Politicas` | Configuración de Organización → Controles. Comparar mínimo heredado, valor solicitado y efectivo por unidad y período. Permitir solo mayor control y explicar las reglas afectadas. | En móvil apilar los tres valores con rótulo. Una reducción de Plataforma muestra qué se detuvo sin reactivar lo anterior. |
| `NT-Plantillas` | Listar por finalidad, canal, idioma y estado. Crear, duplicar como borrador, comparar, retirar o abrir dependencias. Mostrar qué versión está publicada. | En teléfono mantener idioma y revisión. No permitir borrar una revisión usada. Sin permiso de edición conservar lectura cuando corresponda. |
| `NT-Plantilla` | Editor con asunto, texto, campos admitidos, destino interno y vista previa ficticia. Una versión en el idioma escrito. Agregar variante voluntaria y elegir alternativa explícita por canal. | En móvil alternar edición y vista previa sin perder el texto. Campo retirado invalida la publicación. Sin variante requerida no emitir. No exigir dos traducciones al cliente. |
| `Plat-NT-Plantillas` | Plataforma → Plantillas de servicio. Crear y revisar variantes es/en con paridad de variables, tema, severidad y acción interna. Mostrar vista por canal y diferencias. | En teléfono señalar idioma faltante sin duplicar formularios. Una categoría de identidad reservada no se ofrece en promociones. Falta de paridad bloquea publicación. |
| `NT-Aprobaciones` | Desde revisión o bandeja de aprobaciones, comparar contenido, corte, costo, período y exclusiones. Confirmar por cuenta propia según riesgo o enviar a otra persona. Aprobar o devolver con motivo. | Mostrar si se necesita prueba reciente, si es el mismo autor o si venció la revisión. En móvil fijar el resumen de costo antes de confirmar, sin ocultar diferencias. |
| `Plat-NT-Aprobaciones` | Cola independiente de operadores. Ver tema, alcance institucional, revisión, gasto y motivo. Validar permiso individual y prueba reciente. En revisión independiente excluir al autor. | En móvil explicar el bloqueo de identidad. Si se retira el permiso antes de aceptar, cerrar el detalle y no modificar la aprobación. |
| `NT-Ensayo` | Desde una revisión elegir escenario ficticio, reloj y destinos de prueba simulados. Mostrar claramente «Ensayo», acciones que se habrían generado y diferencias con el último resultado. | En teléfono conservar la advertencia en cada paso. Un adaptador sin soporte de ensayo bloquea el escenario. Salir nunca convierte el ensayo en envío. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `Plat-NT-Politicas` | `/plataforma/comunicaciones/politicas` | `F1` · `PlatformNoticePoliciesPage.tsx` |
| `NT-Politicas` | `/automatizaciones/politicas` | `F2` · `LocalNoticePoliciesPage.tsx` |
| `NT-Plantillas` | `/automatizaciones/plantillas` | `F3` · `NoticeTemplatesPage.tsx` |
| `NT-Plantilla` | `/automatizaciones/plantillas/{id}` | `F4` · `NoticeTemplateEditorPage.tsx` |
| `Plat-NT-Plantillas` | `/plataforma/comunicaciones/plantillas` | `F5` · `PlatformNoticeTemplatesPage.tsx` |
| `NT-Aprobaciones` | `/automatizaciones/aprobaciones` | `F6` · `AutomationApprovalsPage.tsx` |
| `Plat-NT-Aprobaciones` | `/plataforma/comunicaciones/aprobaciones` | `F7` · `PlatformBulletinApprovalsPage.tsx` |
| `NT-Ensayo` | `/automatizaciones/ensayos/{id}` | `F8` · `AutomationSandboxPage.tsx` |
| `NA-Revision`, `NA-Crear`, `NA-Seguimiento` | `/automatizaciones/avisos`, `/automatizaciones/avisos/nuevo` y `/automatizaciones/avisos/{id}` | `F9` · `OneTimeNoticePage.tsx` |

Para crear desde una ficha con ID, el alta se abre desde su listado o editor y recibe la referencia al confirmar. En ningún caso se obtiene el acceso de la URL. Validar enlaces de retorno registrados. Si se pierde el permiso, salir sin conservar la carga en caché de otro perfil.

## Contrato

Cada fila define una operación. Leer acceso, tipos, cuota, 201, 202, concurrencia y control de integración con el [contrato común](../../contratos.md). Los campos seguidos de ? son opcionales. En una lectura, la tercera columna enumera filtros. En una escritura enumera el cuerpo. El permiso efectivo incluye siempre el del origen.

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/platform/notifications/policies/{purpose}` | P · `platform.notifications.read` | `channel, risk` | 200 inherited,requested,effective,version | `GET` |
| `GET /api/organization/automations/policies/{purpose}` | B+ · `automations.read` | `channel, risk` | 200 inherited,requested,effective,version | `GET` |
| `PUT /api/platform/notifications/policies/{purpose}` | P · `platform.notifications.manage` | `channel, risk, limits, minimumApproval, reason, version` | 200 versión de propuesta | `P` |
| `PUT /api/organization/automations/policies/{purpose}` | B+ · `automations.manage` | `channel, risk, limits, minimumApproval, reason, version` | 200 versión de propuesta | `H` |
| `POST /api/platform/notifications/policies/{purpose}/apply` | P · `platform.notifications.approve` | `channel, risk, revision, approvalRef, version, reason` | 200 versión | `P` |
| `POST /api/organization/automations/policies/{purpose}/apply` | B+ · `automations.approve` | `channel, risk, revision, approvalRef, version, reason` | 200 versión | `H` |
| `GET /api/platform/notifications/templates` | P · `platform.notifications.read` | `search?, purpose?, channel?, page` | 200 página de Template | `GET` |
| `GET /api/organization/automations/templates` | B+ · `automations.read` | `search?, purpose?, channel?, page` | 200 página de Template | `GET` |
| `GET /api/platform/notifications/templates/{id}` | P · `platform.notifications.read` | — | 200 Template,variables,revision,version | `GET` |
| `GET /api/organization/automations/templates/{id}` | B+ · `automations.read` | — | 200 Template,variables,revision,version | `GET` |
| `POST /api/platform/notifications/templates` | P · `platform.notifications.manage` | `name, purpose, channel, locale, subject?, body, actionRef?` | 201 borrador | `P` |
| `POST /api/organization/automations/templates` | B+ · `automations.manage` | `name, purpose, channel, locale, subject?, body, actionRef?` | 201 borrador | `W templates.create@1` |
| `PUT /api/platform/notifications/templates/{id}` | P · `platform.notifications.manage` | `name, locale, subject?, body, actionRef?, version` | 200 versión | `P` |
| `PUT /api/organization/automations/templates/{id}` | B+ · `automations.manage` | `name, locale, subject?, body, actionRef?, version` | 200 versión | `W templates.edit@1` |
| `DELETE /api/platform/notifications/templates/{id}` | P · `platform.notifications.manage` | `version` | 204 borrador | `P` |
| `DELETE /api/organization/automations/templates/{id}` | B+ · `automations.manage` | `version` | 204 borrador | `W templates.remove@1` |
| `POST /api/platform/notifications/templates/{id}/publish` | P · `platform.notifications.manage` | `revision, approvalRef, version` | 200 versión | `P` |
| `POST /api/platform/notifications/templates/{id}/retire` | P · `platform.notifications.manage` | `revision, approvalRef, version` | 200 versión | `P` |
| `POST /api/organization/automations/templates/{id}/publish` | B+ · `automations.manage` | `revision, approvalRef, version` | 200 versión | `H` |
| `POST /api/organization/automations/templates/{id}/retire` | B+ · `automations.manage` | `revision, approvalRef, version` | 200 versión | `H` |
| `POST /api/platform/notifications/templates/preview` | P · `platform.notifications.manage` | `draft, locale, fixtureRef` | 200 representación ficticia | `P` |
| `POST /api/organization/automations/templates/preview` | B+ · `automations.manage` | `draft, locale, fixtureRef` | 200 representación ficticia | `L` |
| `GET /api/platform/notifications/approvals` | P · `platform.notifications.approve` | `state?, purpose?, page` | 200 página de Approval | `GET` |
| `GET /api/organization/automations/approvals` | B+ · `automations.approve` | `state?, purpose?, page` | 200 página de Approval | `GET` |
| `GET /api/platform/notifications/approvals/{id}` | P · `platform.notifications.approve` | — | 200 revisión,diferencias,version | `GET` |
| `GET /api/organization/automations/approvals/{id}` | B+ · `automations.approve` | — | 200 revisión,diferencias,version | `GET` |
| `POST /api/platform/notifications/approvals` | P · `platform.notifications.manage` | `resourceRef, revision, transition, reason, impactRef?` | 201 solicitud sellada | `P` |
| `POST /api/organization/automations/approvals` | B+ · `automations.manage` | `resourceRef, revision, transition, reason, impactRef?` | 201 solicitud sellada | `H` |
| `POST /api/platform/notifications/approvals/{id}/confirm` | P · `platform.notifications.approve` | `revision, version, reason, reviewDigest` | 200 versión | `P` |
| `POST /api/platform/notifications/approvals/{id}/approve` | P · `platform.notifications.approve` | `revision, version, reason, reviewDigest` | 200 versión | `P` |
| `POST /api/platform/notifications/approvals/{id}/return` | P · `platform.notifications.approve` | `revision, version, reason, reviewDigest` | 200 versión | `P` |
| `POST /api/organization/automations/approvals/{id}/confirm` | B+ · `automations.approve` | `revision, version, reason, reviewDigest` | 200 versión | `H` |
| `POST /api/organization/automations/approvals/{id}/approve` | B+ · `automations.approve` | `revision, version, reason, reviewDigest` | 200 versión | `H` |
| `POST /api/organization/automations/approvals/{id}/return` | B+ · `automations.approve` | `revision, version, reason, reviewDigest` | 200 versión | `H` |
| `POST /api/organization/automations/simulations` | B+ · `automations.manage` | `revisionRef, fixtureRef, clockUtc` | 202 runId | `H` |
| `GET /api/organization/automations/simulations/{id}` | B+ · `automations.manage` | `after?` | 200 cursor de efectos ficticios | `GET` |
| `GET /api/organization/automations/notices` | B+ · `automations.read` | `search?, state?, originRef?, after?` | 200 página de avisos | `GET` |
| `GET /api/organization/automations/notices/{id}` | B+ · `automations.read` | — | 200 revisión, cobertura y versión | `GET` |
| `POST /api/organization/automations/notices` | B+ · `automations.manage` | `originRef?, audience, content, priority, channels, ackRequired` | 201 borrador | `W notices.create@1` |
| `PUT /api/organization/automations/notices/{id}` | B+ · `automations.manage` | `originRef?, audience, content, priority, channels, ackRequired, version` | 200 borrador | `W notices.edit@1` |
| `POST /api/organization/automations/notices/{id}/preview` | B+ · `automations.manage` | `revision, sendAtUtc?, zone?` | 200 impactRef, impacto y exclusiones | `L` |
| `POST /api/organization/automations/notices/{id}/schedule` | B+ · `automations.manage` | `revision, approvalRef, sendAtUtc?, zone?, version` | 200 versión y referencia de operación inmediata o futura | `H` |
| `POST /api/organization/automations/notices/{id}/cancel` | B+ · `automations.manage` | `reason, version` | 200 estado y saldo cancelable | `H` |
| `GET /api/organization/automations/notices/{id}/receipts` | B+ · `automations.read` | `state?, after?` | 200 cursor de resultados | `GET` |
| `GET /api/notifications/notices/{id}` | B · `propio` | — | 200 contenido permitido y estado | `GET` |
| `POST /api/notifications/notices/{id}/ack` | B · `propio` | `revision, occurrenceRef` | 200 comprobante personal | `H` |

### Nuevo aviso y revisión

Aplicar [D6](../../reglas-y-avisos.md#d6--avisar-una-sola-vez). Desde el Centro y el recurso, guardar una revisión inactiva con audiencia acotada, prioridad, texto localizado o referencia de plantilla, canales y acuse. Simular sin guardar ni enviar. El sello incluye el contenido, recurso, audiencia máxima, horario y zona, canales, costo y revisión. Usar la solicitud de aprobación del ámbito para el aviso y para el impacto D7. La referencia de impacto identifica la selección exacta que se compara al programar o activar. Si cambian, invalidar el sello (409). Sin fecha, la orden humana solicita envío inmediato. Solo cancelar efectos pendientes reversibles. Separar aceptados e inciertos. La lectura y el acuse de la entrada entregada viven en el núcleo (NOT-048). Con Automations retirado, ambos siguen respondiendo 200 al titular autorizado. El núcleo conserva la referencia y el comprobante sin consultar tablas del módulo. La vista propia exige vínculo al receptor y acceso actual, incluida empresa desde N8. Un acuse repetido devuelve el mismo comprobante. Copiar a plantilla o regla crea otro borrador mediante su alta existente, sin copiar la audiencia.

### Errores propios

- `Notifications.Policy.Weaker` · 422 por reducción inválida
- `Notifications.Approval.Stale` · 409 al cambiar firma
- `Notifications.Approval.SameActor` · 403 ante autoaprobación independiente
- `Notifications.Approval.ProofRequired` · 403 sin evidencia exigida
- `Notifications.Template.MissingField` · 422 si falta parámetro.

**Policy y Template.** El objeto de política expone origen del valor, unidad y vigencia. Approval identifica objeto, versión, huella, elegibilidad del actor y plazo. La prueba reciente se obtiene de la sesión verificada. La UI nunca declara que ella misma verificó al actor. Para gobierno inicial, la política instalada de Plataforma rige su propia modificación. Mientras no haya mínimo efectivo, bloquear activaciones.

## Datos

Diccionario del [contrato común](../../contratos.md). Cada fila nueva incorpora los campos comunes de su clase y los campos particulares indicados. Las referencias entre destinos son escalares y carecen de FK física.

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| G | `PlatformNoticePolicies` | `Purpose:k, Channel:k, Risk:k, Limits:j, MinimumApproval:k, Revision:i, EffectiveAtUtc:t` | Única por combinación y revisión, sin huecos activos |
| T | `AutomationPolicies` | `Purpose:k, Channel:k, Risk:k, Limits:j, MinimumApproval:k, PlatformRevision:i, Revision:i` | Índice por clave y revisión. Recalcular al subir el mínimo |
| G | `PlatformNoticeTemplates` | `TemplateId:g, Revision:i, Locale:k, Subject:s, Body:s, Fields:j, ActionRef:k?, State:k` | Única por plantilla, versión e idioma. Paridad del sistema |
| T | `AutomationTemplates` | `TemplateId:g, Revision:i, Locale:k?, Subject:s?, Body:s, Fields:j, ActionRef:k?, State:k` | Variantes explícitas, una predeterminada por plantilla y revisión |
| G | `PlatformNoticeApprovals` | `ResourceRef:g, Revision:i, Transition:k, Digest:h, PolicyRevision:i, AuthorId:g, ReviewerId:g?, State:k, ExpiresAtUtc:t, Reason:k` | Única decisión efectiva por objeto, revisión y transición. Índice por objeto y estado |
| T | `AutomationApprovals` | `ResourceRef:g, Revision:i, Transition:k, Digest:h, PolicyRevision:i, AuthorId:g, ReviewerId:g?, State:k, ExpiresAtUtc:t, Reason:k` | Única decisión efectiva por objeto, revisión y transición. Conservar motivo mínimo |
| T | `AutomationSimulationRuns` | `RevisionRef:g, ActorRef:g, FixtureRef:g, ClockUtc:t, State:k, ExpiresAtUtc:t` | Por actor autorizado y vencimiento. Sin contenido real |
| T | `AutomationNotices` | `NoticeId:g, Revision:i, OwnerRef:g, OriginRef:g?, Audience:j, Content:j, Priority:k, Channels:j, AckRequired:b, SendAtUtc:t?, Zone:k?, State:k` | Única revisión por aviso interno. Desde N8 guardar empresa en el ámbito propietario |
| T | `AutomationNoticeRecipients` | `NoticeRevisionId:g, MembershipPeriodId:g, OccurrenceRef:g, AckAtUtc:t?` | Único destinatario por ocurrencia y período. Las entregas por canal se vinculan en N3 |

**Despliegue y reversión.** Sembrar categorías y bloquear las sin política. Migrar reglas internas a revisiones sin ampliar facultades. Informar las que requieran revisión y pausar solo las incompatibles. Al volver, mantener la política más restrictiva vigente.

**Carga y aislamiento.** Resolver política efectiva por lote y generación. Indexar revisiones activas y no recalcular todas las organizaciones al editar un máximo.

## Pasos

1. Plataforma define políticas por finalidad, canal, riesgo y tamaño, con umbrales, costo máximo, ritmos, retención, vigencia y modo mínimo. Una organización puede restringir más. Previsualizar qué campañas y reglas quedan fuera. Una reducción detiene las nuevas admisiones inválidas y revalida las pendientes. Toda modificación global exige motivo, segundo factor reciente y SecurityEvent. El mismo operador no entra a una organización para despachar.

2. Las plantillas tienen propietario, asunto, cuerpo, idioma, variables tipadas, acción interna y versión. Comparar revisiones y renderizar con datos ficticios. Para contenido provisto por el sistema exigir es/en. Para contenido de la organización aceptar el idioma elegido y variantes voluntarias. Bloquear ante falta de un parámetro o variante obligatoria del canal. El texto comercial no admite credenciales, HTML libre ni enlaces suministrados por el modelo. Sin copiar comunicaciones obligatorias.

3. Flujo borrador → pendiente de aprobación → aprobado o devuelto → activo → pausado o retirado. Confirmación propia reforzada o aprobación por otra identidad. Sellar alcance, plantilla, finalidad, canal, criterio, vigencia, costo y revisión de política. Al cambiar alguno, reevaluar y solicitar nueva autorización. Doble aprobación concurrente resuelve una vez. Impedir reducción de control por el mismo acto a aprobar.

### Orden de implementación

El [plan de N4](plan.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `Domain/Automations/AutomationPolicy.cs` y termina la parte específica en `Infrastructure/Modules/Automations/SimulationSink.cs`. El front trabaja sobre el contrato aprobado y sus datos de prueba, con los estados de la tabla de pantallas. El registro y la verificación de cada escena figuran en [Front](plan.md#front).

## Acciones del asistente

NT-Plantilla prepara un idioma por operación. org_automation_templates, org_automation_policy y dataset automation_approvals por estado y finalidad, sin texto, prueba ni autor. La simulación persistida es una orden humana, distinta de la vista previa de lectura. Políticas y aprobaciones tienen trámite propio. Las operaciones P quedan fuera del catálogo Business.

El código de la última columna enlaza cada guardado con su propio contrato. `A` permite propuesta de la aplicación. `W` suma writer sólo para el recurso y el estado autorizados. `H` reserva la acción a una persona, `P` a Plataforma, `L` indica consulta sin efectos y `T` un borde técnico. Los GET no se publican automáticamente como herramientas. Aplicar la [matriz de exposición](../../contratos.md#asistente-reportes-y-mcp).

## Aceptación de contrato

### AV-04A · Política exacta

La combinación de acceso, ámbito, finalidad, canal, riesgo y revisión identifica una política. Aplicar exige coincidencia de ruta, cuerpo y aprobación. La decisión identifica además el recurso tipado, la transición, la revisión de contenido, la versión efectiva de política y su huella. Comprobar todo dentro de la escritura. Los mínimos efectivos se calculan con la alternativa más restrictiva de ambas capas.

**Prueba.** Crear dos canales con el mismo número de revisión. Usar la aprobación de correo en SMS, luego endurecer el mínimo entre lectura y aplicación.

**Resultado exigido.** El cruce y la revisión obsoleta devuelven 409 sin mutación. Un intento de debilitar el mínimo se rechaza con 422. La interfaz recarga el cambio sin emitir ni activar.

### AV-04B · Confirmación y autoría

Sellar también identidad del público materializado, costo máximo, remitente, idioma efectivo, texto y conjunto de canales. Comparar identidades humanas, no sesiones. La confirmación propia es explícita y requiere evidencia admitida cuando corresponde. Si falta, queda la revisión independiente según riesgo. Mantener la prueba individual de Plataforma. Los ensayos usan muestras sin audiencia productiva.

**Prueba.** Probar segunda sesión del autor, evidencia vencida, dos aprobadores simultáneos, modificación de plantilla y ampliación de audiencia por el Asistente.

**Resultado exigido.** El autor no actúa de segundo revisor. Una sola decisión efectiva prevalece. Cada cambio que excede lo autorizado invalida el sello y requiere revisión humana. Una aprobación pendiente no habilita salidas.

### AV-04C · Aviso interno y aprobación

D6. Escribir desde el Centro o un recurso. Elegir destinatarios autorizados, campana o correo, momento, zona y acuse. El contenido usa texto localizado o plantilla por revisión. Incluir la selección en el sello de N4. Proteger los textos obligatorios de E10.

**Prueba y resultado exigido.** Crear desde una solicitud, corregir, simular y confirmar. Una segunda llamada con la misma clave conserva el resultado. Una baja en el lote excluye al destinatario. Cancelar no altera aceptados. Convertir en plantilla o regla genera un borrador sin heredar destinatarios, acuses o autorización.

**Comprobación visual.** Simular, aprobar y programar. Incorporar otro miembro al rol después del sello, revocar el recurso y cancelar el saldo pendiente. Verificar que la persona nueva no entra, el receptor no ve el padrón y convertir a plantilla o regla no hereda autorización.

## Qué verificar al arrancar

N3 aporta propósito, presupuesto y perfil operacional. Confirmar permisos individuales de Plataforma, roles de organización y procedencia de cualquier prueba de identidad Business. RecentPlatformProof permanece exclusivo de operadores. Sin evidencia empresarial compatible, el modo propio de alto riesgo queda indisponible y se exige revisión independiente.

## Decisiones tomadas

Política efectiva, contenido revisado, doble control y simulación aislada utilizables por comunicados y campañas.

Trazabilidad de los criterios en la [matriz de correcciones](../../trazabilidad.md). NOT-002, NOT-004, NOT-005, NOT-006, NOT-016, NOT-027, NOT-035, NOT-041, NOT-046, NOT-049, NOT-050.

## Fuera de esta etapa

Despacho masivo y fuentes externas.

## Cómo se cierra

Intentar bajar el mínimo heredado. Aprobar desde otro rol de la misma identidad. Dos revisores compiten. Cambiar público tras aprobar. Quitar el permiso del revisor. Probar la versión anterior de una plantilla y desactivar un proveedor.

| Dado | Cuando | Entonces |
|---|---|---|
| Mínimo independiente de Plataforma | Delta pide confirmación propia | Se rechaza y sigue vigente la anterior |
| Un mismo autor con dos roles | Intentar confirmar como revisor y luego usar otra cuenta elegible | Solo la identidad distinta puede aprobar |
| Revisión pendiente | Editar variante o cambiar segmento referenciado por MCP | Huella distinta, nueva revisión obligatoria |
| Ensayo de secuencia | Configurar canal real y observar sus llamadas | Cero solicitudes reales y resultados ficticios aislados |

## Requisitos previos

K0 confirma el inventario de fuentes, destino y módulos. Diseño coteja las escenas con la versión aprobada. K1 publica el contrato y sus ejemplos. En [verificación](../../verificacion.md) se distingue lo que requiere proveedor o dispositivo real.

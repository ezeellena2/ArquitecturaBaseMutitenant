# N4 · Políticas, plantillas y aprobaciones (spec)

**Estado:** pendiente · escrita el 20/12/2026. Se rehace contra el código cuando le toque · [plan](plan.md) · [spec del área](../../spec.md)

**Espera de verdad:** [N2](../n02-escalamientos/plan.md) B, por el módulo y las reglas. Solo la parte de correo, [N3](../n03-correo/plan.md).

## Qué leer

1. [Spec del área](../../spec.md), [canales](../../spec-parte-canales.md) y [decisiones](../../spec-parte-decisiones.md).
2. **Fichas:** [permisos](../../../../rules/permisos.md), [auditoria](../../../../rules/auditoria.md), [textos-libres](../../../../rules/textos-libres.md), [textos-y-traducciones](../../../../rules/textos-y-traducciones.md), [validacion](../../../../rules/validacion.md).
3. **Código:** `Application/Services/Platform/PlatformSettingsService.cs`, `Api/Authorization/RecentPlatformProof.cs`, `src/areas/platform/settings/pages/PlatformSettingsPage.tsx`.

## Qué se construye

Configurar desde los paneles mínimos de riesgo, canales, máximos, plantillas multilingües y los dos modos de aprobación.

Una empresa con una sola administradora puede confirmar dentro de su límite. Para un alcance superior queda pendiente hasta que exista evidencia admisible o alguien independiente.

**Condición de seguridad.** Sellar contenido, audiencia, reglas referenciadas, dominio, costo, moneda, vigencia, canal y versión de política. Comparar contra lo efectivamente mostrado. Rechazar mutaciones indirectas. El autor no se convierte en revisor por cambiar de rol.

## Pantallas

**Alcance visual del 20/12 · [AV-04C](#aceptación-de-contrato) · F6–F9.** Tres vistas nuevas para el emisor en F9. «Avisos puntuales» abre el historial filtrado y las revisiones. «Crear aviso» admite entrada desde Centro o ficha, vista previa y revisión interna antes de solicitar aprobación. «Seguimiento del aviso» resume recibos y saldo cancelable. Volver a 11/12 para los intentos. La copia propia en 01 muestra solo el contenido accesible y el acuse del receptor. En 15–22 conservar política, textos protegidos es/en de 19, comparación D7 y aprobación humana de 20/21 según ámbito.

**Ajustes aprobados el 20/12/2026.** `avisos` con `NA-Revision`, `NA-Crear`, `NA-Seguimiento`. `variantes` con `NA-Aprobacion`, `NA-Impacto`, `NA-AprobacionP`, `NA-ImpactoP`, `NA-Baja`, `NA-Protegida`. Los pares de Plataforma se usan solo para su propia política, revisión y plantillas. N12 completa el cruce con guardia.

**Base aprobada el 17/12/2026:** `V3C-Politicas`, `V3C-Controles`, `V3C-Plantillas`, `V3C-Plantilla`, `V3C-Servicio`, `V3C-Aprobaciones`, `V3C-Operadores`, `V3C-Ensayo` y sus pares `M-`. Pasos y versión compacta, en [diseño](../../diseno.md).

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
| `NA-Revision` · Avisos puntuales | Desde Automatizaciones, filtrar borradores, programados e historial por estado y origen. Abrir la revisión vigente o crear con permiso. | En celular, estado y próxima fecha en la fila y filtros a pantalla completa. Al volver se conservan filtros y posición. |
| `NA-Crear` · Crear aviso | Desde la lista, una ficha autorizada o una propuesta de la IA. Elegir recurso, personas, roles o responsables, prioridad, texto o plantilla, canales, ahora o una fecha con su zona, y si hay que confirmar. Revisar alcance, quién queda afuera, costo, topes y versión. Guardar deja un borrador. | En celular se avanza por secciones y volver no pierde el texto. La revisión es un paso del editor. Aprobar y mandar son actos aparte. Si después de aprobar el rol suma a alguien, el público no crece. |
| `NA-Seguimiento` · Seguimiento | Versión, alcance autorizado, estado por destino y canal, aceptados, dudosos, lectura probada, confirmación y qué se puede cancelar todavía. Convertir en plantilla o en borrador de regla sin heredar público, aprobación ni envíos. | En celular, resumen y el intento autorizado, con el diagnóstico de la 12. Si se pierde el acceso al recurso, se van el enlace y el contenido. Quien lo recibe ve en la 01 solo su copia. |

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

## Contrato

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

Aplicar [D6](../../spec-parte-decisiones.md#d6--avisar-una-sola-vez). Desde el Centro y el recurso, guardar una revisión inactiva con audiencia acotada, prioridad, texto localizado o referencia de plantilla, canales y acuse. Simular sin guardar ni enviar. El sello incluye el contenido, recurso, audiencia máxima, horario y zona, canales, costo y revisión. Usar la solicitud de aprobación del ámbito para el aviso y para el impacto D7. La referencia de impacto identifica la selección exacta que se compara al programar o activar. Si cambian, invalidar el sello (409). Sin fecha, la orden humana solicita envío inmediato. Solo cancelar efectos pendientes reversibles. Separar aceptados e inciertos. La lectura y el acuse de la entrada entregada viven en el núcleo (NOT-048). Con Automations retirado, ambos siguen respondiendo 200 al titular autorizado. El núcleo conserva la referencia y el comprobante sin consultar tablas del módulo. La vista propia exige vínculo al receptor y acceso actual, incluida empresa desde N8. Un acuse repetido devuelve el mismo comprobante. Copiar a plantilla o regla crea otro borrador mediante su alta existente, sin copiar la audiencia.

### Errores propios

- `Notifications.Policy.Weaker` · 422 por reducción inválida
- `Notifications.Approval.Stale` · 409 al cambiar firma
- `Notifications.Approval.SameActor` · 403 ante autoaprobación independiente
- `Notifications.Approval.ProofRequired` · 403 sin evidencia exigida
- `Notifications.Template.MissingField` · 422 si falta parámetro.

**Policy y Template.** El objeto de política expone origen del valor, unidad y vigencia. Approval identifica objeto, versión, huella, elegibilidad del actor y plazo. La prueba reciente se obtiene de la sesión verificada. La UI nunca declara que ella misma verificó al actor. Para gobierno inicial, la política instalada de Plataforma rige su propia modificación. Mientras no haya mínimo efectivo, bloquear activaciones.

## Datos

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

## Acciones del asistente

La [matriz completa](../../spec-parte-canales.md#matriz-por-operación) está en Canales.

NT-Plantilla prepara un idioma por operación. org_automation_templates, org_automation_policy y dataset automation_approvals por estado y finalidad, sin texto, prueba ni autor. La simulación persistida es una orden humana, distinta de la vista previa de lectura. Políticas y aprobaciones tienen trámite propio. Las operaciones P quedan fuera del catálogo Business.

## Quién actúa y cómo se decide cada salida

| Ámbito | Configura y aprueba | Recibe, consulta y actúa |
|---|---|---|
| Plataforma | Operador con permisos individuales. N4 fija mínimos, proveedores, topes y finalidades. N5 `platform.notifications.manage` selecciona organizaciones por tema. N12 `platform.notifications.operate` actúa con prueba, motivo, versión y auditoría. | `platform.notifications.read` ve cobertura y salud autorizadas, sin nómina privada. D1 separa editar reglas de estar de guardia. Nunca asumir acceso Business. |
| Organización | `notifications.responsibles.manage` designa miembros o roles por tema y verifica destino. Con `automations`, separar `automations.read/manage/approve/execute/export` y gestión de canales. Una regla asigna trabajo solo a quien puede atenderlo. | Miembro vigente con `notifications.receive` abre comunicado. Con `notifications.ack` confirma para la organización. Cada miembro ve sus tareas y preferencias. El buzón común no recibe datos privados. |
| Empresa | N8, `company.automations.manage` sobre la empresa de la ruta y fuente con autoridad empresarial. Verificar AnyCompany o SpecificCompany efectiva y permiso del objeto. | Solo la proyección autorizada de esa empresa. Sin filtro se mantiene el límite en totales, ejemplos y vínculos. Una etiqueta o varias empresas del respondente no otorgan propiedad. |
| Persona | Cuenta autenticada, elige preferencias propias por emisor y finalidad, recordatorios y seguimiento. Separar espacio personal y período de membresía. | Abre lo propio o compartido como participante vigente. No hereda avisos laborales al reingresar. Un contacto externo autorizado recibe únicamente la comunicación y puede retirarse sin cuenta. |

**Cómo se decide cada salida.** Mostrar en simulación y diagnóstico la primera restricción aplicable y la próxima acción permitida. Recalcular antes de descubrir, ejecutar, entregar, abrir, exportar o reintentar.

1. Origen y finalidad admitidos → acceso, permiso, relación y período → funcionalidad contratada y canal certificado → mínimos de Plataforma y restricciones de organización y empresa. Gana la política más exigente. Sin política aplicable, bloquear la salida configurable. Resolver emisores, responsables y destinos vigentes dentro del público aprobado. Sin cobertura, informar la falta sin ampliar a todos.
2. Seguridad de ingreso, códigos e invitaciones siguen su circuito protegido. Una obligación solo existe por clasificación del origen y política del tema. No la apagan los silencios opcionales. Durante suspensión solo salen esenciales por destinos autorizados. Urgencia no concede acceso, consentimiento ni un canal nuevo.
3. Para clientes comprobar emisor, sujeto, vínculo, destino verificado, finalidad, canal, procedencia, versión aceptada, fecha y retiro. Un retiro prevalece ante reimportación, lote preparado o restauración. GET de enlace no revoca. Separar confirmación humana y POST de baja automática neutra. Si la autoridad no responde, impedir salida dudosa.
4. Aplicar preferencias de canal N11, pausa y resumen N3, seguimiento N8 por objeto y canal. El silencio general sigue al restablecer un canal. Al vencer, reevaluar sin atrasados. Ocultar del resumen N1 conserva historial. Al retirar Automations sobreviven núcleo, acuses, bajas y preferencias propias. Recontratar recupera lo retenido en pausa y exige reautorizar.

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

N2 B en uso. Confirmar permisos de Plataforma y de organización, y si ya hay una prueba reciente de identidad para Empresa: `RecentPlatformProof` es solo de operadores. Sin ella, el riesgo alto pide otra persona. Propósito, cupo y remitente, si N3 ya está.

## Decisiones tomadas

Política efectiva, contenido revisado, doble control y simulación aislada utilizables por comunicados y campañas.

Puntos de las [revisiones](../../spec-parte-decisiones.md): NOT-002, NOT-004, NOT-005, NOT-006, NOT-016, NOT-027, NOT-035, NOT-041, NOT-046, NOT-049, NOT-050.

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

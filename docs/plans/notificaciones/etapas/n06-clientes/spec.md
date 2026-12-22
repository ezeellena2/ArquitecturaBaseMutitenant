# N6 · Clientes, consentimientos y campañas (spec)

_Consolidación · 2026-12-20 · Clave `n6-clientes`_

**Estado:** pendiente · [Plan de ejecución](plan.md) · [Programa de notificaciones](../../plan-maestro.md)

## Qué leer

1. [N5 · Plataforma comunica a organizaciones](../n05-plataforma/spec.md). Confirmar las capacidades usadas en K0.
2. Leer el [contrato común](../../contratos.md), las [decisiones aprobadas](../../plan-maestro.md#decisiones-y-alcance) y [orígenes e integraciones](../../../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [datos-personales](../../../../rules/datos-personales.md), [archivos](../../../../rules/archivos.md), [emails](../../../../rules/emails.md), [auditoria](../../../../rules/auditoria.md), [cuotas](../../../../rules/cuotas.md), [idempotencia](../../../../rules/idempotencia.md), [numeros-y-moneda](../../../../rules/numeros-y-moneda.md). Aplicar además las [reglas por frontera](../../verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs`, `Domain/WhatsApp/WhatsAppCustomer.cs`, `src/modules/whatsapp/broadcasts/pages/NewBroadcastPage.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

5. [Reglas y avisos](../../reglas-y-avisos.md), [creación asistida](../../creacion-asistida.md) y [entrega programada](../../entrega-programada.md). Aplicar al alcance de N6 y a las funciones ya disponibles.

## Qué se construye

Permitir comunicaciones B2C por correo y bandeja personal para cuentas vinculadas y por correo para contactos externos habilitados.

Un público de cien mil contactos se prepara por páginas y puede perder integrantes entre aprobación y envío.

**Condición de seguridad.** Preparar un corte recuperable fuera de HTTP. Fijar posición de origen, versión de segmento y hash del conjunto antes de aprobar. Una fuente sin instantánea reproducible necesita materialización completa verificada. Cada envío vuelve a comprobar supresión y autorización. Una importación nunca otorga derechos por coincidencia de correo.

## Pantallas

**Alcance visual del 20/12 · [AV-06C](#aceptación-de-contrato) · F1–F3.** 28–30. Mantener el público comercial y su consentimiento fuera de «Crear aviso». Las composiciones de campaña y su revisión no habilitan un envío interno. Conservar los retiros y preferencias de 31–35. [Criterio de Diseño](../../diseno/general.md#avisos-puntuales-internos).

**[NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado).** `avisos` con `NA-Crear`. `variantes` con `NA-Aprobacion`. Cada ID incluye su par `M-` en las cuatro marcas del inventario. Estas referencias delimitan la diferencia con el aviso interno. Las campañas conservan V3C y su consentimiento.

**Presentación de base.** [V3C](../../diseno/n4-n6.md) aprobada el 17/12/2026 para 28–35 en Genérico, Nexobyte, Tower Travel y Del Sud. Pasos 14–21 de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/recorridos/v3c-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/recorridos/v3c-telefono.json). Usar `V3C-Publicos`, `V3C-Campana`, `V3C-Revision`, `V3C-Consentimientos`, `V3C-Importacion`, `V3C-Suscripciones`, `V3C-Baja`, `V3C-Remitente` y sus pares con prefijo `M-` en el [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/estudio/V3C-Notificaciones/canvas.json). Los identificadores originales de abajo conservan la trazabilidad funcional.

[Seguimiento de Diseño](../../diseno/general.md). [Versión aprobada del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/estudio/NT-Bandeja/canvas.json) (front `f94dcf70`). Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/recorridos/avisos-n06-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/recorridos/avisos-n06-telefono.json).

**Aprobación de producto del 16/12/2026.** Pantallas 28–35 en Genérico, Nexobyte, Tower Travel y Del Sud. Escritorio de 1440 × 900 y teléfono de 390 × 844. Incluye la vista principal y los casos alternativos del recorrido vinculado en cada tamaño. Quedan fuera las copias, otras marcas y revisiones posteriores. La implementación y las pruebas de aplicación siguen pendientes.

Pares aprobados en orden de recorrido · `NT-Publicos` / `M-NT-Publicos` · `NT-Campana` / `M-NT-Campana` · `NT-Campana-Revision` / `M-NT-Campana-Revision` · `NT-Consentimientos` / `M-NT-Consentimientos` · `NT-Importacion` / `M-NT-Importacion` · `NT-Suscripciones-Organizaciones` / `M-NT-Suscripciones-Organizaciones` · `NT-Baja` / `M-NT-Baja` · `NT-Dominio` / `M-NT-Dominio`.

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `NT-Publicos` | Campañas → Públicos. Elegir finalidad, fuente autorizada y condiciones tipadas. Estimar, comparar exclusiones, preparar corte y ver avance por páginas. Guardar segmento reutilizable. | En móvil condiciones verticales y resumen sin listado nominal. Un origen cambiado requiere recalcular. Una estimación no autoriza el envío. |
| `NT-Campana` | Combinar corte, contenido, remitente, canal, presupuesto, frecuencia y horario. Mostrar costo máximo, guardar, ensayar y probar solo con destino de control. Presentar a revisión. | En móvil pasos con resumen persistente. Bloquear remitente no verificado, tope superado y audiencia en preparación. Diferenciar prueba real de ensayo. |
| `NT-Campana-Revision` | Desde borrador, revisar versión de audiencia, finalidad, plantilla, costo, volumen y cambios. Aprobar en circuito N4, programar, pausar, reanudar o detener. Mostrar lo que ya fue aceptado. | En móvil mostrar destino y costo antes de confirmar. Una baja reduce el envío. Una ampliación origina otra revisión y nunca añade filas al corte aprobado. |
| `NT-Consentimientos` | Organización → Preferencias de contacto. Buscar dentro del padrón autorizado, filtrar por tema y canal, revisar origen de evidencia, retiro y supresión. Bloquear contacto o abrir importación. | En teléfono mostrar estado y fecha, ocultar destino completo. La retirada se conserva con módulo apagado. No conceder consentimiento en nombre del cliente. |
| `NT-Importacion` | Elegir archivo registrado, identificar procedencia y mapear campos permitidos. Ensayar validación, revisar altas, duplicados y exclusiones. Confirmar lote y consultar su progreso. | En teléfono ofrecer resumen y motivos de fila sin consultar identidades globales. Ante interrupción reanudar sin duplicados. Evidencia ausente mantiene al contacto excluido. |
| `NT-Suscripciones-Organizaciones` | Personal → Mi cuenta → Organizaciones. Elegir emisor y tema, revisar autorizaciones y activar o retirar canales propios con destino verificado. Confirmar cambios y ver vigencia. | En teléfono resaltar la organización antes de retirar. No aparecen roles laborales. Un cambio en Delta no altera Bosque y prevalece frente a una importación. |
| `NT-Baja` | Enlace de correo en el dominio principal. Sin sesión mostrar la confirmación acotada al canal y finalidad. Al confirmar, mostrar resultado neutro y salida sin redirigir a otro acceso. | En teléfono acción visible sin rastreo ni contenido privado. Visita automática, prueba vencida y doble envío no revelan contactos. El POST automático del proveedor es independiente. |
| `NT-Dominio` | Configuración → Remitentes comerciales. Elegir dominio verificado o proveedor admitido. Mostrar estado de autenticación, límites, costo por organización, salud y remitente de prueba. | En teléfono presentar cada requisito en una fila. Dominio pendiente o suspendido impide publicar. Nunca usar el remitente de ingreso como reserva. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `NT-Publicos` | `/automatizaciones/publicos` | `F1` · `AudienceEditorPage.tsx` |
| `NT-Campana` | `/automatizaciones/campanas/{id}` | `F2` · `CampaignEditorPage.tsx` |
| `NT-Campana-Revision` | `/automatizaciones/campanas/{id}/revision` | `F3` · `CampaignReviewPage.tsx` |
| `NT-Consentimientos` | `/comunicados/consentimientos` | `F4` · `ConsentRegisterPage.tsx` |
| `NT-Importacion` | `/automatizaciones/importaciones/{id}` | `F5` · `ConsentImportPage.tsx` |
| `NT-Suscripciones-Organizaciones` | `/cuenta/suscripciones` | `F6` · `ContactSubscriptionsPage.tsx` |
| `NT-Baja` | `/avisos/gestionar` | `F7` · `ContactOptOutPage.tsx` |
| `NT-Dominio` | `/automatizaciones/remitentes` | `F8` · `SendingIdentityPage.tsx` |

Para crear desde una ficha con ID, el alta se abre desde su listado o editor y recibe la referencia al confirmar. En ningún caso se obtiene el acceso de la URL. Validar enlaces de retorno registrados. Si se pierde el permiso, salir sin conservar la carga en caché de otro perfil.

## Contrato

Cada fila define una operación. Leer acceso, tipos, cuota, 201, 202, concurrencia y control de integración con el [contrato común](../../contratos.md). Los campos seguidos de ? son opcionales. En una lectura, la tercera columna enumera filtros. En una escritura enumera el cuerpo. El permiso efectivo incluye siempre el del origen.

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/organization/automations/audiences` | B+ · `automations.campaigns.manage` | `search?, page` | 200 página de Audience | `GET` |
| `GET /api/organization/automations/audiences/{id}` | B+ · `automations.campaigns.manage` | — | 200 criteria,revision,version | `GET` |
| `POST /api/organization/automations/audiences` | B+ · `automations.campaigns.manage` | `name, purpose, criteriaRef` | 201 borrador | `W audiences.create@1` |
| `PUT /api/organization/automations/audiences/{id}` | B+ · `automations.campaigns.manage` | `name, purpose, criteriaRef, version` | 200 versión | `W audiences.edit@1` |
| `PUT /api/organization/automations/audiences/{id}/criteria` | B+ · `automations.campaigns.manage` | `criteria, version` | 200 versión | `H` |
| `DELETE /api/organization/automations/audiences/{id}` | B+ · `automations.campaigns.manage` | `version` | 204 borrador | `W audiences.remove@1` |
| `POST /api/organization/automations/audiences/{id}/snapshots` | B+ · `automations.campaigns.manage` | `revision, sourcePosition` | 202 snapshotId | `H` |
| `GET /api/organization/automations/audiences/{id}/snapshots/{snapshotId}` | B+ · `automations.campaigns.manage` | — | 200 avance,estado,corte,exclusiones | `GET` |
| `GET /api/organization/automations/campaigns` | B+ · `automations.campaigns.manage` | `purpose?, state?, page` | 200 página de Campaign | `GET` |
| `GET /api/organization/automations/campaigns/{id}` | B+ · `automations.campaigns.manage` | — | 200 Campaign,revision,version | `GET` |
| `POST /api/organization/automations/campaigns` | B+ · `automations.campaigns.manage` | `name, snapshotRef, templateRef, purpose, channel, senderRef, budget` | 201 borrador | `W campaigns.create@1` |
| `PUT /api/organization/automations/campaigns/{id}` | B+ · `automations.campaigns.manage` | `name, snapshotRef, templateRef, purpose, channel, senderRef, budget, version` | 200 versión | `W campaigns.edit@1` |
| `DELETE /api/organization/automations/campaigns/{id}` | B+ · `automations.campaigns.manage` | `version` | 204 borrador | `W campaigns.remove@1` |
| `POST /api/organization/automations/campaigns/{id}/estimate` | B+ · `automations.campaigns.manage` | `revision` | 200 cantidad,costo máximo,cobertura | `L` |
| `POST /api/organization/automations/campaigns/{id}/test` | B+ · `automations.campaigns.manage` | `revision, testEndpointRef` | 202 testId | `H` |
| `PUT /api/organization/automations/campaigns/{id}/schedule` | B+ · `automations.campaigns.manage` | `schedule, version` | 200 versión borrador | `H` |
| `POST /api/organization/automations/campaigns/{id}/submit` | B+ · `automations.campaigns.manage` | `revision, approvalRef?, reason, version` | 200 versión | `H` |
| `POST /api/organization/automations/campaigns/{id}/start` | B+ · `automations.campaigns.manage` | `revision, approvalRef?, reason, version` | 200 versión | `H` |
| `POST /api/organization/automations/campaigns/{id}/pause` | B+ · `automations.campaigns.manage` | `revision, approvalRef?, reason, version` | 200 versión | `H` |
| `POST /api/organization/automations/campaigns/{id}/resume` | B+ · `automations.campaigns.manage` | `revision, approvalRef?, reason, version` | 200 versión | `H` |
| `POST /api/organization/automations/campaigns/{id}/stop` | B+ · `automations.campaigns.manage` | `revision, approvalRef?, reason, version` | 200 versión | `H` |
| `GET /api/organization/communications/consents` | B · `notifications.consents.manage` | `purpose?, channel?, state?, page` | 200 padrón minimizado | `GET` |
| `POST /api/organization/communications/consents/{id}/suppress` | B · `notifications.consents.manage` | `reason, version` | 200 versión | `H` |
| `POST /api/organization/automations/consent-imports` | B+ · `automations.consents.manage` | `fileRef, sourceRevision, purpose, channel, mode` | 202 batchId | `H` |
| `GET /api/organization/automations/consent-imports/{id}` | B+ · `automations.consents.manage` | `after?` | 200 avance y motivos por fila | `GET` |
| `GET /api/me/communications/subscriptions` | C · `propio` | `page` | 200 página de vínculos | `GET` |
| `GET /api/me/communications/subscriptions/{id}` | C · `propio` | — | 200 emisor,choices,version | `GET` |
| `PUT /api/me/communications/subscriptions/{id}` | C · `propio` | `choices, destinationRevision, version` | 200 versión | `H` |
| `POST /api/public/notification-preferences/revoke` | Z · `anónimo` | `proof` | 204 neutro | `T` |
| `POST /api/public/notification-preferences/one-click/{proof}` | Z · `anónimo` | `List-Unsubscribe=One-Click` | 204 neutro | `T` |
| `GET /api/organization/automations/senders` | B+ · `automations.channels.manage` | `page` | 200 remitentes propios | `GET` |
| `POST /api/organization/automations/senders` | B+ · `automations.channels.manage` | `domainRef, profileRef, purpose` | 201 pendiente | `H` |
| `POST /api/organization/automations/senders/{id}/verify` | B+ · `automations.channels.manage` | `reason, version` | 200 versión | `H` |
| `POST /api/organization/automations/senders/{id}/disable` | B+ · `automations.channels.manage` | `reason, version` | 200 versión | `H` |
| `POST /api/webhooks/notifications/mail/{profileRef}` | W · `proveedor` | `evento firmado y eventRef` | 202 acuse técnico | `T` |
| `GET /api/organization/automations/senders/{id}` | B+ · `automations.channels.manage` | — | 200 dominio,perfil,estado,version | `GET` |
| `GET /api/organization/automations/campaigns/{id}/tests/{testId}` | B+ · `automations.campaigns.manage` | — | 200 estado y motivo | `GET` |

**Baja de un clic.** Usar una prueba opaca de un solo uso limitada a la baja. Una repetición conserva el 204 neutro. Antes de habilitar, verificar que borde, acceso HTTP, aplicación, trazas y errores omiten la prueba incluso al rechazarla. Un GET no cambia el consentimiento.

**Recepción de correo.** En K1 resolver la referencia pública mediante un índice global de enrutamiento de H01 antes de leer tablas por organización. Verificar firma, destino, generación y pertenencia antes de procesar. Ignorar el ámbito declarado por el cuerpo. Probar dos organizaciones, referencia revocada y traslado sin procesar en el destino anterior.

### Errores propios

- `Notifications.Audience.Changed` · 409 por corte o revisión diferente
- `Notifications.Campaign.OverBudget` · 422 excede costo
- `Notifications.Consent.Missing` · 422 solo sobre configuración administrable
- `Notifications.Sender.Unverified` · 409 antes de activar

**Campaign y Audience.** Un público devuelve definición, finalidad, versión y estado del corte. Una campaña incorpora id, snapshotRef, templateRef, senderRef, channel, purpose, budget, schedule, estado y revisión. Para una edición nueva de criterios, crear primero un borrador con selección vacía no publicable o referencia válida. En preview, test y submit comprobar la revisión solicitada. En start y resume exigir approvalRef vigente. Pausar o detener no requiere conceder otra aprobación.

## Datos

Diccionario del [contrato común](../../contratos.md). Cada fila nueva incorpora los campos comunes de su clase y los campos particulares indicados. Las referencias entre destinos son escalares y carecen de FK física.

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| T | `ContactAuthorizations` | `ContactRef:g, DestinationRevision:i, Purpose:k, Channel:k, Source:k, TextRevision:i, EvidenceRef:g?, GrantedAtUtc:t?, RevokedAtUtc:t?, State:k` | Núcleo. Única sujeto, destino, finalidad y canal. Índice supresiones |
| T | `ContactAuthorizationEvents` | `AuthorizationId:g, Sequence:i, Action:k, OccurredAtUtc:t, EvidenceDigest:h` | Núcleo. Historia mínima por autorización y secuencia |
| P | `PersonalSubscriptions` | `OwnerId:g, PartyRef:g, IssuerRef:g, Purpose:k, Channel:k, State:k, Position:i` | Proyección personal. Única por titular, vínculo, finalidad y canal |
| T | `AutomationAudiences` | `AudienceId:g, Revision:i, Name:s, Criteria:j, Purpose:k` | Única audiencia y revisión |
| T | `AudienceSnapshots` | `AudienceId:g, Revision:i, SourcePosition:s, Digest:h?, State:k, LastKey:s?, Total:i` | Índice por estado. Sin sellar hasta completar |
| T | `CampaignRecipients` | `SnapshotId:g, ContactRef:g, DestinationRevision:i, PartyRef:g?, RecipientKey:h, Eligibility:k` | Única por corte y destinatario autorizado. Cursor por corte e Id |
| T | `AutomationCampaigns` | `CampaignId:g, Revision:i, SnapshotId:g, Purpose:k, Channel:k, TemplateRef:g, TemplateRevision:i, SenderRef:g, SenderRevision:i, PolicyRevision:i, Digest:h, Schedule:j, Budget:m, State:k` | Única revisión, índice por estado e inicio |
| T | `ConsentImportRuns` | `FileRef:g, SourceRevision:i, Position:i, State:k, ExpiresAtUtc:t` | Clave por archivo, procedencia y versión. Purga del vínculo |
| T | `SendingIdentities` | `DomainRef:g, ProfileRef:g, Purpose:k, State:k, VerifiedAtUtc:t?` | Única por remitente y versión de destino |
| G | `UnsubscribeProofs` | `ProofHash:h, AuthorityRef:g, BindingRef:g, ExpiresAtUtc:t, ConsumedAtUtc:t?` | Núcleo. Huella única y ruta de autoridad protegida |
| T | `MailFeedbackEvents` | `ProfileRef:g, ProviderEventRef:h, EffectKey:h, Kind:k, ReceivedAtUtc:t` | Núcleo. Única por perfil y evento, ordenar evidencia sin contenido |
| G | `ContactSuppressionBarriers` | `BindingRef:g, Purpose:k, Channel:k, Generation:i, BlockedAtUtc:t, ConfirmedAtUtc:t?` | Núcleo. Clave opaca por vínculo, finalidad y canal. Un retiro pendiente impide admisión local y remota |
| T | `ContactFrequencyWindows` | `SubjectRef:g, Purpose:k, WindowStartUtc:t, Reserved:i, Sent:i` | Única sujeto, propósito y ventana. Cupo adicional transversal por emisor |

**Despliegue y reversión.** Habilitar primero retiro y supresión en todos los destinos, después altas verificadas y recién entonces campañas. Conciliar la posición de retiros antes de abrir un emisor. Al desactivar la venta, mantener preferencias y recepción de quejas.

**Carga y aislamiento.** Selección por páginas con corte estable, deduplicación por identidad autorizada y cuota por lote. Revalidar supresiones sin descargar la lista al navegador.

## Pasos

1. Alta del destinatario por vínculo autorizado, formulario de preferencias o importación con evidencia verificable. Registrar canal, destino, finalidad, procedencia, texto aceptado y retiro. Las altas importadas sin evidencia quedan excluidas. No buscar cuentas de otras organizaciones. Una fusión de contactos exige evidencia de identidad y conserva las restricciones más fuertes.

2. El administrador elige segmento tipado por recursos visibles, tema, remitente, contenido, frecuencia, costo y corte. Las campañas de servicio requieren relación válida. Las comerciales exigen autorización específica vigente. Preparar el conjunto antes de la aprobación y sellarlo al aprobar. Programar, pausar, detener y conciliar. Reanudar mantiene el corte. Volver a verificar cada contacto al enviar. Una prueba usa un destino de prueba propio verificado y nunca la audiencia real.

3. Para cuentas vinculadas, proyectar la parte compartida mediante ActivePartyPolicy y un participante por lado. La copia Consumer solo muestra información compartida. Para contactos externos, GET de la pantalla `/avisos/gestionar` presenta una confirmación neutra. POST retira exclusivamente el canal del emisor y finalidad autorizados. Enlace opaco de uso limitado, expiración, sin identificador público, cookies de operador, rastreadores ni tokens en logs. Una baja invalida pendientes y prevalece sobre una importación repetida.

### Orden de implementación

El [plan de N6](plan.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `Domain/Notifications/ContactAuthorization.cs` y termina la parte específica en `Application/Services/Notifications/MailFeedbackService.cs`. El front trabaja sobre el contrato aprobado y sus datos de prueba, con los estados de la tabla de pantallas. El registro y la verificación de cada escena figuran en [Front](plan.md#front).

## Acciones del asistente

NT-Publicos y NT-Campana aceptan borradores con referencias existentes. La edición de condiciones anidadas queda en el editor. org_campaign_status, org_audience_estimate y dataset campaign_outcomes por canal, período y propósito con grupos protegidos. El padrón, los desafíos y las autorizaciones no se exponen a credenciales.

El código de la última columna enlaza cada guardado con su propio contrato. `A` permite propuesta de la aplicación. `W` suma writer sólo para el recurso y el estado autorizados. `H` reserva la acción a una persona, `P` a Plataforma, `L` indica consulta sin efectos y `T` un borde técnico. Los GET no se publican automáticamente como herramientas. Aplicar la [matriz de exposición](../../contratos.md#asistente-reportes-y-mcp).

## Aceptación de contrato

### AV-06A · Público y revisión inmutables

Materializar un corte con posición y huella verificables. Derivar RecipientKey dentro de la organización de la identidad autorizada para la finalidad, el canal y la versión de destino. Unificar alias solo con equivalencia acreditada. Sellar corte, finalidad, canal, variantes de contenido y plantilla, remitente, política, presupuesto y programación. Un cambio posterior crea borrador.

**Prueba.** Probar cuenta vinculada y contacto equivalente, dos personas distintas que comparten teléfono, una autorización de otra organización y reanudación tras importar contactos nuevos.

**Resultado exigido.** Una obligación por equivalencia acreditada. No transferir permisos ni fusionar personas por dirección. Excluir no autorizados. Reanudar conserva el corte, sin ampliarlo. Un cambio de versión invalida la aprobación correspondiente.

### AV-06B · Retiro durante indisponibilidad

El núcleo acepta la baja aun con el módulo suspendido. Verificar la prueba opaca por vínculo, finalidad y canal. Antes de confirmar el retiro dejar la barrera mínima central por generación y continuar hacia el destino de forma durable. La admisión debe probar vigencia de esa barrera o detenerse. Una importación antigua no revierte el retiro.

**Prueba.** Abrir el enlace por GET, enviar dos POST de baja, interrumpir el destino, restaurar un respaldo anterior y volver a contratar.

**Resultado exigido.** GET no cambia nada. La respuesta pública es neutra. Una baja efectiva prevalece sobre el corte y el respaldo. Conciliar antes de reabrir, conservar en pausa y omitir fechas pasadas. No se borra evidencia de lo ya aceptado.

### AV-06C · Separación de audiencias

D5 y D6. No reutilizar autorizaciones de trabajo para promociones ni incluir datos de clientes en plantillas convertidas. Respetar los retiros incluso sin módulo o durante una restauración.

**Prueba y resultado exigido.** La misma persona es miembro y cliente en dos organizaciones. Retirar una finalidad en una de ellas. Mantener las otras obligaciones independientes y evitar reconstruir datos cruzando estimaciones.

**Comprobación visual.** Contrastar dos destinatarios del mismo recurso con finalidades diferentes. Al convertir contenido reutilizable, devolver al editor sin importar público, permiso de contacto ni aprobación.

## Qué verificar al arrancar

N5, autoridad de la interacción compartida resuelta en H09 y políticas comerciales de N4. Confirmar el flujo de baja y las proyecciones de cada lado.

## Decisiones tomadas

Cortes verificables, preferencias independientes del módulo comercial, baja sin cuenta y campaña B2C con remitente autorizado.

Trazabilidad de los criterios en la [matriz de correcciones](../../trazabilidad.md). NOT-002, NOT-005, NOT-006, NOT-011, NOT-012, NOT-018, NOT-023, NOT-030, NOT-031, NOT-034, NOT-035, NOT-036, NOT-041, NOT-046, NOT-053, NOT-054.

## Fuera de esta etapa

Número de WhatsApp y cambios del alcance empresarial.

## Cómo se cierra

Inés pertenece también a Delta. Verificar su lado Personal y un contacto externo sin cuenta. Importar sin consentimiento, retirar mientras el lote espera, repetir el enlace, cambiar de dirección y probar exclusiones de Bosque. Revisar que no haya crecimiento de la audiencia congelada.

| Dado | Cuando | Entonces |
|---|---|---|
| 100.000 contactos y un retiro a mitad de lote | Interrumpir entre páginas y repetir el cursor | El corte no crece y el retirado no recibe otra admisión |
| Bruno recibe correo opcional | Abrir GET de gestión y luego POST automático dos veces | GET no retira, POST suprime una sola vez sin revelar identidad |
| Se revoca en Personal con la operativa caída | Intentar emitir desde una copia atrasada | El bloqueo central impide admitir hasta reconciliar |
| Llega una queja antes de la aceptación técnica | Repetir el recibo y luego importar evidencia antigua | La supresión prevalece y se revisa el perfil |

## Requisitos previos

K0 confirma el inventario de fuentes, destino y módulos. Diseño coteja las escenas con la versión aprobada. K1 publica el contrato y sus ejemplos. En [verificación](../../verificacion.md) se distingue lo que requiere proveedor o dispositivo real.

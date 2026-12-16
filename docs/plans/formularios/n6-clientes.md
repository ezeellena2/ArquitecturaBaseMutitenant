# N6 · Clientes, consentimientos y campañas (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n6-clientes.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

[Comunicaciones](../../features/notificaciones-comunicaciones.md), [orígenes](../../features/notificaciones-integracion.md), [entrega](../../features/notificaciones-entrega.md) y [contrato común](../2026-12-15-notificaciones-contratos.md). Contrastar con `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` y `src/modules/whatsapp/broadcasts/pages/NewBroadcastPage.tsx` del front.

## Qué se construye

Permitir comunicaciones B2C por correo y bandeja personal para cuentas vinculadas y por correo para contactos externos habilitados.

## Pantallas

`NT-Publicos`, `NT-Campana`, `NT-Campana-Revision`, `NT-Consentimientos`, `NT-Baja` y sus pares móviles. El [encargo de Diseño](../2026-12-15-notificaciones-diseno.md) define las escenas, las referencias existentes y los estados de error de N6. Los nombres están pendientes de aprobación.

## Contrato

- CRUD R/audiences {name,criteria,purpose} y R/campaigns {audienceRevision,templateRevision,purpose,channel,schedule,budget}.
- GET R/consents por finalidad, canal y estado. POST R/consents/import {fileRef,sourceRevision,purpose,channel} → 202 con resultado paginado de aceptados y excluidos por evidencia. POST R/consents/{id}/suppress {reason,version} permite bloquear, sin conceder una nueva autorización. Requieren notifications.consents.manage y acceso al vínculo. El alta positiva procede del titular o de la evidencia validada.
- POST R/campaigns/{id}/estimate, /test, /submit, /schedule, /pause, /resume y /stop con {revision,version}. La prueba agrega testEndpointRef. La programación exige approvalRef y fecha vigente. notifications.campaigns.manage más origen, notifications.approve al aprobar.
- GET C/subscriptions y GET C/subscriptions/{id} → vínculos propios por organización y tema. PUT C/subscriptions/{id} {choices,version} → {version}. Revalidar el destino para cualquier alta.
- GET /avisos/gestionar de app principal.
- POST /api/public/notification-preferences/revoke {proof} → 204 neutro con cuota, controller anónimo explícito.
- Notifications.Audience.Changed (409), Notifications.Consent.Missing (422 solo para configuración propia).

Aplicar los prefijos, tipos, permisos, restricciones de escritura y respuestas del contrato común. K1 publica una operación por verbo y recurso con ejemplos de éxito, denegación y conflicto.

## Datos

NotificationConsents y retiros por emisor, contacto, finalidad, canal y versión de destino. NotificationAudiences, NotificationCampaigns y CampaignRecipients por revisión y referencia local. Prueba de baja protegida, mínima, temporal y revocable. Copia personal en su propio ámbito sin FK a miembros Business. Índice de supresión y cursor de ejecución por campaña.

**Carga y aislamiento.** Selección por páginas con corte estable, deduplicación por identidad autorizada y cuota por lote. Revalidar supresiones sin descargar la lista al navegador.

## Pasos

1. Alta del destinatario por vínculo autorizado, formulario de preferencias o importación con evidencia verificable. Registrar canal, destino, finalidad, procedencia, texto aceptado y retiro. Las altas importadas sin evidencia quedan excluidas. No buscar cuentas de otras organizaciones. Una fusión de contactos exige evidencia de identidad y conserva las restricciones más fuertes.

2. El administrador elige segmento tipado por recursos visibles, tema, remitente, contenido, frecuencia, costo y corte. Las campañas de servicio requieren relación válida. Las comerciales exigen autorización específica vigente. Al aprobar congelar la selección. Programar, pausar, detener y conciliar. Reanudar mantiene el corte. Volver a verificar cada contacto al enviar. Una prueba usa un destino de prueba propio verificado y nunca la audiencia real.

3. Para cuentas vinculadas, proyectar la parte compartida mediante ActivePartyPolicy y un participante por lado. La copia Consumer solo muestra información compartida. Para contactos externos, GET de gestión presenta una confirmación neutra. POST retira exclusivamente el canal del emisor y finalidad autorizados. Enlace opaco de uso limitado, expiración, sin identificador público, cookies de operador, rastreadores ni tokens en logs. Una baja invalida pendientes y prevalece sobre una importación repetida.

## Acciones del asistente

notificationaudiences y notificationcampaigns con create/edit/remove@1 en NT-Publicos y NT-Campana, solo borradores en MCP. notificationsubscriptions.edit@1 en Mi cuenta. org_campaign_status@1 y campaign_outcomes@1 con controles de cohortes. Autorización de contacto, baja y aprobación quedan fuera de MCP.

La [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp) define qué se puede guardar, listar e invocar. Los identificadores son de diseño hasta contrastar el catálogo en K1.

## Qué verificar al arrancar

N5, autoridad de la interacción compartida resuelta en H09 y políticas comerciales de N4. Confirmar el flujo de baja y las proyecciones de cada lado.

## Decisiones tomadas

Cuentas vinculadas y contactos externos autorizados. Aprobación humana para ampliar el público. Ver [decisiones de producto y propuestas técnicas](../2026-12-15-notificaciones.md#decisiones-y-alcance) para distinguir su estado.

## Fuera de esta etapa

Número de WhatsApp y cambios del alcance empresarial.

## Cómo se cierra

Inés pertenece también a Delta. Verificar su lado Personal y un contacto externo sin cuenta. Importar sin consentimiento, retirar mientras el lote espera, repetir el enlace, cambiar de dirección y probar exclusiones de Bosque. Revisar que no haya crecimiento de la audiencia congelada.

Aplicar la [matriz de verificación](../2026-12-15-notificaciones-verificacion.md). Registrar por separado Código listo y Verificada.

## Requisitos previos

Validar los puntos del arranque en K0, el tablero de N6 con sus estados y el contrato de K1 antes de implementar en paralelo.

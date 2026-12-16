# N4 · Políticas, plantillas y aprobaciones (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n4-politicas.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

[Comunicaciones](../../features/notificaciones-comunicaciones.md), [orígenes](../../features/notificaciones-integracion.md), [entrega](../../features/notificaciones-entrega.md) y [contrato común](../2026-12-15-notificaciones-contratos.md). Contrastar con `Application/Services/Platform/PlatformSettingsService.cs` y `src/areas/platform/settings/pages/PlatformSettingsPage.tsx` del front.

## Qué se construye

Configurar desde los paneles mínimos de riesgo, canales, máximos, plantillas multilingües y los dos modos de aprobación.

## Pantallas

`Plat-NT-Politicas`, `NT-Politicas`, `NT-Plantillas`, `NT-Plantilla`, `NT-Aprobaciones` y sus pares móviles. El [encargo de Diseño](../2026-12-15-notificaciones-diseno.md) define las escenas, las referencias existentes y los estados de error de N4. Los nombres están pendientes de aprobación.

## Contrato

- GET P/policies/{purpose} y R/policies/{purpose} → valores y origen efectivo. PUT con {risk,minimumApproval,limits,channels,version,reason} → {version}. R solo prepara cambios locales y no puede reducir mínimos. POST R/policies/{purpose}/apply {revision,approvalRef,version} activa tras confirmación humana autorizada.
- CRUD P/templates y R/templates {name,purpose,locales,fields,action,version?}.
- POST …/templates/preview {draft,locale} → vista ficticia.
- GET …/approvals.
- POST …/approvals/{id}/submit, /confirm, /approve, /return {revision,version,reason?}. platform.notifications.manage o notifications.manage. Aprobar requiere el permiso approve del ámbito.
- Notifications.Policy.Weaker (422), Notifications.Approval.Stale (409), Notifications.Approval.SameActor (403).

Aplicar los prefijos, tipos, permisos, restricciones de escritura y respuestas del contrato común. K1 publica una operación por verbo y recurso con ejemplos de éxito, denegación y conflicto.

## Datos

PlatformNoticePolicies y PlatformNoticeTemplates centrales. NotificationPolicies, NotificationTemplates y revisiones operativas. ApprovalRequests y decisiones separadas físicamente por ámbito, únicas por objeto, revisión y transición. Persistir huella de revisión, actor, instante y motivo seguro. Auditar sin contenido. Índices por estado y vencimiento.

**Carga y aislamiento.** Resolver política efectiva por lote y generación. Indexar revisiones activas y no recalcular todas las organizaciones al editar un máximo.

## Pasos

1. Plataforma define políticas por finalidad, canal, riesgo y tamaño, con umbrales, costo máximo, ritmos, retención, vigencia y modo mínimo. Una organización puede restringir más. Previsualizar qué campañas y reglas quedan fuera. Una reducción detiene las nuevas admisiones inválidas y revalida las pendientes. Toda modificación global exige motivo, segundo factor reciente y SecurityEvent. El mismo operador no entra a una organización para despachar.

2. Las plantillas tienen propietario, asunto, cuerpo, idioma, variables tipadas, acción interna y versión. Comparar revisiones y renderizar con datos ficticios. Si faltan traducciones o parámetros, impedir publicación. El texto comercial no admite credenciales, HTML libre ni enlaces suministrados por el modelo. Sin copiar comunicaciones obligatorias.

3. Flujo borrador → pendiente de aprobación → aprobado o devuelto → activo → pausado o retirado. Confirmación propia reforzada o aprobación por otra identidad. Sellar alcance, plantilla, finalidad, canal, criterio, vigencia, costo y revisión de política. Al cambiar alguno, reevaluar y solicitar nueva autorización. Doble aprobación concurrente resuelve una vez. Impedir reducción de control por el mismo acto a aprobar.

## Acciones del asistente

notificationtemplates.create/edit/remove@1 y notificationpolicies.edit@1 en NT-Plantilla y NT-Politicas → rutas R. Lecturas org_notification_templates@1 y org_notification_policy@1. Reporte de revisiones por estado. Escritores solo de borrador. Cambiar mínimo, confirmar, devolver y aprobar son operaciones humanas. Plataforma permanece fuera del MCP Business.

La [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp) define qué se puede guardar, listar e invocar. Los identificadores son de diseño hasta contrastar el catálogo en K1.

## Qué verificar al arrancar

N3 y máximos de módulos activos. Confirmar prueba reciente de segundo factor en cada acceso y reglas comerciales de suspensión. Crear el flujo reforzado para Business cuando falte, antes de permitir activaciones.

## Decisiones tomadas

Dos modos elegibles dentro de mínimos de Plataforma. El cambio de alcance requiere una nueva decisión humana. Ver [decisiones de producto y propuestas técnicas](../2026-12-15-notificaciones.md#decisiones-y-alcance) para distinguir su estado.

## Fuera de esta etapa

Despacho masivo y fuentes externas.

## Cómo se cierra

Intentar bajar el mínimo heredado. Aprobar desde otro rol de la misma identidad. Dos revisores compiten. Cambiar público tras aprobar. Quitar el permiso del revisor. Probar la versión anterior de una plantilla y desactivar un proveedor.

Aplicar la [matriz de verificación](../2026-12-15-notificaciones-verificacion.md). Registrar por separado Código listo y Verificada.

## Requisitos previos

Validar los puntos del arranque en K0, el tablero de N4 con sus estados y el contrato de K1 antes de implementar en paralelo.

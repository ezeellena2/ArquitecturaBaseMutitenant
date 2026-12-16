# N7 · WhatsApp y conversaciones (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n7-whatsapp.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

[Comunicaciones](../../features/notificaciones-comunicaciones.md), [orígenes](../../features/notificaciones-integracion.md), [entrega](../../features/notificaciones-entrega.md) y [contrato común](../2026-12-15-notificaciones-contratos.md). Contrastar con `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs` y `src/modules/whatsapp/templates/pages/TemplatesPage.tsx` del front.

## Qué se construye

Enviar por la WABA de la organización, relacionar la conversación con el aviso y conservar un dueño de cada efecto.

## Pantallas

`NT-WhatsApp`, `NT-Canal-Estado`, `NT-Conversacion` y sus pares móviles. El [encargo de Diseño](../2026-12-15-notificaciones-diseno.md) define las escenas, las referencias existentes y los estados de error de N7. Los nombres están pendientes de aprobación.

## Contrato

- GET R/whatsapp/options?purpose&after → opciones autorizadas.
- PUT R/rules/{id}/whatsapp o R/campaigns/{id}/whatsapp {numberRef,templateRef,locale,bindings,version} → borrador.
- GET R/deliveries/{id}/conversation → referencia permitida. Requiere notifications.manage o notifications.campaigns.manage y derecho del módulo sobre número y conversación.
- Notifications.Channel.Unavailable (409), Notifications.Template.Stale (409).

Aplicar los prefijos, tipos, permisos, restricciones de escritura y respuestas del contrato común. K1 publica una operación por verbo y recurso con ejemplos de éxito, denegación y conflicto.

## Datos

NotificationChannelBindings por definición, revisión y canal con IDs locales de número y plantilla. Índice único de correlación por emisor, evento e ID externo protegido. WhatsApp mantiene mensajes, ventanas, estados y recibos. Resumen en NotificationDeliveries sin copiar cuerpos o archivos.

**Carga y aislamiento.** Delegar la espera de Meta al ejecutor existente, limitar por número y organización, paginar opciones y correlacionar recibos sin buscar por teléfono en todas las cuentas.

## Pasos

1. Agregar WhatsApp al editor mediante el puerto del módulo. Para internos, vínculo vigente entre cuenta, teléfono verificado y conversación interna. Para clientes, coincidencia con el contacto y finalidad autorizada. Validar número, empresa, estado efectivo, idioma, WABA y aprobación de plantilla al seleccionar y antes de salir. El número de Plataforma queda excluido de salidas B2B de clientes.

2. Texto de servicio solo cuando la política actual de conversación lo autoriza. Fuera de ventana, una operación usa Utility aprobada con variables tipadas. Una promoción utiliza el circuito Marketing con baja incluso dentro de ventana. La aplicación controla el contenido, la autorización y el costo. Las respuestas rápidas son acciones tipadas de un caso autorizado. Si exigen confirmar, abrir la app.

3. Para una difusión o aviso de espera existente conservar el motor de WhatsApp y consultar su resultado. Migrar una política fija solo mediante corte por equipo, propósito y episodio, preservando lo ya enviado y la reversión. Sin nueva vía para acciones de E21. Registrar respuesta, derivación, toma, resolución y baja con identificador del proveedor y evento idempotente.

## Acciones del asistente

notificationwhatsapp.edit@1 abre NT-WhatsApp y guarda la selección en la ruta del tipo de borrador. org_notification_whatsapp_availability@1 y dimensión WhatsApp en notification_deliveries@1. Exponer a MCP solo opciones autorizadas y guardado de borrador. La conversación requiere su propia autorización.

La [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp) define qué se puede guardar, listar e invocar. Los identificadores son de diseño hasta contrastar el catálogo en K1.

## Qué verificar al arrancar

N6, módulo WhatsApp activo y configuración propia válida. Identificar todos los envíos existentes de E21, difusiones y espera por equipo antes de habilitar.

## Decisiones tomadas

Número propio de la organización. WhatsApp mantiene su circuito de entrega. Ver [decisiones de producto y propuestas técnicas](../2026-12-15-notificaciones.md#decisiones-y-alcance) para distinguir su estado.

## Fuera de esta etapa

Uso comercial del número de Plataforma y transferencia implícita de difusiones antiguas.

## Cómo se cierra

Cerrar la ventana después de programar. Revocar plantilla en una WABA, quitar el número y cambiar el contacto vinculado. Repetir webhook, recibir baja y demorar recibo de aceptación. Probar E21 y aviso por equipo simultáneos sin duplicación. Retirar WhatsApp y conservar correo.

Aplicar la [matriz de verificación](../2026-12-15-notificaciones-verificacion.md). Registrar por separado Código listo y Verificada.

## Requisitos previos

Validar los puntos del arranque en K0, el tablero de N7 con sus estados y el contrato de K1 antes de implementar en paralelo.

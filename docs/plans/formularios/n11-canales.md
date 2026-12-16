# N11 · Push, SMS, avisos internos, webhooks y chat (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n11-canales.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

[Comunicaciones](../../features/notificaciones-comunicaciones.md), [orígenes](../../features/notificaciones-integracion.md), [entrega](../../features/notificaciones-entrega.md) y [contrato común](../2026-12-15-notificaciones-contratos.md). Contrastar con `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs` y `src/modules/whatsapp/templates/pages/TemplatesPage.tsx` del front.

## Qué se construye

Administrar un catálogo ampliable de canales con certificación independiente y alternativas preaprobadas.

## Pantallas

`NT-Canales`, `NT-Canal`, `NT-Dispositivos`, `NT-Preferencia-Canal` y sus pares móviles. El [encargo de Diseño](../2026-12-15-notificaciones-diseno.md) define las escenas, las referencias existentes y los estados de error de N11. Los nombres están pendientes de aprobación.

## Contrato

- GET P/channels y PUT P/channels/{key} {enabled,limits,capabilities,version,reason}.
- CRUD R/channel-bindings {kind,senderRef,credentialRef,scope,version?}.
- POST R/channel-bindings/{id}/verify y /test. POST/DELETE U/devices y /{id}.
- PUT U/channel-preferences {choices,version}. platform.notifications.manage, notifications.channels.manage o propietario.
- Notifications.Channel.Unsupported (422), Notifications.Channel.NotVerified (409).

Aplicar los prefijos, tipos, permisos, restricciones de escritura y respuestas del contrato común. K1 publica una operación por verbo y recurso con ejemplos de éxito, denegación y conflicto.

## Datos

PlatformChannelPolicies centrales. NotificationChannelBindings incorpora adaptador y referencia protegida. NotificationDevices por propietario, acceso y huella de instalación. NotificationDeliveryReceipts con unicidad por proveedor, destino y evento. Verificación temporal y rotación. Limpieza de tokens inválidos y desvinculación inmediata. Webhook conserva el mínimo de auditoría.

**Carga y aislamiento.** Separar consumidores por perfil de espera y duración, cuotas por proveedor y organización. Reservar costo por efecto, sin pools propios por canal ni envíos en peticiones de UI.

## Pasos

1. Plataforma habilita familias y proveedores, costos, cuota y tipos de contenido. La organización configura su remitente o conexión verificados y elige canales admitidos. El usuario confirma cada dispositivo y destino. Ninguna preferencia de un navegador se hereda al cambiar de cuenta.

2. Entregas independientes por adaptador. Aviso interno con vigencia, prioridad, accesibilidad y acuse. Web push con permiso explícito por dispositivo y contenido mínimo en bloqueo. Push móvil mediante aplicación registrada y token rotado. SMS con número verificado, baja, segmentos y costo previsto. Webhook con endpoint verificado, firma, versión y recibo sin PII. Chat de equipo con espacio y canal previamente aprobados, minimización y revocación al perder el vínculo. No usar un conector externo de lectura como transporte de salida.

3. La secuencia respeta preferencia, finalidad, urgencia y disponibilidad. Si un canal no es elegible, considerar solo alternativas autorizadas antes del envío. Ante rechazo confirmado anterior a la aceptación, permitir la siguiente opción de la revisión aprobada. Una aceptación o incertidumbre detiene esa cadena. Una demora de acuse puede originar un escalamiento distinto y explícito.

4. Certificar por separado interno, web, móvil, SMS, webhook y chat. La falta de receptor o proveedor deja el adaptador deshabilitado y su certificación pendiente. Las demás familias conservan su propio estado.

## Acciones del asistente

notificationchannels.edit@1 y notificationchannelpreferences.edit@1 preparan opciones sin credenciales ni direcciones. org_notification_channel_health@1 y dimensión adaptador en resultados. Exclusión humana de dispositivos y verificación. No exponer una acción de HTTP libre ni un destino arbitrario.

La [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp) define qué se puede guardar, listar e invocar. Los identificadores son de diseño hasta contrastar el catálogo en K1.

## Qué verificar al arrancar

N10 como orden de entrega. Reutilizar N4, N6 y el contrato de adaptadores. Verificar credenciales, consentimiento, costo, entorno de prueba y capacidades de cada proveedor. Confirmar la existencia de una app receptora para publicación móvil nativa.

## Decisiones tomadas

Plataforma habilita cada familia y la organización configura sus canales. Ver [decisiones de producto y propuestas técnicas](../2026-12-15-notificaciones.md#decisiones-y-alcance) para distinguir su estado.

## Fuera de esta etapa

Acceso automático a contactos de un dispositivo y habilitar adaptadores por el solo hecho de estar instalados.

## Cómo se cierra

Probar seis adaptadores con dobles y su contrato de rechazo, duplicado, demora, aceptación e incertidumbre. Cambiar usuario del navegador, revocar dispositivo y retirar chat. Probar costo de SMS, webhook repetido, acuse en otra copia y alternativa excluida por consentimiento.

Aplicar la [matriz de verificación](../2026-12-15-notificaciones-verificacion.md). Registrar por separado Código listo y Verificada.

## Requisitos previos

Validar los puntos del arranque en K0, el tablero de N11 con sus estados y el contrato de K1 antes de implementar en paralelo.

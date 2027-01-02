---
title: "Configuración"
icon: "settings"
description: "Los topes y plazos que valen para toda la plataforma."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/plataforma/configuracion) · [Recorridos de QA](/manual/pruebas/index)</Tip>

La configuración global del servicio: registro y altas, contacto, nombre y correos, retención, vigencia de la cola de salida y límites de uso. El panorama del área está en el [resumen](/features/plataforma).

## Integraciones · Jira

En `/api/platform/settings/integrations/jira`, el permiso `platform.settings.manage` habilita la consulta de estado, la prueba de identidad y la renovación. Las dos últimas requieren una prueba reciente del segundo factor. El `POST /test` devuelve una referencia temporal para la misma cuenta, sesión y versión. El `PUT` confirma con esa referencia y el motivo. El estado nunca contiene la clave ni el resultado completo del proveedor. Una clave de cuenta de servicio con el correo de otra cuenta se rechaza sin consultar a Jira, con 400 `Settings.Jira.ServiceAccountEmailRequired` en `email`.

La conexión queda disponible aunque se retire Soporte. Cada módulo comprueba los permisos de su proyecto. Para probar la rotación sin afectar a los pedidos, seguí la [guía de la conexión](/despliegue/jira).

## Integraciones · OpenRouter

`/api/platform/settings/integrations/openrouter` sigue el mismo circuito que Jira, con el permiso `platform.settings.manage`, segundo factor reciente para probar y guardar, comprobante temporal y motivo. Vive en `OpenRouterConnectionService` y se registra en el núcleo, también sin Soporte ni Asistente. Ninguna respuesta, registro o evento contiene la clave. La conexión sola no gasta: cada consumidor exige su propio presupuesto. El primero es la [clasificación de Soporte](/features/soporte#clasificación-con-ia). La clave propia de cada organización no está conectada: la pantalla existe, pero ninguna función la usa.

## Configuración global

- **Rutas:** `GET /api/platform/settings` (`platform.settings.read`) y `PUT` (`platform.settings.manage`, con prueba reciente). El PUT pide motivo y versión, sin Idempotency-Key.
- **Conflicto:** una versión vieja da 409 sin guardar ni dejar evento.
- **Guardado:** el cambio y su `SecurityEvent` van juntos, y la caché se invalida después del commit.
- **Campos que faltan:** en el PUT conservan lo guardado; un logo vacío lo quita.
- **Contacto sin sesión:** `GET /api/contact` da los correos de contacto. Con la cuenta suspendida, el ingreso y los registros muestran el de soporte; si no hay o no se puede leer, el aviso va sin dirección.
- **Qué va en pantalla y qué en `appsettings`:** [reglas de negocio en pantalla](/despliegue/en-pantalla).

| Grupo | Campos | Valores y límites |
|---|---|---|
| Registro y altas | `consumerSignup` (`Open`, `Closed`), `businessSignup` (`Open`, `RequiresApproval`, `Closed`), `maxOwnedOrganizations` | organizaciones propias por persona, de 1 a 50 |
| Contacto | `salesEmail`, `supportEmail` | obligatorios al guardar; vacíos hasta que se cargan; el diff solo dice que cambiaron |
| Nombre y correos | `appName`, `senderName`, `emailLogoUrl`; `senderAddress` solo lectura (`Email:Smtp:FromAddress`) | `PlatformSettingsLimits` |
| Privacidad y retención | `loginAuditRetentionMonths`, `loginCodeRetentionDays`, `closedInvitationRetentionDays`, `integrationFeedbackRetentionDays` | `PlatformSettingsLimits` (valor de entrada, mínimo y máximo) |
| Vigencia máxima de la cola de salida | `outboxValidity` | `PlatformOutboxValidity`, abajo |
| Límites de uso | `rateLimits` | los trece perfiles de [Límites de uso](/rules/cuotas) |
| Módulos | partes de WhatsApp, Asistente e Integraciones | sus fichas |

- **Gracia de la baja:** fija en `PlatformSettings.DeletionGraceDays` y fuera del editor.
- **Cuotas:** enviar `rateLimits` exige los doce perfiles de siempre. `IntegrationCall` puede faltar mientras conviven dos versiones y conserva lo guardado ([ADR 0060](/decisions/0060-dos-versiones-conviven)). Cualquier ruta puede responder 429 `Security.RateLimit.Exceeded` con `Retry-After`.

### Vigencia máxima de la cola de salida

| Categoría | De entrada | Rango |
|---|---:|---:|
| Respuestas automáticas del bot | 15 minutos | 1 a 60 minutos |
| Mensajes de chat y plantillas | 24 horas | 1 a 72 horas |
| Difusiones | 24 horas | 1 a 72 horas |
| Avisos de cuenta y alertas | 24 horas | 1 a 72 horas |
| Avisos legales obligatorios de baja o cierre | 72 horas | 24 a 168 horas |

- **Guardado:** los cinco valores van juntos, con motivo y versión. Un cliente que omite el grupo conserva lo guardado.
- **Al encolar:** cada envío nuevo lee la configuración y sella su plazo.
- **Plazos especiales:** las difusiones cuentan desde la salida programada. En el chat manda la ventana de Meta si vence antes. Los códigos, las invitaciones y los Flows tienen su propio vencimiento ([ADR 0066](/decisions/0066-lo-que-no-se-sabe-si-salio)).

---

*Revisado el 13/12/2026.*

# N7 · WhatsApp y conversaciones (spec)

**Estado:** pendiente · escrita el 20/12/2026. Se rehace contra el código cuando le toque · [plan](plan.md) · [spec del área](../../spec.md)

**Espera de verdad:** los trabajos 11 y 12, que tocan los mismos envíos, y [N2](../n02-escalamientos/plan.md) B. Las campañas, [N6](../n06-clientes/plan.md). Mandar de verdad, plantillas aprobadas por Meta. Medir el consumo hace falta para habilitar, no para programar.

## Qué leer

1. [Spec del área](../../spec.md), [canales](../../spec-parte-canales.md) y [decisiones](../../spec-parte-decisiones.md).
2. **Fichas:** [modulos](../../../../rules/modulos.md), [permisos](../../../../rules/permisos.md), [telefonos](../../../../rules/telefonos.md), [cuotas](../../../../rules/cuotas.md), [datos-personales](../../../../rules/datos-personales.md).
3. **Código:** `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs`, `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs`, `src/modules/whatsapp/templates/pages/TemplatesPage.tsx`.

## Qué se construye

Enviar por la WABA de la organización, relacionar la conversación con el aviso y conservar un dueño de cada efecto.

Una campaña con WhatsApp abre el envío original y respeta el estado de ese número.

**Condición de seguridad.** No copiar el consentimiento local de WhatsApp en dos campos editables. Para un destino migrado, el registro de autorización del núcleo es autoridad de finalidad. WhatsApp sigue siendo autoridad de vínculo, estado del número, plantilla, ventana y baja del canal. Una negativa de cualquiera impide admitir.

## Pantallas

**Alcance visual del 20/12 · [AV-07B](#aceptación-de-contrato) · F1–F3.** 36–38. En el editor de aviso puntual ofrecer WhatsApp de la organización solo si es elegible. Mostrar plantilla e idioma, omisión por canal no disponible y resultado incierto. Abrir la conversación únicamente con autorización vigente. Separar el uso del canal para entregar del alta asistida de N9.

**Ajustes aprobados el 20/12/2026.** `variantes` con `NA-WhatsApp`, `NA-Entrega`. `avisos` con `NA-Crear`. El envío por WhatsApp sigue siendo distinto del ingreso conversacional.

**Base aprobada el 17/12/2026:** `V3D-WhatsApp`, `V3D-Estado`, `V3D-Conversacion` y sus pares `M-`. Pasos y versión compacta, en [diseño](../../diseno.md).

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `NT-WhatsApp` | Desde regla o campaña elegir cuenta y número propios, plantilla autorizada, finalidad, idioma y correspondencia de parámetros. Mostrar alcance y costo antes de guardar. | En móvil destacar el número elegido. Plantilla retirada, ventana cerrada o cuenta ajena bloquean la salida. No ofrecer números de Plataforma. |
| `NT-Canal-Estado` | Desde diagnóstico ver configuración efectiva, disponibilidad por número, idioma y plantilla, sincronización y resultado correlacionado con Difusiones. Enlazar al editor original. | En móvil separar disponibilidad de resultado. Ante desconexión mostrar última comprobación y suspender nuevas admisiones sin enviar de nuevo. |
| `NT-Conversacion` | Desde entrega autorizada abrir conversación existente, ver relación con campaña, respuesta, derivación y baja. Desde Difusiones abrir la misma ejecución por referencia. | En móvil volver a la conversación y conservar posición. Perder el permiso elimina el vínculo. Con solo WhatsApp contratado subsiste la difusión simple. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `NT-WhatsApp` | Panel en regla o campaña | `F1` · `WhatsAppDeliveryPage.tsx` |
| `NT-Canal-Estado` | `/automatizaciones/canales/whatsapp` | `F2` · `WhatsAppAvailabilityPage.tsx` |
| `NT-Conversacion` | Dentro de la conversación autorizada de WhatsApp | `F3` · `NoticeConversation.tsx` |

## Contrato

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/organization/automations/whatsapp/options` | B+ · `automations.read` | `purpose, after?, senderRef?` | 200 cursor de plantillas y capacidades | `GET` |
| `PUT /api/organization/automations/rules/{id}/whatsapp` | B+ · `automations.manage` | `senderRef, templateRef, locale, bindingsRef, version` | 200 versión borrador | `W rulewhatsapp.edit@1` |
| `PUT /api/organization/automations/campaigns/{id}/whatsapp` | B+ · `automations.campaigns.manage` | `senderRef, templateRef, locale, bindingsRef, version` | 200 versión borrador | `W campaignwhatsapp.edit@1` |
| `GET /api/organization/automations/deliveries/{id}/conversation` | B+ · `automations.read` | — | 200 conversationRef si accesible | `GET` |
| `GET /api/organization/automations/whatsapp/health` | B+ · `automations.channels.manage` | `senderRef` | 200 estado,comprobación,restricción | `GET` |
| `GET /api/organization/automations/campaigns/{id}/broadcast` | B+ · `automations.campaigns.manage` | — | 200 vínculo autorizado a difusión | `GET` |

### Errores propios

- `Notifications.Channel.Unavailable` · 409 si número caído
- `Notifications.Template.Stale` · 409 al cambiar aprobación
- `Notifications.Conversation.NotFound` · 404 por falta de visibilidad
- `Notifications.Binding.InvalidPurpose` · 422 al mezclar promoción y servicio.

**Binding.** Referencias del número, plantilla, configuración de variables y revisión de destino. La configuración apunta a un conjunto validado de bindings del módulo, nunca a un mapa arbitrario proveniente del chat. La consulta de disponibilidad responde último control, alcance y restricciones. Una referencia de conversación se reautoriza en WhatsApp al abrirla.

## Datos

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| T | `AutomationWhatsAppBindings` | `DefinitionRef:g, Revision:i, SenderRef:g, TemplateRef:g, Locale:k, BindingsRef:g` | Única por definición y versión. Sin secretos ni contenido de conversación |
| T | `WhatsAppEffectLinks` | `EffectKey:h, SenderRef:g, BroadcastRef:g?, MessageRef:g?, ProviderRef:h?, State:k` | Dueño WhatsApp. Única por efecto y emisor. Correlación aun con módulo comercial retirado |
| T | `WhatsAppConsentPositions` | `ContactRef:g, SourceSequence:i, DestinationRevision:i, AppliedAtUtc:t` | Posición de proyección por vínculo. No contiene una segunda elección editable |

**Despliegue y reversión.** Copiar al padrón solo evidencia válida y retiros del canal, conservando la procedencia. Comparar decisiones en lectura paralela sin emitir. Cortar por número y finalidad. Si difieren, mantener supresión y devolver el control al flujo previo sin duplicar la obligación.

**Carga y aislamiento.** Delegar la espera de Meta al ejecutor existente, limitar por número y organización, paginar opciones y correlacionar recibos sin buscar por teléfono en todas las cuentas.

## Pasos

1. Agregar WhatsApp al editor mediante el puerto del módulo. Para internos, vínculo vigente entre cuenta, teléfono verificado y conversación interna. Para clientes, coincidencia con el contacto y finalidad autorizada. Validar número, empresa, estado efectivo, idioma, WABA y aprobación de plantilla al seleccionar y antes de salir. El número de Plataforma queda excluido de salidas B2B de clientes.

2. Texto de servicio solo cuando la política actual de conversación lo autoriza. Fuera de ventana, una operación usa Utility aprobada con variables tipadas. Una promoción utiliza el circuito Marketing con baja incluso dentro de ventana. La aplicación controla el contenido, la autorización y el costo. Las respuestas rápidas son acciones tipadas de un caso autorizado. Si exigen confirmar, abrir la app.

3. Para una difusión o aviso de espera existente conservar el motor de WhatsApp y consultar su resultado. Migrar una política fija solo mediante corte por equipo, propósito y episodio, preservando lo ya enviado y la reversión. Sin nueva vía para acciones de E21. Registrar respuesta, derivación, toma, resolución y baja con identificador del proveedor y evento idempotente.

## Acciones del asistente

La [matriz completa](../../spec-parte-canales.md#matriz-por-operación) está en Canales.

NT-WhatsApp usa dos IDs separados para los dos recursos, con referencias ya validadas. org_automation_whatsapp_availability y dimensión WhatsApp en automation_deliveries. Para conversaciones se conservan los permisos, lector y exclusiones del propio módulo.

## Aceptación de contrato

### AV-07A · Un solo envío de WhatsApp

Aplicar las [decisiones 321 y 323](../../../formularios/hoja-de-ruta.md#decisiones-del-traspaso-22) cuando se reutilice la bandeja. Retomar o enviar un Flow es una confirmación del operador. La aprobación de una campaña no autoriza ninguna de esas acciones ni resuelve entradas pendientes de revisión. Una plantilla enviada no abre la ventana. No sustituir el formulario por otra versión ni cambiar de número si la plantilla deja de ser válida.

Relacionar emisor y efecto con la difusión o mensaje original. El módulo comercial solicita por puerto y consulta ese resultado. WhatsApp valida estado del número, vínculo, ventana, plantilla e idioma, conserva el transporte y aplica retiros. El núcleo conserva la finalidad. Separar el remitente de Plataforma reservado para Soporte y su acuse de chat.

**Prueba.** Abrir el mismo envío desde campaña y Difusiones. Repetir con número caído, versión de plantilla desplazada, retiro durante la migración, vínculo de conversación revocado y acuse en chat.

**Resultado exigido.** Una sola entrega correlacionada y un cargo. Los cambios bloquean lo pendiente sin probar otro número. Sin permiso no se abre la conversación. El acuse de chat no desencadena un aviso adicional.

### AV-07B · Un solo transporte

Extender D6 al número propio autorizado. Correlacionar esperas y difusiones con E10, incluido «No avisar». Mantener separado el contacto de seguridad de Identidad. No crear una segunda agenda o ruta de proveedor.

**Prueba y resultado exigido.** Sin plantilla, sin vínculo o sin módulo, explicar la omisión. Cancelar una espera al atender y reentregar la referencia antigua. Comparar ambos accesos a la difusión, una sola entrega. Un resultado incierto impide sustitución.

**Comprobación visual.** Retirar el número o la plantilla antes de la salida. Respetar «No avisar» en esperas de E10. Mostrar una sola entrega aun cuando exista evidencia en ambas vistas.

## Qué verificar al arrancar

WhatsApp prendido y configurado. Identificar todos los envíos que ya existen (E21, difusiones y espera por equipo) antes de habilitar. Antes de habilitar, comprobar la decisión 321 y reusar la recuperación de KAN-667 y la estimación por plantilla: cortar después de aceptar una plantilla Utility, conciliar y reintentar sin un segundo envío ni cargo.

## Decisiones tomadas

Canal de organización certificado y conversaciones enlazadas desde reglas o campañas sin motor de envío paralelo.

Puntos de las [revisiones](../../spec-parte-decisiones.md): NOT-005, NOT-006, NOT-011, NOT-022, NOT-034, NOT-051.

## Fuera de esta etapa

Uso comercial del número de Plataforma y transferencia implícita de difusiones antiguas.

## Cómo se cierra

Cerrar la ventana después de programar. Revocar plantilla en una WABA, quitar el número y cambiar el contacto vinculado. Repetir webhook, recibir baja y demorar recibo de aceptación. Probar E21 y aviso por equipo simultáneos sin duplicación. Retirar WhatsApp y conservar correo.

| Dado | Cuando | Entonces |
|---|---|---|
| Solo WhatsApp instalado | Crear difusión y luego contratar automatizaciones | El historial permanece y no se repite la difusión |
| Número correcto al programar | Revocar plantilla antes de salir | Estado no elegible, ningún texto libre sustituto |
| Baja durante transición de padrón | Repetir webhook y resincronizar | Una misma supresión efectiva y ningún envío provisional |
| Mensaje con aceptación dudosa | Consultar conversación sin permiso | Ningún cambio de canal ni entrega de conversación |

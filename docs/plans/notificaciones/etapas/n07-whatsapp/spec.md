# N7 · WhatsApp y conversaciones (spec)

_Consolidación · 2026-12-20 · Clave `n7-whatsapp`_

**Estado:** pendiente · [Plan de ejecución](plan.md) · [Programa de notificaciones](../../plan-maestro.md)

## Qué leer

1. [N6 · Clientes, consentimientos y campañas](../n06-clientes/spec.md). Confirmar las capacidades usadas en K0.
2. Leer el [contrato común](../../contratos.md), las [decisiones aprobadas](../../plan-maestro.md#decisiones-y-alcance) y [orígenes e integraciones](../../../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [modulos](../../../../rules/modulos.md), [permisos](../../../../rules/permisos.md), [telefonos](../../../../rules/telefonos.md), [cuotas](../../../../rules/cuotas.md), [datos-personales](../../../../rules/datos-personales.md). Aplicar además las [reglas por frontera](../../verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs`, `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs`, `src/modules/whatsapp/templates/pages/TemplatesPage.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

5. [Reglas y avisos](../../reglas-y-avisos.md), [creación asistida](../../creacion-asistida.md) y [entrega programada](../../entrega-programada.md). Aplicar al alcance de N7 y a las funciones ya disponibles.

## Qué se construye

Enviar por la WABA de la organización, relacionar la conversación con el aviso y conservar un dueño de cada efecto.

Una campaña con WhatsApp abre el envío original y respeta el estado de ese número.

**Condición de seguridad.** No copiar el consentimiento local de WhatsApp en dos campos editables. Para un destino migrado, el registro de autorización del núcleo es autoridad de finalidad. WhatsApp sigue siendo autoridad de vínculo, estado del número, plantilla, ventana y baja del canal. Una negativa de cualquiera impide admitir.

## Pantallas

**Alcance visual del 20/12 · [AV-07B](#aceptación-de-contrato) · F1–F3.** 36–38. En el editor de aviso puntual ofrecer WhatsApp de la organización solo si es elegible. Mostrar plantilla e idioma, omisión por canal no disponible y resultado incierto. Abrir la conversación únicamente con autorización vigente. Separar el uso del canal para entregar del alta asistida de N9. [Criterio de Diseño](../../diseno/general.md#avisos-puntuales-internos).

**[NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado).** `variantes` con `NA-WhatsApp`, `NA-Entrega`. `avisos` con `NA-Crear`. Cada ID incluye su par `M-` en las cuatro marcas del inventario. El envío por WhatsApp sigue siendo distinto del ingreso conversacional.

**Presentación de base.** [V3D](../../diseno/n7-n9.md) aprobada el 17/12/2026 para 36–38 en Genérico, Nexobyte, Tower Travel y Del Sud. Pasos 1–3 de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/recorridos/v3d-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/recorridos/v3d-telefono.json). Usar `V3D-WhatsApp`, `V3D-Estado`, `V3D-Conversacion` y sus pares con prefijo `M-` en el [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/estudio/V3D-Notificaciones/canvas.json). Las parejas originales conservan la trazabilidad funcional.

[Seguimiento de Diseño](../../diseno/general.md). [Versión aprobada del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/estudio/NT-Bandeja/canvas.json) (front `6cbe1dc2`). Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/recorridos/avisos-n07-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/recorridos/avisos-n07-telefono.json).

**Aprobación de producto del 16/12/2026.** Pantallas 36–38 en Genérico, Nexobyte, Tower Travel y Del Sud. Escritorio de 1440 × 900 y teléfono de 390 × 844. Incluye la vista principal y los casos alternativos del recorrido vinculado en cada tamaño. Quedan fuera las copias, otras marcas y revisiones posteriores. La implementación y las pruebas de aplicación siguen pendientes.

Pares aprobados en orden de recorrido · `NT-WhatsApp` / `M-NT-WhatsApp` · `NT-Canal-Estado` / `M-NT-Canal-Estado` · `NT-Conversacion` / `M-NT-Conversacion`.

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

Para crear desde una ficha con ID, el alta se abre desde su listado o editor y recibe la referencia al confirmar. En ningún caso se obtiene el acceso de la URL. Validar enlaces de retorno registrados. Si se pierde el permiso, salir sin conservar la carga en caché de otro perfil.

## Contrato

Cada fila define una operación. Leer acceso, tipos, cuota, 201, 202, concurrencia y control de integración con el [contrato común](../../contratos.md). Los campos seguidos de ? son opcionales. En una lectura, la tercera columna enumera filtros. En una escritura enumera el cuerpo. El permiso efectivo incluye siempre el del origen.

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

Diccionario del [contrato común](../../contratos.md). Cada fila nueva incorpora los campos comunes de su clase y los campos particulares indicados. Las referencias entre destinos son escalares y carecen de FK física.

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

### Orden de implementación

El [plan de N7](plan.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `Domain/WhatsApp/WhatsAppCustomer.cs` y termina la parte específica en `Infrastructure/Modules/WhatsApp/Persistence/WhatsAppEffectLinkConfiguration.cs`. El front trabaja sobre el contrato aprobado y sus datos de prueba, con los estados de la tabla de pantallas. El registro y la verificación de cada escena figuran en [Front](plan.md#front).

## Acciones del asistente

NT-WhatsApp usa dos IDs separados para los dos recursos, con referencias ya validadas. org_automation_whatsapp_availability y dimensión WhatsApp en automation_deliveries. Para conversaciones se conservan los permisos, lector y exclusiones del propio módulo.

El código de la última columna enlaza cada guardado con su propio contrato. `A` permite propuesta de la aplicación. `W` suma writer sólo para el recurso y el estado autorizados. `H` reserva la acción a una persona, `P` a Plataforma, `L` indica consulta sin efectos y `T` un borde técnico. Los GET no se publican automáticamente como herramientas. Aplicar la [matriz de exposición](../../contratos.md#asistente-reportes-y-mcp).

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

N6, módulo WhatsApp activo y configuración propia válida. Identificar todos los envíos existentes de E21, difusiones y espera por equipo antes de habilitar.

## Decisiones tomadas

Canal de organización certificado y conversaciones enlazadas desde reglas o campañas sin motor de envío paralelo.

Trazabilidad de los criterios en la [matriz de correcciones](../../trazabilidad.md). NOT-005, NOT-006, NOT-011, NOT-022, NOT-034, NOT-051.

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

## Requisitos previos

K0 confirma el inventario de fuentes, destino y módulos. Diseño coteja las escenas con la versión aprobada. K1 publica el contrato y sus ejemplos. En [verificación](../../verificacion.md) se distingue lo que requiere proveedor o dispositivo real.

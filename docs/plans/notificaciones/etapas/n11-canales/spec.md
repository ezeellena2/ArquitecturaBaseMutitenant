# N11 · Push, SMS, avisos internos, webhooks y chat (spec)

_Consolidación · 2026-12-20 · Clave `n11-canales`_

**Estado:** pendiente · [Plan de ejecución](plan.md) · [Programa de notificaciones](../../plan-maestro.md)

## Qué leer

1. [N4 · Políticas, plantillas y aprobaciones](../n04-politicas/spec.md), [N6 · Clientes, consentimientos y campañas](../n06-clientes/spec.md), [N8 · Catálogo de eventos, empresas y secuencias](../n08-secuencias/spec.md). Confirmar las capacidades usadas en K0.
2. Leer el [contrato común](../../contratos.md), las [decisiones aprobadas](../../plan-maestro.md#decisiones-y-alcance) y [orígenes e integraciones](../../../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [telefonos](../../../../rules/telefonos.md), [datos-personales](../../../../rules/datos-personales.md), [cuotas](../../../../rules/cuotas.md), [modulos](../../../../rules/modulos.md), [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md), [numeros-y-moneda](../../../../rules/numeros-y-moneda.md). Aplicar además las [reglas por frontera](../../verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs`, `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs`, `src/modules/whatsapp/templates/pages/TemplatesPage.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

5. [Reglas y avisos](../../reglas-y-avisos.md), [creación asistida](../../creacion-asistida.md) y [entrega programada](../../entrega-programada.md). Aplicar al alcance de N11 y a las funciones ya disponibles.

## Qué se construye

Administrar un catálogo ampliable de canales con certificación independiente y alternativas preaprobadas.

Una organización habilita canales por finalidad y el destinatario elige entre opciones autorizadas.

**Condición de seguridad.** Separar el segundo proveedor del mismo canal del salto entre canales. Una aceptación, una duda o un freno de política bloquean repeticiones automáticas. Ante certeza de no aceptación se reevalúan todas las condiciones para cada alternativa.

## Pantallas

**Alcance visual del 20/12 · [AV-11C](#aceptación-de-contrato) · F5–F6.** 56–57. Mostrar preferencias por finalidad, abrir la copia personal del aviso puntual y pedir acuse solo cuando corresponda. Descartar la banda conserva el formulario en edición. No marca la campana como leída ni genera acuse. [Criterio de Diseño](../../diseno/general.md#variantes-compartidas).

**[NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado).** `variantes` con `NA-Forms`, `NA-Sesion`. Cada ID incluye su par `M-` en las cuatro marcas del inventario. Verificar el retorno sin descartar el formulario.

**Presentación de base.** [V3E](../../diseno/n10-n12.md) aprobada el 17/12/2026 para 52–57 en Genérico, Nexobyte, Tower Travel y Del Sud. Pasos 5–10 de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/recorridos/v3e-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/recorridos/v3e-telefono.json). Usar `V3E-Catalogo`, `V3E-Canales`, `V3E-SMS`, `V3E-Dispositivos`, `V3E-Preferencias`, `V3E-Aviso` y sus pares con prefijo `M-` en el [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/estudio/V3E-Notificaciones/canvas.json). Las parejas originales conservan la trazabilidad funcional. El caso 135 detiene las alternativas ante un resultado incierto. Los casos 211 y 212 distinguen descarte de acuse.

[Seguimiento de Diseño](../../diseno/general.md). [Versión aprobada del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/estudio/NT-Bandeja/canvas.json) (front `6cbe1dc2`). Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/recorridos/avisos-n11-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/recorridos/avisos-n11-telefono.json).

**Aprobación de producto del 16/12/2026.** Pantallas 52–57 en Genérico, Nexobyte, Tower Travel y Del Sud. Escritorio de 1440 × 900 y teléfono de 390 × 844. Incluye la vista principal y los casos alternativos del recorrido vinculado en cada tamaño. Quedan fuera las copias, otras marcas y revisiones posteriores. La implementación y las pruebas de aplicación siguen pendientes.

Pares aprobados en orden de recorrido · `Plat-NT-Canales` / `M-Plat-NT-Canales` · `NT-Canales` / `M-NT-Canales` · `NT-Canal` / `M-NT-Canal` · `NT-Dispositivos` / `M-NT-Dispositivos` · `NT-Preferencia-Canal` / `M-NT-Preferencia-Canal` · `NT-Aviso-Interno` / `M-NT-Aviso-Interno`.

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `Plat-NT-Canales` | Plataforma → Catálogo. Habilitar adaptadores por finalidad, proveedor y entorno. Ver evidencia de certificación, capacidades, máximos y costo. Desactivar por incidente con motivo y alcance. | En teléfono separar instalado de certificado. Una familia sin receptor probado conserva estado pendiente. No habilitar por herencia accidental. |
| `NT-Canales` | Organización → Canales. Listar solo familias disponibles, remitente, alcance, salud, último ensayo y consumo. Elegir proveedor principal y alternativo certificado. | En móvil mostrar advertencias de costo y verificación. Suspender uno conserva bajas y no cambia automáticamente la autorización del segundo. |
| `NT-Canal` | Elegir adaptador y conexión protegida. Configurar contenido permitido, espacio de chat o destino verificado, recibos, prueba de control y prioridades. Separar alternativa de proveedor de alternativa de canal. | En teléfono mostrar el orden final y su costo. Resultado incierto bloquea ambas alternativas. Un destino inválido no dispara una llamada de prueba libre. |
| `NT-Dispositivos` | Desde el acceso activo solicitar permiso contextual y registrar instalación web o móvil. Ver última actividad, retirar vínculo y explicar permiso del sistema operativo. | En teléfono probar bloqueo y reapertura. Al cerrar sesión se desvincula. Con permiso denegado ofrecer ayuda y conservar la bandeja. La siguiente cuenta no ve datos de la anterior. |
| `NT-Preferencia-Canal` | Preferencias → Canales por emisor y finalidad. Habilitar dentro de lo permitido y ordenar alternativas. Mostrar costos y motivos de opciones deshabilitadas. | En móvil reordenar con botones accesibles. Un retiro impide usar ese canal como alternativa. Al cambiar de acceso recargar desde cero. |
| `NT-Aviso-Interno` | Banda contextual en la aplicación, título breve, acción accesible, vigencia y opción de descartar. Para acuse obligatorio mantener referencia en bandeja hasta decidir. | En móvil no tapar navegación ni formulario. No robar foco. Descartar la banda no equivale a acusar recibo. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `Plat-NT-Canales` | `/plataforma/comunicaciones/canales` | `F1` · `ChannelCatalogPage.tsx` |
| `NT-Canales` | `/automatizaciones/canales` | `F2` · `ChannelBindingsPage.tsx` |
| `NT-Canal` | `/automatizaciones/canales/{id}` | `F3` · `ChannelBindingEditorPage.tsx` |
| `NT-Dispositivos` | `/avisos/dispositivos` | `F4` · `NoticeDevices.tsx` |
| `NT-Preferencia-Canal` | `/avisos/canales` | `F5` · `ChannelChoices.tsx` |
| `NT-Aviso-Interno` | Banda en el acceso activo | `F6` · `InAppBanner.tsx` |

Para crear desde una ficha con ID, el alta se abre desde su listado o editor y recibe la referencia al confirmar. En ningún caso se obtiene el acceso de la URL. Validar enlaces de retorno registrados. Si se pierde el permiso, salir sin conservar la carga en caché de otro perfil.

## Contrato

Cada fila define una operación. Leer acceso, tipos, cuota, 201, 202, concurrencia y control de integración con el [contrato común](../../contratos.md). Los campos seguidos de ? son opcionales. En una lectura, la tercera columna enumera filtros. En una escritura enumera el cuerpo. El permiso efectivo incluye siempre el del origen.

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/platform/notifications/channels` | P · `platform.notifications.read` | `page` | 200 clave, familia, perfil, entorno y certificación | `GET` |
| `PUT /api/platform/notifications/channels/{key}` | P · `platform.notifications.manage` | `enabled, limits, capabilities, reason, version` | 200 versión | `P` |
| `GET /api/organization/automations/channel-bindings` | B+ · `automations.channels.manage` | `kind?, page` | 200 conexiones por canal | `GET` |
| `GET /api/organization/automations/channel-bindings/{id}` | B+ · `automations.channels.manage` | — | 200 Binding,version | `GET` |
| `POST /api/organization/automations/channel-bindings` | B+ · `automations.channels.manage` | `kind, senderRef, profileRef, scopeRef` | 201 borrador | `W channels.create@1` |
| `PUT /api/organization/automations/channel-bindings/{id}` | B+ · `automations.channels.manage` | `senderRef, profileRef, scopeRef, version` | 200 versión | `W channels.edit@1` |
| `DELETE /api/organization/automations/channel-bindings/{id}` | B+ · `automations.channels.manage` | `version` | 204 borrador | `W channels.remove@1` |
| `POST /api/organization/automations/channel-bindings/{id}/verify` | B+ · `automations.channels.manage` | `revision, testEndpointRef` | 202 operationId | `H` |
| `POST /api/organization/automations/channel-bindings/{id}/test` | B+ · `automations.channels.manage` | `revision, testEndpointRef` | 202 operationId | `H` |
| `POST /api/organization/automations/channel-bindings/{id}/activate` | B+ · `automations.channels.manage` | `approvalRef, version, reason` | 200 versión | `H` |
| `POST /api/organization/automations/channel-bindings/{id}/disable` | B+ · `automations.channels.manage` | `approvalRef, version, reason` | 200 versión | `H` |
| `PUT /api/organization/automations/rules/{id}/alternatives` | B+ · `automations.manage` | `providerOrder, channelOrder, version` | 200 versión borrador | `H` |
| `GET /api/me/notifications/devices` | C · `propio` | `page` | 200 instalaciones propias | `GET` |
| `GET /api/me/notifications/devices/{id}` | C · `propio` | — | 200 kind, estado, lastSeenUtc y version | `GET` |
| `GET /api/organization/me/notifications/devices` | B · `propio` | `page` | 200 instalaciones propias | `GET` |
| `GET /api/organization/me/notifications/devices/{id}` | B · `propio` | — | 200 kind, estado, lastSeenUtc y version | `GET` |
| `POST /api/me/notifications/devices` | C · `propio` | `installationProof, kind, subscription` | 201 instalación | `H` |
| `POST /api/organization/me/notifications/devices` | B · `propio` | `installationProof, kind, subscription` | 201 instalación | `H` |
| `DELETE /api/me/notifications/devices/{id}` | C · `propio` | `version` | 204 | `H` |
| `DELETE /api/organization/me/notifications/devices/{id}` | B · `propio` | `version` | 204 | `H` |
| `GET /api/me/notifications/channel-preferences` | C · `propio` | `issuerRef, purpose` | 200 choices,version | `GET` |
| `GET /api/organization/me/notifications/channel-preferences` | B · `propio` | `issuerRef, purpose` | 200 choices,version | `GET` |
| `PUT /api/me/notifications/channel-preferences` | C · `propio` | `issuerRef, purpose, choices, version` | 200 versión | `H` |
| `PUT /api/organization/me/notifications/channel-preferences` | B · `propio` | `issuerRef, purpose, choices, version` | 200 versión | `H` |
| `POST /api/me/notifications/banners/{id}/dismiss` | C · `propio` | `occurrenceRef` | 204 | `H` |
| `POST /api/organization/me/notifications/banners/{id}/dismiss` | B · `propio` | `occurrenceRef` | 204 | `H` |
| `POST /api/webhooks/notifications/channels/{profileRef}` | W · `proveedor` | `providerEventRef, kind, effectRef, occurredAtUtc` | 202 recepción | `T` |
| `GET /api/organization/automations/channel-bindings/{id}/operations/{operationId}` | B+ · `automations.channels.manage` | — | 200 estado y motivo | `GET` |

### Errores propios

- `Notifications.Channel.Unsupported` · 422 sin capacidad
- `Notifications.Channel.NotVerified` · 409 por prueba vencida
- `Notifications.Channel.Uncertified` · 409 sin receptor
- `Notifications.Device.Revoked` · 409 instalación retirada
- `Notifications.Routing.InvalidAlternative` · 422 ante ciclo.

**Binding y Device.** El vínculo informa id, kind, perfil, remitente, alcance, capacidades disponibles, estado de prueba, última verificación y version. El dispositivo devuelve ID opaco, tipo, estado y última actividad sin eco del token. El orden de alternativas forma parte de la revisión aprobada. Los cambios de prioridad no afectan una orden que ya fue aceptada.

## Datos

Diccionario del [contrato común](../../contratos.md). Cada fila nueva incorpora los campos comunes de su clase y los campos particulares indicados. Las referencias entre destinos son escalares y carecen de FK física.

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| G | `PlatformChannelPolicies` | `Kind:k, ProfileRef:g, Environment:k, Capabilities:j, CertifiedAtUtc:t?, Limits:j, Enabled:b` | Única familia, perfil y entorno |
| T | `AutomationChannelBindings` | `Kind:k, SenderRef:g, ProfileRef:g, ScopeRef:g, State:k, VerifiedAtUtc:t?` | Índice por ámbito y canal. Sin secretos |
| T | `AutomationRoutingPolicies` | `RuleId:g, Revision:i, ProviderOrder:j, ChannelOrder:j` | Una por revisión. Orden finito sin repetir candidatos |
| P | `PersonalNoticeDevices` | `OwnerId:g, Kind:k, InstallationDigest:h, SubscriptionRef:g, LastSeenUtc:t, RevokedAtUtc:t?` | Titular y huella. Purgar al desvincular |
| T | `MemberNoticeDevices` | `MembershipPeriodId:g, Kind:k, InstallationDigest:h, SubscriptionRef:g, LastSeenUtc:t, RevokedAtUtc:t?` | Período y huella. Revocar al terminar la relación |
| T | `ChannelDeliveryReceipts` | `ProfileRef:g, EventRef:h, EffectKey:h, Kind:k, ReceivedAtUtc:t` | Única perfil y evento. Conservar incertidumbre pendiente |
| T | `AutomationChannelCosts` | `EffectKey:h, ProfileRef:g, PeriodStartUtc:t, Units:i, Amount:m, State:k` | Reserva única por candidato, efecto y período |
| P | `PersonalChannelChoices` | `OwnerId:g, IssuerRef:g, Purpose:k, Choices:j` | Única cuenta, emisor y tema |
| T | `MemberChannelChoices` | `MembershipPeriodId:g, IssuerRef:g, Purpose:k, Choices:j` | Única por período, emisor y tema |

**Despliegue y reversión.** Registrar todos los adaptadores desactivados. Certificar cada familia con su entorno, capacidades, costo y recuperación. Habilitar organización de control por perfil. Al retirar, detener admisiones y procesar recibos y bajas de lo ya aceptado.

**Carga y aislamiento.** Separar consumidores por perfil de espera y duración, cuotas por proveedor y organización. Reservar costo por efecto, sin pools propios por canal ni envíos en peticiones de UI.

## Pasos

1. Plataforma habilita familias y proveedores, costos, cuota y tipos de contenido. La organización configura su remitente o conexión verificados y elige canales admitidos. El usuario confirma cada dispositivo y destino. Ninguna preferencia de un navegador se hereda al cambiar de cuenta.

2. Entregas independientes por adaptador. Aviso interno con vigencia, prioridad, accesibilidad y acuse. Web push con permiso explícito por dispositivo y contenido mínimo en bloqueo. Push móvil mediante aplicación registrada y token rotado. SMS con número verificado, baja, segmentos y costo previsto. Webhook con endpoint verificado, firma, versión y recibo sin PII. Chat de equipo con espacio y canal previamente aprobados, minimización y revocación al perder el vínculo. No usar un conector externo de lectura como transporte de salida.

3. La secuencia respeta preferencia, finalidad, urgencia y disponibilidad. Si un canal no es elegible, considerar solo alternativas autorizadas antes del envío. Ante rechazo confirmado anterior a la aceptación, permitir la siguiente opción de la revisión aprobada. Una aceptación o incertidumbre detiene esa cadena. Una demora de acuse puede originar un escalamiento distinto y explícito.

4. Certificar por separado interno, web, móvil, SMS, webhook y chat. La falta de receptor o proveedor deja el adaptador deshabilitado y su certificación pendiente. Las demás familias conservan su propio estado.

### Orden de implementación

El [plan de N11](plan.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `Domain/Automations/DeliveryRoute.cs` y termina la parte específica en `Application/Modules/Automations/Services/ChannelReceiptService.cs`. El front trabaja sobre el contrato aprobado y sus datos de prueba, con los estados de la tabla de pantallas. El registro y la verificación de cada escena figuran en [Front](plan.md#front).

## Acciones del asistente

NT-Canal permite preparar una selección de referencias preexistentes. org_automation_channel_health y dimensión adaptador en automation_deliveries. Sin activación, secretos, dispositivos o destinos arbitrarios en herramientas. Las preferencias sensibles y el orden de alternativas se revisan en pantalla.

El código de la última columna enlaza cada guardado con su propio contrato. `A` permite propuesta de la aplicación. `W` suma writer sólo para el recurso y el estado autorizados. `H` reserva la acción a una persona, `P` a Plataforma, `L` indica consulta sin efectos y `T` un borde técnico. Los GET no se publican automáticamente como herramientas. Aplicar la [matriz de exposición](../../contratos.md#asistente-reportes-y-mcp).

## Aceptación de contrato

### AV-11A · Emisor, entorno y dispositivos

La clave opaca del perfil identifica familia, perfil y entorno definidos por Plataforma. Una habilitación requiere certificación en ese entorno. Las preferencias distinguen emisor y tema dentro del período. Location de cada instalación apunta a su detalle bajo el mismo acceso. Revalidar titular o período, purgar vínculo al vencer y revocar al cambiar acceso. Nunca devolver suscripción ni clave.

**Prueba.** Configurar el mismo tema para dos emisores. Intentar usar certificación de ensayo en producción. Registrar dispositivos en Personal y Organización, intercambiar sus enlaces y cambiar de cuenta antes de recibir un push.

**Resultado exigido.** Las preferencias no se pisan. Producción sigue bloqueada. El dueño recibe metadatos mínimos y el acceso cruzado devuelve 404. Tras revocar se impide el uso y la apertura anterior. Una señal ya emitida carece de detalle privado.

### AV-11B · Certificación de cada canal

Probar independientemente push web, push móvil, SMS, aviso en la aplicación, webhook y chat. Separar orden de proveedor y cambio de canal autorizados. Antes de cada candidato revalidar habilitación, destinatario, autorización, costo y señal requerida. La reserva de costo distingue efecto, candidato y período. Bloquear al aceptar, dudar o incumplir una política.

**Prueba.** En la 54 rechazar inequívocamente el primer intento y perder la respuesta del segundo. Repetir ante aumento de segmentos SMS, baja de chat, instalación revocada y recibo repetido.

**Resultado exigido.** La duda bloquea cualquier candidato posterior. La suspensión por política tampoco habilita alternativas. Solo un cargo por aceptación. Una familia sin prueba real permanece sin certificar, independientemente de las demás.

### AV-11C · Avisos en sesión

Extender D6 a avisos en sesión. Revalidar canal, finalidad, acceso y período por dispositivo. Distinguir descarte de banda, lectura de campana y acuse solicitado.

**Prueba y resultado exigido.** Abrir dos sesiones, descartar una banda y revocar el permiso. Comprobar que no se dio acuse, el mensaje no reaparece en la cuenta siguiente y no se ofrece otro canal sin autorización.

**Comprobación visual.** Cerrar la banda, volver desde 01, acusar y repetir en otro dispositivo. Comprobar un único comprobante propio, sin datos del resto del público. Una obligación protegida permanece fuera de silencios opcionales.

## Qué verificar al arrancar

N4 políticas, N6 supresión, N7 transporte por puerto y N8 secuencias. N10 aporta hechos opcionales y no condiciona la instalación de canales. Identificar para cada adaptador proveedor, costo, propietario, receptor, entorno de prueba y permiso de uso real.

## Decisiones tomadas

Seis familias adicionales certificables por separado. Configuración y salida diferenciadas por proveedor, canal, finalidad y contexto.

Trazabilidad de los criterios en la [matriz de correcciones](../../trazabilidad.md). NOT-005, NOT-006, NOT-026, NOT-034, NOT-036, NOT-041, NOT-042, NOT-044, NOT-053.

## Fuera de esta etapa

Acceso automático a contactos de un dispositivo y habilitar adaptadores por el solo hecho de estar instalados.

## Cómo se cierra

Probar seis adaptadores con dobles y su contrato de rechazo, duplicado, demora, aceptación e incertidumbre. Cambiar usuario del navegador, revocar dispositivo y retirar chat. Probar costo de SMS, webhook repetido, acuse en otra copia y alternativa excluida por consentimiento.

| Dado | Cuando | Entonces |
|---|---|---|
| Push en navegador compartido | Salir y autenticar otra cuenta antes de recibir | Aviso genérico sin contenido y vínculo anterior inservible |
| SMS requiere más segmentos | Superar presupuesto antes del envío | No hay llamada ni salto de canal fuera de política |
| Primer proveedor rechaza sin aceptar | Segundo proveedor devuelve duda | La cadena se detiene antes del próximo canal |
| Webhook repetido y baja del espacio de chat | Recibir señal tardía | Un recibo y ninguna nueva entrega a espacio revocado |

## Requisitos previos

K0 confirma el inventario de fuentes, destino y módulos. Diseño coteja las escenas con la versión aprobada. K1 publica el contrato y sus ejemplos. En [verificación](../../verificacion.md) se distingue lo que requiere proveedor o dispositivo real.

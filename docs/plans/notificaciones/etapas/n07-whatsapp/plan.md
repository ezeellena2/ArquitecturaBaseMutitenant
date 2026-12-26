# N7 · WhatsApp y conversaciones

**Estado:** pendiente · escrito el 16/12/2026. Se rehace contra el código cuando le toque · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [N7 · WhatsApp y conversaciones](spec.md)

**Resultado exigido.** Canal de organización certificado y conversaciones enlazadas desde reglas o campañas sin motor de envío paralelo.

## Contrato

### K0 · Lo que dejaron las etapas anteriores

Contrastar la spec con `main` y con lo que espera de verdad. Lo que cambió va a «Cambios al contrato».

### K1 · Espera K0

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessWhatsAppDeliveryController.cs` | 6 · `automations.read`, `automations.manage`, `automations.campaigns.manage`, `automations.channels.manage` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |

Formar `WhatsAppDeliveryContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. **El historial permanece y no se repite la difusión.**

#### Contrato y casos dirigidos

B2 y B3 correlacionan con la difusión existente. B6 verifica emisor y efecto. F2 y F3 contrastan la pérdida de plantilla y la revocación del vínculo antes de navegar. Probar con dobles y dejar separada la certificación del número real.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-07A · Un solo envío de WhatsApp](spec.md#aceptación-de-contrato) | B1–B7, F1–F3 |
| [AV-07B · Un solo transporte](spec.md#aceptación-de-contrato) | B2–B6, B8, F1–F3 |

### Límites físicos de esta entrega

El puerto vive en Application/Interfaces/Integrations/Notifications. WhatsApp implementa el envío, conserva el vínculo de conversación y la fuente de baja. Automations solo guarda configuración, referencia y estado de su propia ejecución.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| B1 | K1 | `Domain/WhatsApp/WhatsAppCustomer.cs` · Acordar proyección y precedencia de bajas. Registrar posición y referencia al destino, conservar historial previo | `Domain/Authorization/Role.cs` · `WhatsAppDeliveryWhatsAppCustomerTests.cs` → Baja más reciente gana aun con sincronización inversa |
| B2 | B1 | `Application/Interfaces/Integrations/Notifications/IConversationDelivery.cs` · Separar consulta de opciones, solicitud de envío y lectura de resultado en puertos neutrales | `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs` · `WhatsAppDeliveryIConversationDeliveryTests.cs` → Retirar cualquiera de los dos módulos no rompe la composición |
| B3 | B2 | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · Consumir referencia aprobada y correlacionar difusión con efecto. Mantener el editor simple y su autorización | `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs` · `WhatsAppDeliveryWhatsAppBroadcastServiceTests.cs` → Una difusión visible en dos páginas conserva una entrega |
| B4 | B3 | `Application/Modules/Automations/Services/WhatsAppBindingService.cs` · Validar referencias autorizadas para regla o campaña, idioma y coincidencia de parámetros por revisión | `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs` · `WhatsAppDeliveryWhatsAppBindingServiceTests.cs` → Un writer de regla no edita una campaña por cambiar el ID |
| B5 | B4 | `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs` · Resolver política de espera y origen de atención sin duplicar avisos de equipo. Cortar por episodio | `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs` · `WhatsAppDeliveryWhatsAppWaitingNoticeServiceTests.cs` → Cambiar política con mensajes pendientes no envía dos veces |
| B6 | B5 | `Infrastructure/Modules/WhatsApp/Persistence/WhatsAppEffectLinkConfiguration.cs` · Vincular efecto y mensaje existente, recibo tardío, derivación y supresión de canal. Reusar webhook de WhatsApp | `Infrastructure/Persistence/Readers/RoleReader.cs` · `WhatsAppDeliveryWhatsAppEffectLinkConfigurationTests.cs` → Múltiples recibos conservan orden y resultado incierto para revisar |
| B7 | B6 | `Infrastructure/Modules/Automations/Persistence/Configurations/WhatsAppDeliveryConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `WhatsAppDeliveryMigrationTests.cs` → El historial permanece y no se repite la difusión |
| B8 | B7 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/WhatsAppDeliveryIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `WhatsAppDeliveryIsolationTests.cs` → Ningún cambio de canal ni entrega de conversación |
| B9 | B8 | `Application/Modules/Automations/Services/WhatsAppDeliveryReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `WhatsAppDeliveryCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

## Front

Referencia real para estructura y estados en `src/modules/whatsapp/templates/pages/TemplatesPage.tsx`.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| F1 | K1 | `NT-WhatsApp` · `V3D-WhatsApp` → `src/modules/automations/pages/WhatsAppDeliveryPage.tsx` | `WhatsAppDeliveryPage.test.tsx` · En móvil destacar el número elegido. Plantilla retirada, ventana cerrada o cuenta ajena bloquean la salida. No ofrecer números de Plataforma. |
| F2 | F1 | `NT-Canal-Estado` · `V3D-Estado` → `src/modules/automations/pages/WhatsAppAvailabilityPage.tsx` | `WhatsAppAvailabilityPage.test.tsx` · En móvil separar disponibilidad de resultado. Ante desconexión mostrar última comprobación y suspender nuevas admisiones sin enviar de nuevo. |
| F3 | F2 | `NT-Conversacion` · `V3D-Conversacion` → `src/modules/whatsapp/components/NoticeConversation.tsx` | `NoticeConversation.test.tsx` · En móvil volver a la conversación y conservar posición. Perder el permiso elimina el vínculo. Con solo WhatsApp contratado subsiste la difusión simple. |

## IA, reportes y MCP de la etapa

- `rulewhatsapp.edit@1` → `PUT /api/organization/automations/rules/{id}/whatsapp`
- `campaignwhatsapp.edit@1` → `PUT /api/organization/automations/campaigns/{id}/whatsapp`

Usar `Application/Modules/Automations/Services/WhatsAppDeliveryActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`.

## Verificación de la etapa n7-whatsapp

En AV-07A contrastar la bandeja con los [pares aprobados T22R-Plantilla y T22R-Pendientes](../../../traspasos/22/spec.md#diseño-aprobado-del-traspaso-22) de WhatsApp. Dentro de B1–B7 y F1–F3, probar en la misma bandeja una campaña en curso, una revisión manual de KAN-825 y un formulario fuera de ventana. Al retirar la plantilla entre vista previa y confirmación, no hay envío alternativo. La campaña no resuelve la entrada ni cambia la ventana. Verificar un único efecto al reentregar y conservar el emisor de Soporte.

Cruzar AV-07A, AV-07B con los resultados de los dos carriles y el [criterio común de aceptación](../../plan.md#cómo-se-trabaja).

Comparar Difusiones, campaña y conversación sobre un número propio. Cambiar la ventana entre selección y salida. Simular permiso perdido antes de abrir el chat. Certificación real solo con autorización y caso de prueba propio.

`scripts/galeria-etapa-n7.mjs` contrasta `NT-WhatsApp`, `NT-Canal-Estado`, `NT-Conversacion` y variantes móviles como antecedentes. La referencia visual definitiva es `V3D-WhatsApp`, `V3D-Estado`, `V3D-Conversacion` con sus pares `M-` en las cuatro marcas.

## Relación con otras etapas

- **Espera de verdad:** los trabajos 11 y 12, que tocan los mismos envíos, y [N2](../n02-escalamientos/plan.md) B. Las campañas, [N6](../n06-clientes/plan.md). Mandar de verdad, plantillas aprobadas por Meta. Medir el consumo hace falta para habilitar, no para programar.
- **Deja:** Canal de organización certificado y conversaciones enlazadas desde reglas o campañas sin motor de envío paralelo.

## Cambios al contrato

Vacía.

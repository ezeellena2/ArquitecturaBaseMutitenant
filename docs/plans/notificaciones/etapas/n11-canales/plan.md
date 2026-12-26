# N11 · Push, SMS, avisos internos, webhooks y chat

**Estado:** pendiente · escrito el 16/12/2026. Se rehace contra el código cuando le toque · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [N11 · Push, SMS, avisos internos, webhooks y chat](spec.md)

**Resultado exigido.** Seis familias adicionales certificables por separado. Configuración y salida diferenciadas por proveedor, canal, finalidad y contexto.

## Contrato

### K0 · Lo que dejaron las etapas anteriores

Contrastar la spec con `main` y con lo que espera de verdad. Lo que cambió va a «Cambios al contrato».

### K1 · Espera K0

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Controllers/Platform/PlatformChannelController.cs` | 2 · `platform.notifications.read`, `platform.notifications.manage` | Operador individual, evidencia y motivo donde corresponda. Sin entrar a una organización desde la transacción. |
| `Api/Modules/Automations/Controllers/BusinessChannelController.cs` | 11 · `automations.channels.manage`, `automations.manage` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Controllers/Account/PersonalChannelController.cs` | 7 · `propio` | Un usuario con dos accesos conserva el estado personal. |
| `Api/Controllers/Account/BusinessSelfChannelController.cs` | 7 · `propio` | Miembro activo sin rol de administración y credencial sin persona. |
| `Api/Controllers/Notifications/CallbackChannelController.cs` | 1 · `proveedor` | Validar emisor y duplicación antes de crear efectos. Dar acuse sin revelar información interna. |

Formar `ChannelContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. **Aviso genérico sin contenido y vínculo anterior inservible.**

#### Contrato y casos dirigidos

B2 fija entorno y clave, B4 resuelve detalle por acceso y revoca la instalación. B12 incorpora emisor y período de costo. F4 prueba ambos Location y F5 el aislamiento por emisor. Probar cada adaptador con su evidencia y corte independientes.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-11A · Emisor, entorno y dispositivos](spec.md#aceptación-de-contrato) | B2–B4, B12–B13, F1, F4–F5 |
| [AV-11B · Certificación de cada canal](spec.md#aceptación-de-contrato) | B1, B3, B5–B11, F2–F3, F6 |
| [AV-11C · Avisos en sesión](spec.md#aceptación-de-contrato) | B3–B5, B11, F5–F6 |

### Límites físicos de esta entrega

Las instalaciones y la baja residen en el núcleo. La selección de un proveedor vive en la organización. Plataforma controla habilitación y perfil. Separar la declaración de capacidades del adaptador. El front del dispositivo usa el cliente autorizado de la app, sin llamadas HTTP libres desde los componentes.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| B1 | K1 | `Domain/Automations/DeliveryRoute.cs` · Modelar orden entre proveedores y canales y estado terminal de cada candidato. Impedir ciclos | `Domain/Authorization/Role.cs` · `ChannelDeliveryRouteTests.cs` → Un resultado incierto bloquea toda alternativa |
| B2 | B1 | `Application/Services/Platform/ChannelCatalogService.cs` · Separar instalado, habilitado y certificado. Validar capacidades, costos, pruebas y motivo de cambio | `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs` · `ChannelCatalogServiceTests.cs` → Desactivar un canal no retira la gestión de bajas |
| B3 | B2 | `Application/Modules/Automations/Services/ChannelBindingService.cs` · Verificar ámbito, remitente, conexión y capacidad para cada candidato. Revalidar autorización al activar | `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs` · `ChannelBindingServiceTests.cs` → Un borrador MCP no produce llamada ni configura una dirección nueva |
| B4 | B3 | `Application/Services/Notifications/NoticeDeviceService.cs` · Separar instalación, acceso y titular. Rotar referencia y desvincular al salir y cambiar acceso | `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs` · `ChannelNoticeDeviceServiceTests.cs` → Cambio de cuenta y token vencido revocan vínculo previo |
| B5 | B4 | `Application/Modules/Automations/Services/InAppDeliveryService.cs` · Registrar aviso interno con vigencia mediante bandeja y señal autorizada. Separar descarte y acuse | `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs` · `ChannelInAppDeliveryServiceTests.cs` → Dos pestañas comparten un aviso y el descarte no acusa |
| B6 | B5 | `Infrastructure/Modules/Automations/WebPushAdapter.cs` · Enviar señal mínima sin datos privados. Reautorizar la lectura en el cliente abierto | `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs` · `ChannelWebPushAdapterTests.cs` → Worker sin sesión no descarga datos ni contiene token de acceso |
| B7 | B6 | `Infrastructure/Modules/Automations/MobilePushAdapter.cs` · Vincular aplicación receptora registrada, token de instalación y revocación con respuesta del proveedor | `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs` · `ChannelMobilePushAdapterTests.cs` → Bloqueo de pantalla y rotación en teléfono real antes de certificar |
| B8 | B7 | `Infrastructure/Modules/Automations/SmsAdapter.cs` · Calcular segmentos y costo previo por remitente admitido, procesar respuesta de retiro | `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs` · `ChannelSmsAdapterTests.cs` → Cambio de codificación y retiro invalidan una reserva obsoleta |
| B9 | B8 | `Infrastructure/Modules/Automations/WebhookAdapter.cs` · Usar destino registrado, versión de esquema, firma y recibo correlacionable. Evitar datos personales libres | `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs` · `ChannelWebhookAdapterTests.cs` → Repetición y caducidad no duplican efectos |
| B10 | B9 | `Infrastructure/Modules/Automations/ChatAdapter.cs` · Resolver espacio autorizado y contenido permitido. Retirar acceso al perder vínculo | `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs` · `ChannelChatAdapterTests.cs` → Canal de equipo cambiado exige nueva aprobación |
| B11 | B10 | `Application/Modules/Automations/Services/ChannelReceiptService.cs` · En K1 resolver la referencia pública mediante un índice global de enrutamiento de H01 antes de leer tablas por organización. Verificar firma, destino, generación y pertenencia antes de procesar. Ignorar el ámbito declarado por el cuerpo. Probar dos organizaciones, referencia revocada y traslado sin procesar en el destino anterior.  Normalizar señales disponibles sin inventar lectura y conciliar costo por intento | `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs` · `ChannelReceiptServiceTests.cs` → Recibo externo tardío no retrocede ni contabiliza dos veces |
| B12 | B11 | `Infrastructure/Modules/Automations/Persistence/Configurations/ChannelConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `ChannelMigrationTests.cs` → Aviso genérico sin contenido y vínculo anterior inservible |
| B13 | B12 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/ChannelIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `ChannelIsolationTests.cs` → Un recibo y ninguna nueva entrega a espacio revocado |
| B14 | B13 | `Application/Modules/Automations/Services/ChannelReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `ChannelCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

## Front

Referencia real para estructura y estados en `src/modules/whatsapp/templates/pages/TemplatesPage.tsx`.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| F1 | K1 | `Plat-NT-Canales` · `V3E-Catalogo` → `src/areas/platform/notifications/pages/ChannelCatalogPage.tsx` | `ChannelCatalogPage.test.tsx` · En teléfono separar instalado de certificado. Una familia sin receptor probado conserva estado pendiente. No habilitar por herencia accidental. |
| F2 | F1 | `NT-Canales` · `V3E-Canales` → `src/modules/automations/pages/ChannelBindingsPage.tsx` | `ChannelBindingsPage.test.tsx` · En móvil mostrar advertencias de costo y verificación. Suspender uno conserva bajas y no cambia automáticamente la autorización del segundo. |
| F3 | F2 | `NT-Canal` · `V3E-SMS` → `src/modules/automations/pages/ChannelBindingEditorPage.tsx` | `ChannelBindingEditorPage.test.tsx` · En teléfono mostrar el orden final y su costo. Resultado incierto bloquea ambas alternativas. Un destino inválido no dispara una llamada de prueba libre. |
| F4 | F3 | `NT-Dispositivos` · `V3E-Dispositivos` → `src/shared/notifications/components/NoticeDevices.tsx` | `NoticeDevices.test.tsx` · En teléfono probar bloqueo y reapertura. Al cerrar sesión se desvincula. Con permiso denegado ofrecer ayuda y conservar la bandeja. La siguiente cuenta no ve datos de la anterior. |
| F5 | F4 | `NT-Preferencia-Canal` · `V3E-Preferencias` → `src/shared/notifications/components/ChannelChoices.tsx` | `ChannelChoices.test.tsx` · En móvil reordenar con botones accesibles. Un retiro impide usar ese canal como alternativa. Al cambiar de acceso recargar desde cero. |
| F6 | F5 | `NT-Aviso-Interno` · `V3E-Aviso` → `src/shared/notifications/components/InAppBanner.tsx` | `InAppBanner.test.tsx` · En móvil no tapar navegación ni formulario. No robar foco. Descartar la banda no equivale a acusar recibo. |

## IA, reportes y MCP de la etapa

- `channels.create@1` → `POST /api/organization/automations/channel-bindings`
- `channels.edit@1` → `PUT /api/organization/automations/channel-bindings/{id}`
- `channels.remove@1` → `DELETE /api/organization/automations/channel-bindings/{id}`

Usar `Application/Modules/Automations/Services/ChannelActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`.

## Verificación de la etapa n11-canales

Para cada adaptador probar rechazo, respuesta dudosa, aceptación, recibo tardío, baja y pérdida de configuración. En web y móvil usar dos cuentas en el mismo dispositivo. Marcar expresamente toda certificación pendiente.

`scripts/galeria-etapa-n11.mjs` contrasta `Plat-NT-Canales`, `NT-Canales`, `NT-Canal`, `NT-Dispositivos`, `NT-Preferencia-Canal`, `NT-Aviso-Interno` y variantes móviles como antecedentes. La referencia visual definitiva es `V3E-Catalogo`, `V3E-Canales`, `V3E-SMS`, `V3E-Dispositivos`, `V3E-Preferencias`, `V3E-Aviso` con sus pares `M-` en las cuatro marcas.

## Relación con otras etapas

- **Espera de verdad:** [N3](../n03-correo/plan.md) y [N4](../n04-politicas/plan.md), para el navegador y la app. SMS, teléfono y chat esperan proveedor, cuenta y costo. El orden entre canales, [N8](../n08-secuencias/plan.md).
- **Deja:** Seis familias adicionales certificables por separado. Configuración y salida diferenciadas por proveedor, canal, finalidad y contexto.

## Cambios al contrato

Vacía.

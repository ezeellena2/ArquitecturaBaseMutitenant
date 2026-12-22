# N11 · Push, SMS, avisos internos, webhooks y chat

_Fecha de origen · 2026-12-15_

**Estado:** pendiente · [V3E aprobada · 52–57](../../diseno/n10-n12.md) · [Programa](../../plan-maestro.md) · [Criterios de corrección](../../trazabilidad.md)

**Spec:** [Spec de n11 canales](spec.md)

**Resultado exigido.** Seis familias adicionales certificables por separado. Configuración y salida diferenciadas por proveedor, canal, finalidad y contexto.

**Escenario de entrega.** Una organización habilita canales por finalidad y el destinatario elige entre opciones autorizadas. Aviso genérico sin contenido y vínculo anterior inservible.

## Forma de trabajo

[Conductor](../../../../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs`
- `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs`
- `Application/Services/Messaging/MessageQuotaGuard.cs`
- `tests/ArquitecturaBaseMultitenant.ArchitectureTests/QueueDurationMixTests.cs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

N4 políticas, N6 supresión, N7 transporte por puerto y N8 secuencias. N10 aporta hechos opcionales y no condiciona la instalación de canales. Identificar para cada adaptador proveedor, costo, propietario, receptor, entorno de prueba y permiso de uso real.

- Contrastar el caso «Una organización habilita canales por finalidad y el destinatario elige entre opciones autorizadas.» con las fuentes, los [datos y la conducta](spec.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Cotejar con el [pedido de Diseño](../../diseno/general.md) los 6 elementos de esta tanda y sus pares en teléfono. Comprobar el tablero aprobado, estado alternativo y regreso desde cada enlace. Solo se programa la pantalla aprobada.
- **Riesgo a resolver.** Separar el segundo proveedor del mismo canal del salto entre canales. Una aceptación, una duda o un freno de política bloquean repeticiones automáticas. Ante certeza de no aceptación se reevalúan todas las condiciones para cada alternativa.

### K1 · Espera K0 (R) · pendiente

Publicar las **28 operaciones** del [contrato de la spec](spec.md#contrato). La [base común](../../contratos.md) fija tipos, cuotas, privacidad, headers y errores. La siguiente tabla separa las familias de controllers. Dividir cada familia por recurso cuando cambie el permiso o la capacidad.

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Controllers/Platform/PlatformChannelController.cs` | 2 · `platform.notifications.read`, `platform.notifications.manage` | Operador individual, evidencia y motivo donde corresponda. Sin entrar a una organización desde la transacción. |
| `Api/Modules/Automations/Controllers/BusinessChannelController.cs` | 11 · `automations.channels.manage`, `automations.manage` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Controllers/Account/PersonalChannelController.cs` | 7 · `propio` | Un usuario con dos accesos conserva el estado personal. |
| `Api/Controllers/Account/BusinessSelfChannelController.cs` | 7 · `propio` | Miembro activo sin rol de administración y credencial sin persona. |
| `Api/Controllers/Notifications/CallbackChannelController.cs` | 1 · `proveedor` | Validar emisor y duplicación antes de crear efectos. Dar acuse sin revelar información interna. |

Los contratos van en la carpeta hermana `Contracts` del dueño, por recurso y verbo. Formar `ChannelContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. Comparar con `Api/Controllers/Account/NotificationsController.cs` y `Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs`. Generar OpenAPI y ejecutar `npm run contracts` en el front. La primera prueba de aceptación debe distinguir este resultado concreto. **Aviso genérico sin contenido y vínculo anterior inservible.**

#### Contrato y casos dirigidos

B2 fija entorno y clave, B4 resuelve detalle por acceso y revoca la instalación. B12 incorpora emisor y período de costo. F4 prueba ambos Location y F5 el aislamiento por emisor. Probar cada adaptador con su evidencia y corte independientes.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-11A · Emisor, entorno y dispositivos](spec.md#aceptación-de-contrato) | B2–B4, B12–B13, F1, F4–F5 |
| [AV-11B · Certificación de cada canal](spec.md#aceptación-de-contrato) | B1, B3, B5–B11, F2–F3, F6 |
| [AV-11C · Avisos en sesión](spec.md#aceptación-de-contrato) | B3–B5, B11, F5–F6 |

> Contrato N11. Incluí AV-11A, AV-11B, AV-11C en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/notificaciones/etapas/n11-canales/plan.md. Completá K0 y K1. Comprobá en particular «Push en navegador compartido». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

### Límites físicos de esta entrega

Las instalaciones y la baja residen en el núcleo. La selección de un proveedor vive en la organización. Plataforma controla habilitación y perfil. Separar la declaración de capacidades del adaptador. El front del dispositivo usa el cliente autorizado de la app, sin llamadas HTTP libres desde los componentes.

**Alcance del 20/12 · AV-11C.** B3–B5, B11, F5–F6 cubren el caso de la spec en contrato, implementación y prueba dirigida. Extender D6 a avisos en sesión. Revalidar canal, finalidad, acceso y período por dispositivo. Distinguir descarte de banda, lectura de campana y acuse solicitado. Aplicar la [matriz por canal](../../creacion-asistida.md#matriz-de-operación-y-canal) y verificar el [transporte](../../entrega-programada.md) con el productor de esta fase.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `Domain/Automations/DeliveryRoute.cs` · Modelar orden entre proveedores y canales y estado terminal de cada candidato. Impedir ciclos | `Domain/Authorization/Role.cs` · `ChannelDeliveryRouteTests.cs` → Un resultado incierto bloquea toda alternativa |
| Pendiente · B2 (R) | B1 | `Application/Services/Platform/ChannelCatalogService.cs` · Separar instalado, habilitado y certificado. Validar capacidades, costos, pruebas y motivo de cambio | `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs` · `ChannelCatalogServiceTests.cs` → Desactivar un canal no retira la gestión de bajas |
| Pendiente · B3 (R) | B2 | `Application/Modules/Automations/Services/ChannelBindingService.cs` · Verificar ámbito, remitente, conexión y capacidad para cada candidato. Revalidar autorización al activar | `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs` · `ChannelBindingServiceTests.cs` → Un borrador MCP no produce llamada ni configura una dirección nueva |
| Pendiente · B4 (R) | B3 | `Application/Services/Notifications/NoticeDeviceService.cs` · Separar instalación, acceso y titular. Rotar referencia y desvincular al salir y cambiar acceso | `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs` · `ChannelNoticeDeviceServiceTests.cs` → Cambio de cuenta y token vencido revocan vínculo previo |
| Pendiente · B5 (R) | B4 | `Application/Modules/Automations/Services/InAppDeliveryService.cs` · Registrar aviso interno con vigencia mediante bandeja y señal autorizada. Separar descarte y acuse | `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs` · `ChannelInAppDeliveryServiceTests.cs` → Dos pestañas comparten un aviso y el descarte no acusa |
| Pendiente · B6 (R) | B5 | `Infrastructure/Modules/Automations/WebPushAdapter.cs` · Enviar señal mínima sin datos privados. Reautorizar la lectura en el cliente abierto | `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs` · `ChannelWebPushAdapterTests.cs` → Worker sin sesión no descarga datos ni contiene token de acceso |
| Pendiente · B7 (R) | B6 | `Infrastructure/Modules/Automations/MobilePushAdapter.cs` · Vincular aplicación receptora registrada, token de instalación y revocación con respuesta del proveedor | `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs` · `ChannelMobilePushAdapterTests.cs` → Bloqueo de pantalla y rotación en teléfono real antes de certificar |
| Pendiente · B8 (R) | B7 | `Infrastructure/Modules/Automations/SmsAdapter.cs` · Calcular segmentos y costo previo por remitente admitido, procesar respuesta de retiro | `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs` · `ChannelSmsAdapterTests.cs` → Cambio de codificación y retiro invalidan una reserva obsoleta |
| Pendiente · B9 (R) | B8 | `Infrastructure/Modules/Automations/WebhookAdapter.cs` · Usar destino registrado, versión de esquema, firma y recibo correlacionable. Evitar datos personales libres | `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs` · `ChannelWebhookAdapterTests.cs` → Repetición y caducidad no duplican efectos |
| Pendiente · B10 (R) | B9 | `Infrastructure/Modules/Automations/ChatAdapter.cs` · Resolver espacio autorizado y contenido permitido. Retirar acceso al perder vínculo | `Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs` · `ChannelChatAdapterTests.cs` → Canal de equipo cambiado exige nueva aprobación |
| Pendiente · B11 (R) | B10 | `Application/Modules/Automations/Services/ChannelReceiptService.cs` · En K1 resolver la referencia pública mediante un índice global de enrutamiento de H01 antes de leer tablas por organización. Verificar firma, destino, generación y pertenencia antes de procesar. Ignorar el ámbito declarado por el cuerpo. Probar dos organizaciones, referencia revocada y traslado sin procesar en el destino anterior.  Normalizar señales disponibles sin inventar lectura y conciliar costo por intento | `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs` · `ChannelReceiptServiceTests.cs` → Recibo externo tardío no retrocede ni contabiliza dos veces |
| Pendiente · B12 (R) | B11 | `Infrastructure/Modules/Automations/Persistence/Configurations/ChannelConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `ChannelMigrationTests.cs` → Aviso genérico sin contenido y vínculo anterior inservible |
| Pendiente · B13 (R) | B12 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/ChannelIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `ChannelIsolationTests.cs` → Un recibo y ninguna nueva entrega a espacio revocado |
| Pendiente · B14 (R) | B13 | `Application/Modules/Automations/Services/ChannelReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `ChannelCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

**Datos bajo control de la migración.** `PlatformChannelPolicies`, `AutomationChannelBindings`, `AutomationRoutingPolicies`, `PersonalNoticeDevices`, `MemberNoticeDevices`, `ChannelDeliveryReceipts`, `AutomationChannelCosts`, `PersonalChannelChoices`, `MemberChannelChoices`. La primera tarea que use una tabla introduce su mapeo y lector mínimo en la misma unidad compilable. La tarea de persistencia integra las configuraciones, revisa el inventario de tablas, ejecuta la migración y compara el snapshot. Registrar sujetos en la exportación y el cierre y comprobar la purga también en organizaciones suspendidas.

**Trabajo con carga.** Separar consumidores por perfil de espera y duración, cuotas por proveedor y organización. Reservar costo por efecto, sin pools propios por canal ni envíos en peticiones de UI.

**Paso entre versiones.** Registrar todos los adaptadores desactivados. Certificar cada familia con su entorno, capacidades, costo y recuperación. Habilitar organización de control por perfil. Al retirar, detener admisiones y procesar recibos y bajas de lo ya aceptado.

> Back N11. Seguí docs/plans/notificaciones/etapas/n11-canales/plan.md con el contrato cerrado. Ejecutá B1 a B14 en orden. Hacé fallar el caso «Superar presupuesto antes del envío», implementá y comprobá «No hay llamada ni salto de canal fuera de política». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

**AV-11C · F5–F6.** Aplicar los [cambios de Diseño](../../diseno/general.md#variantes-compartidas) y la [prueba de la spec](spec.md#aceptación-de-contrato) en las tareas indicadas. Aplicar [NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) en los pares indicados en [Pantallas](spec.md#pantallas) y conservar la base en lo demás.

Referencia real para estructura y estados en `src/modules/whatsapp/templates/pages/TemplatesPage.tsx`. El detalle funcional de cada fila está en [Pantallas](spec.md#pantallas). Usar la estructura del propietario, clientes en `api/`, códigos en `errors.ts`, textos es/en y carga diferida de páginas. Compartir en `shared/` únicamente presentación y contratos neutrales.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| Pendiente · F1 (R) | K1 | `Plat-NT-Canales` · `V3E-Catalogo` → `src/areas/platform/notifications/pages/ChannelCatalogPage.tsx` | `ChannelCatalogPage.test.tsx` · En teléfono separar instalado de certificado. Una familia sin receptor probado conserva estado pendiente. No habilitar por herencia accidental. |
| Pendiente · F2 (R) | F1 | `NT-Canales` · `V3E-Canales` → `src/modules/automations/pages/ChannelBindingsPage.tsx` | `ChannelBindingsPage.test.tsx` · En móvil mostrar advertencias de costo y verificación. Suspender uno conserva bajas y no cambia automáticamente la autorización del segundo. |
| Pendiente · F3 (R) | F2 | `NT-Canal` · `V3E-SMS` → `src/modules/automations/pages/ChannelBindingEditorPage.tsx` | `ChannelBindingEditorPage.test.tsx` · En teléfono mostrar el orden final y su costo. Resultado incierto bloquea ambas alternativas. Un destino inválido no dispara una llamada de prueba libre. |
| Pendiente · F4 (R) | F3 | `NT-Dispositivos` · `V3E-Dispositivos` → `src/shared/notifications/components/NoticeDevices.tsx` | `NoticeDevices.test.tsx` · En teléfono probar bloqueo y reapertura. Al cerrar sesión se desvincula. Con permiso denegado ofrecer ayuda y conservar la bandeja. La siguiente cuenta no ve datos de la anterior. |
| Pendiente · F5 (R) | F4 | `NT-Preferencia-Canal` · `V3E-Preferencias` → `src/shared/notifications/components/ChannelChoices.tsx` | `ChannelChoices.test.tsx` · En móvil reordenar con botones accesibles. Un retiro impide usar ese canal como alternativa. Al cambiar de acceso recargar desde cero. |
| Pendiente · F6 (R) | F5 | `NT-Aviso-Interno` · `V3E-Aviso` → `src/shared/notifications/components/InAppBanner.tsx` | `InAppBanner.test.tsx` · En móvil no tapar navegación ni formulario. No robar foco. Descartar la banda no equivale a acusar recibo. |

Al completar el primer componente de cada acceso, enlazar la ruta del dueño, consulta, permisos, retorno y caché. Las escenas compartidas se montan en los contenedores de `src/areas/personal/notifications/pages/` y `src/areas/business/notifications/pages/` según su acceso, con pruebas por separado. No cargar páginas de módulos desde layouts. El adaptador de acción se incorpora con su formulario, siguiendo `src/areas/business/roles/assistantActions.ts`.

> Front N11. Tomá docs/plans/notificaciones/etapas/n11-canales/plan.md. Con K1 cerrado, resolvé F1 a F6 con los estados descritos en la spec. Mostrá cómo se verifica «Para cada adaptador probar rechazo, respuesta dudosa, aceptación, recibo tardío, baja y pérdida de configuración. En web y móvil usar dos cuentas en el mismo dispositivo. Marcar expresamente toda certificación pendiente.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

NT-Canal permite preparar una selección de referencias preexistentes. org_automation_channel_health y dimensión adaptador en automation_deliveries. Sin activación, secretos, dispositivos o destinos arbitrarios en herramientas. Las preferencias sensibles y el orden de alternativas se revisan en pantalla.

Guardados que se prueban con una propuesta tipada por acceso y recurso, cada uno con su versión separada.

- `channels.create@1` → `POST /api/organization/automations/channel-bindings`
- `channels.edit@1` → `PUT /api/organization/automations/channel-bindings/{id}`
- `channels.remove@1` → `DELETE /api/organization/automations/channel-bindings/{id}`

Usar `Application/Modules/Automations/Services/ChannelActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`. Implementar los writers dentro de `Api/Modules/Automations/` por recurso, con `Api/Modules/Forms/FormCatalogMcpWriter.cs` de referencia. Comparar el digest del pedido y reautorizar al reanudar.

Comparar lecturas con `RoleReadSource.cs` y datasets con `FormCatalogDatasetSource.cs`. Declarar filtros en la consulta base, dimensiones y medidas tipadas. Revisar `McpDocumentationTests`, `AssistantActionDeclarationTests` y `CapabilityCoverageTests`. Las rutas H de la spec llevan razón humana y exclusión comprobada sin elevar el máximo histórico.

## Revisión y cierre

**Certificación de seis familias.** Separar el segundo proveedor del mismo canal del salto entre canales. Una aceptación, una duda o un freno de política bloquean repeticiones automáticas. Ante certeza de no aceptación se reevalúan todas las condiciones para cada alternativa. Cruzar con el [backlog](../../../../backlog.md) y las [reglas de verificación](../../verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, entrega y operación, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n11-canales

Cruzar AV-11A, AV-11B, AV-11C con los resultados de los dos carriles y el [criterio común de aceptación](../../verificacion.md#aceptación-por-etapa). En la copia del corte, reproducir el recorrido de usuario y la pérdida de autoridad o el fallo indicado en la spec. Verificar efectos persistidos y efectos ausentes.

Para cada adaptador probar rechazo, respuesta dudosa, aceptación, recibo tardío, baja y pérdida de configuración. En web y móvil usar dos cuentas en el mismo dispositivo. Marcar expresamente toda certificación pendiente.

Probar seis adaptadores con dobles y su contrato de rechazo, duplicado, demora, aceptación e incertidumbre. Cambiar usuario del navegador, revocar dispositivo y retirar chat. Probar costo de SMS, webhook repetido, acuse en otra copia y alternativa excluida por consentimiento.

En el front, `scripts/test-e2e-real-n11.mjs` recorre los casos de [Cómo se cierra](spec.md#cómo-se-cierra). `scripts/recorrido-usuario-n11.mjs` y `docs/design/recorridos/n11-canales.json` conservan identidad inicial, regreso y resultado. `scripts/galeria-etapa-n11.mjs` contrasta `Plat-NT-Canales`, `NT-Canales`, `NT-Canal`, `NT-Dispositivos`, `NT-Preferencia-Canal`, `NT-Aviso-Interno` y variantes móviles como antecedentes. La referencia visual definitiva es `V3E-Catalogo`, `V3E-Canales`, `V3E-SMS`, `V3E-Dispositivos`, `V3E-Preferencias`, `V3E-Aviso` con sus pares `M-` en las cuatro marcas. Cubrir 1440, 390 y 320, con control del quiebre a 768. Verificar contrato y E2E una vez en la copia del corte. Proveedores reales solo con autorización explícita.

## Relación con otras etapas

- **Usa de las anteriores.** [N4](../n04-politicas/plan.md) · Política efectiva, contenido revisado, doble control y simulación aislada utilizables por comunicados y campañas. [N6](../n06-clientes/plan.md) · Cortes verificables, preferencias independientes del módulo comercial, baja sin cuenta y campaña B2C con remitente autorizado. [N8](../n08-secuencias/plan.md) · Orígenes registrados, calendario, secuencia finita, seguimiento por objeto y variante de empresa con autoridad declarada.
- **Deja para las siguientes.** Seis familias adicionales certificables por separado. Configuración y salida diferenciadas por proveedor, canal, finalidad y contexto. Consumidores directos [N12](../n12-operacion/plan.md).

## Cambios al contrato

## Para decidir

Producto cerrado según [NOT-048–054 y D1–D7](../../plan-maestro.md#decisiones-y-alcance). Las [ampliaciones visuales](../../diseno/general.md#ampliaciones-del-20-de-diciembre) conservan su propia validación. La validación visual pertenece al lienzo de esta tanda.

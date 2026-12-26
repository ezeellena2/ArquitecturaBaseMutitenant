# N6 · Clientes, consentimientos y campañas

**Estado:** pendiente · escrito el 16/12/2026. Se rehace contra el código cuando le toque · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [N6 · Clientes, consentimientos y campañas](spec.md)

**Resultado exigido.** Cortes verificables, preferencias independientes del módulo comercial, baja sin cuenta y campaña B2C con remitente autorizado.

## Antes de programarla

Comprobado contra esta spec el 26/12/2026, y sin resolver. Cada punto se cierra en K0.

- **No dice dónde se guarda el correo de un contacto de afuera,** con cifrado, plazo y borrado. Es la misma pieza que necesita [N5](../n05-plataforma/plan.md#antes-de-programarla).
- **La bandeja personal no tiene tarea.** La spec la promete para las cuentas vinculadas y nadie escribe ahí.
- **El enlace de baja no dice cuánto dura ni qué muestra vencido.** La respuesta es siempre la misma: con uno vencido, la persona cree que se dio de baja.
- **Ninguna tarea registra `automations.campaigns.manage` ni `automations.channels.manage`.**
- **Dos cosas de la pantalla no están en el contrato:** cada cuánto se le puede escribir a alguien en una campaña, y qué columna del archivo es cada dato al importar.

## Contrato

### K0 · Lo que dejaron las etapas anteriores

Contrastar la spec con `main` y con lo que espera de verdad. Lo que cambió va a «Cambios al contrato».

### K1 · Espera K0

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessCampaignController.cs` | 29 · `automations.campaigns.manage`, `automations.consents.manage`, `automations.channels.manage` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Controllers/Organization/OrganizationCampaignController.cs` | 2 · `notifications.consents.manage` | Disponible sin compra. Probar exmiembro y miembro sin permiso. |
| `Api/Controllers/Account/ConsumerCampaignController.cs` | 3 · `propio` | Solo el titular de la relación personal ve su proyección. |
| `Api/Controllers/Account/PublicCampaignController.cs` | 2 · `anónimo` | Dominio principal, prueba inválida indistinguible y sin sesión de operador. |
| `Api/Controllers/Notifications/CallbackCampaignController.cs` | 1 · `proveedor` | Validar emisor y duplicación antes de crear efectos. Dar acuse sin revelar información interna. |

Formar `CampaignContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. **El corte no crece y el retirado no recibe otra admisión.**

#### Contrato y casos dirigidos

B5 y B6 congelan el conjunto verificable y la identidad autorizada. B7 protege el digest de revisión. B8 exige la barrera vigente al admitir. F3 compara diferencias antes de pedir aprobación y F7 prueba la respuesta neutra aun en suspensión.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-06A · Público y revisión inmutables](spec.md#aceptación-de-contrato) | B5–B8, B11, F1–F3 |
| [AV-06B · Retiro durante indisponibilidad](spec.md#aceptación-de-contrato) | B1–B4, B8–B10, F4–F7 |
| [AV-06C · Separación de audiencias](spec.md#aceptación-de-contrato) | B1–B3, B5–B8, F1–F3 |

### Límites físicos de esta entrega

Padrón, preferencias, supresión y callbacks de baja son del núcleo. Públicos, campañas y ensayos comerciales viven en Automations. La UI de baja sin cuenta solo vive en public. Mover los archivos de importación por StoredFiles sin almacenar otra copia.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| B1 | K1 | `Domain/Notifications/ContactAuthorization.cs` · Distinguir alta, retiro, queja, rebote permanente y bloqueo. Vincular evidencia al destino y versión | `Domain/Authorization/Role.cs` · `CampaignContactAuthorizationTests.cs` → Una carga antigua o cambio de teléfono no reautoriza |
| B2 | B1 | `Application/Services/Notifications/ContactSuppressionService.cs` · Registrar en catálogo, recursos es/en y seed de los roles de sistema aplicables `notifications.consents.manage` y `automations.consents.manage`, con prueba de aislamiento entre ambos. Aceptar baja anónima y propia fuera del módulo. Registrar primero un bloqueo durable consultable en toda admisión, propagar por referencia y confirmar | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignContactSuppressionServiceTests.cs` → Destino en mantenimiento y repetición del enlace con respuesta neutra |
| B3 | B2 | `Application/Services/Notifications/PersonalSubscriptionService.cs` · Resolver participante y lado de interacción con permiso actual y proyección mínima | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignPersonalSubscriptionServiceTests.cs` → El mismo usuario como miembro nunca ve el consentimiento del padrón laboral desde Personal |
| B4 | B3 | `Application/Modules/Automations/Services/ConsentImportService.cs` · Validar vínculo a StoredFiles, formato tipado, evidencia, exclusiones, modo ensayo y avance por fila. No resolver cuentas globales | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignConsentImportServiceTests.cs` → Duplicados, evidencia ausente, retiro previo y reanudación |
| B5 | B4 | `Domain/Automations/CampaignSnapshot.cs` · Implementar estados preparando, sellado, inválido y vencido. Fijar huella y revisión de audiencia | `Domain/Authorization/Role.cs` · `CampaignSnapshotTests.cs` → Cambio de criterio o plantilla invalida la aprobación incluso con el mismo número de filas |
| B6 | B5 | `Application/Modules/Automations/Services/AudienceMaterializationService.cs` · Expandir por páginas con posición estable y límite del panel. Reutilizar lector de criterios autorizados | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignAudienceMaterializationServiceTests.cs` → Un alta posterior no aparece y un corte incompleto no se aprueba |
| B7 | B6 | `Application/Modules/Automations/Services/CampaignService.cs` · Separar edición, previsión de costo, ensayo, envío de prueba y aprobación. Exigir remitente propio y revisión vigente | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignServiceTests.cs` → Una prueba nunca usa la audiencia real ni afecta entregas comerciales |
| B8 | B7 | `Application/Modules/Automations/Services/CampaignDispatchService.cs` · Revalidar permiso y exclusiones, reservar frecuencia transversal y costo por efecto, respetar freno y vencimiento | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignDispatchServiceTests.cs` → Dos campañas concurrentes del mismo emisor no exceden el tope de contacto |
| B9 | B8 | `Infrastructure/Modules/Automations/CommercialMailAdapter.cs` · Aislar proveedor y dominio comercial, gestionar autenticación, cabeceras de baja y correlación del incidente. Sin recurrir a credenciales de identidad | `Domain/WhatsApp/WhatsAppCustomer.cs` · `CampaignCommercialMailAdapterTests.cs` → Remitente deshabilitado bloquea nuevas admisiones |
| B10 | B9 | `Application/Services/Notifications/MailFeedbackService.cs` · Recibir solo eventos autenticados. Conciliar rebotes transitorios, permanentes, baja y queja, sin deshacer revocaciones | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignMailFeedbackServiceTests.cs` → Evento duplicado, fuera de orden y proveedor desconocido |
| B11 | B10 | `Infrastructure/Modules/Automations/Persistence/Configurations/CampaignConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `CampaignMigrationTests.cs` → El corte no crece y el retirado no recibe otra admisión |
| B12 | B11 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/CampaignIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `CampaignIsolationTests.cs` → La supresión prevalece y se revisa el perfil |
| B13 | B12 | `Application/Modules/Automations/Services/CampaignReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `CampaignCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

## Front

Referencia real para estructura y estados en `src/modules/whatsapp/broadcasts/pages/NewBroadcastPage.tsx`.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| F1 | K1 | `NT-Publicos` · `V3C-Publicos` → `src/modules/automations/pages/AudienceEditorPage.tsx` | `AudienceEditorPage.test.tsx` · En móvil condiciones verticales y resumen sin listado nominal. Un origen cambiado requiere recalcular. Una estimación no autoriza el envío. |
| F2 | F1 | `NT-Campana` · `V3C-Campana` → `src/modules/automations/pages/CampaignEditorPage.tsx` | `CampaignEditorPage.test.tsx` · En móvil pasos con resumen persistente. Bloquear remitente no verificado, tope superado y audiencia en preparación. Diferenciar prueba real de ensayo. |
| F3 | F2 | `NT-Campana-Revision` · `V3C-Revision` → `src/modules/automations/pages/CampaignReviewPage.tsx` | `CampaignReviewPage.test.tsx` · En móvil mostrar destino y costo antes de confirmar. Una baja reduce el envío. Una ampliación origina otra revisión y nunca añade filas al corte aprobado. |
| F4 | F3 | `NT-Consentimientos` · `V3C-Consentimientos` → `src/areas/business/communications/pages/ConsentRegisterPage.tsx` | `ConsentRegisterPage.test.tsx` · En teléfono mostrar estado y fecha, ocultar destino completo. La retirada se conserva con módulo apagado. No conceder consentimiento en nombre del cliente. |
| F5 | F4 | `NT-Importacion` · `V3C-Importacion` → `src/modules/automations/pages/ConsentImportPage.tsx` | `ConsentImportPage.test.tsx` · En teléfono ofrecer resumen y motivos de fila sin consultar identidades globales. Ante interrupción reanudar sin duplicados. Evidencia ausente mantiene al contacto excluido. |
| F6 | F5 | `NT-Suscripciones-Organizaciones` · `V3C-Suscripciones` → `src/areas/personal/communications/pages/ContactSubscriptionsPage.tsx` | `ContactSubscriptionsPage.test.tsx` · En teléfono resaltar la organización antes de retirar. No aparecen roles laborales. Un cambio en Delta no altera Bosque y prevalece frente a una importación. |
| F7 | F6 | `NT-Baja` · `V3C-Baja` → `src/areas/public/communications/pages/ContactOptOutPage.tsx` | `ContactOptOutPage.test.tsx` · En teléfono acción visible sin rastreo ni contenido privado. Visita automática, prueba vencida y doble envío no revelan contactos. El POST automático del proveedor es independiente. |
| F8 | F7 | `NT-Dominio` · `V3C-Remitente` → `src/modules/automations/pages/SendingIdentityPage.tsx` | `SendingIdentityPage.test.tsx` · En teléfono presentar cada requisito en una fila. Dominio pendiente o suspendido impide publicar. Nunca usar el remitente de ingreso como reserva. |

## IA, reportes y MCP de la etapa

- `audiences.create@1` → `POST /api/organization/automations/audiences`
- `audiences.edit@1` → `PUT /api/organization/automations/audiences/{id}`
- `audiences.remove@1` → `DELETE /api/organization/automations/audiences/{id}`
- `campaigns.create@1` → `POST /api/organization/automations/campaigns`
- `campaigns.edit@1` → `PUT /api/organization/automations/campaigns/{id}`
- `campaigns.remove@1` → `DELETE /api/organization/automations/campaigns/{id}`

Usar `Application/Modules/Automations/Services/CampaignActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`.

## Verificación de la etapa n6-clientes

Ejecutar el corte de 100.000 con dobles y contacto duplicado, retirar consentimientos por las tres entradas y perder la conexión con el destino. Inspeccionar cobertura, costo y retiro persistente después de recontratar.

`scripts/galeria-etapa-n6.mjs` contrasta `NT-Publicos`, `NT-Campana`, `NT-Campana-Revision`, `NT-Consentimientos`, `NT-Importacion`, `NT-Suscripciones-Organizaciones`, `NT-Baja`, `NT-Dominio` y variantes móviles como antecedentes. La referencia visual definitiva es `V3C-Publicos`, `V3C-Campana`, `V3C-Revision`, `V3C-Consentimientos`, `V3C-Importacion`, `V3C-Suscripciones`, `V3C-Baja`, `V3C-Remitente` con sus pares `M-` en las cuatro marcas.

## Relación con otras etapas

- **Espera de verdad:** [N4](../n04-politicas/plan.md), por la aprobación, y [N3](../n03-correo/plan.md), por el correo. No usa nada de N5, y H09 es para dos bases.
- **Deja:** Cortes verificables, preferencias independientes del módulo comercial, baja sin cuenta y campaña B2C con remitente autorizado.

## Cambios al contrato

Vacía.

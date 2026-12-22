# N6 · Clientes, consentimientos y campañas

_Fecha de origen · 2026-12-15_

**Estado:** pendiente · [V3C aprobada · 28–35](../../diseno/n4-n6.md) · [Programa](../../plan-maestro.md) · [Criterios de corrección](../../trazabilidad.md)

**Spec:** [Spec de n6 clientes](spec.md)

**Resultado exigido.** Cortes verificables, preferencias independientes del módulo comercial, baja sin cuenta y campaña B2C con remitente autorizado.

**Escenario de entrega.** Un público de cien mil contactos se prepara por páginas y puede perder integrantes entre aprobación y envío. El corte no crece y el retirado no recibe otra admisión.

## Forma de trabajo

[Conductor](../../../../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `Domain/WhatsApp/WhatsAppCustomer.cs`
- `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs`
- `Application/Modules/WhatsApp/Services/WhatsAppOptOutPolicy.cs`
- `Application/Services/Files/StoredFileQueuedMessageContributor.cs`
- `tests/ArquitecturaBaseMultitenant.ArchitectureTests/IdentityAccessTests.cs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

N5, autoridad de la interacción compartida resuelta en H09 y políticas comerciales de N4. Confirmar el flujo de baja y las proyecciones de cada lado.

- Contrastar el caso «Un público de cien mil contactos se prepara por páginas y puede perder integrantes entre aprobación y envío.» con las fuentes, los [datos y la conducta](spec.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Cotejar con el [pedido de Diseño](../../diseno/general.md) los 8 elementos de esta tanda y sus pares en teléfono. Comprobar el tablero aprobado, estado alternativo y regreso desde cada enlace. Solo se programa la pantalla aprobada.
- **Riesgo a resolver.** Preparar un corte recuperable fuera de HTTP. Fijar posición de origen, versión de segmento y hash del conjunto antes de aprobar. Una fuente sin instantánea reproducible necesita materialización completa verificada. Cada envío vuelve a comprobar supresión y autorización. Una importación nunca otorga derechos por coincidencia de correo.

### K1 · Espera K0 (R) · pendiente

Publicar las **37 operaciones** del [contrato de la spec](spec.md#contrato). La [base común](../../contratos.md) fija tipos, cuotas, privacidad, headers y errores. La siguiente tabla separa las familias de controllers. Dividir cada familia por recurso cuando cambie el permiso o la capacidad.

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessCampaignController.cs` | 29 · `automations.campaigns.manage`, `automations.consents.manage`, `automations.channels.manage` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Controllers/Organization/OrganizationCampaignController.cs` | 2 · `notifications.consents.manage` | Disponible sin compra. Probar exmiembro y miembro sin permiso. |
| `Api/Controllers/Account/ConsumerCampaignController.cs` | 3 · `propio` | Solo el titular de la relación personal ve su proyección. |
| `Api/Controllers/Account/PublicCampaignController.cs` | 2 · `anónimo` | Dominio principal, prueba inválida indistinguible y sin sesión de operador. |
| `Api/Controllers/Notifications/CallbackCampaignController.cs` | 1 · `proveedor` | Validar emisor y duplicación antes de crear efectos. Dar acuse sin revelar información interna. |

Los contratos van en la carpeta hermana `Contracts` del dueño, por recurso y verbo. Formar `CampaignContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. Comparar con `Api/Controllers/Account/NotificationsController.cs` y `Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs`. Generar OpenAPI y ejecutar `npm run contracts` en el front. La primera prueba de aceptación debe distinguir este resultado concreto. **El corte no crece y el retirado no recibe otra admisión.**

#### Contrato y casos dirigidos

B5 y B6 congelan el conjunto verificable y la identidad autorizada. B7 protege el digest de revisión. B8 exige la barrera vigente al admitir. F3 compara diferencias antes de pedir aprobación y F7 prueba la respuesta neutra aun en suspensión.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-06A · Público y revisión inmutables](spec.md#aceptación-de-contrato) | B5–B8, B11, F1–F3 |
| [AV-06B · Retiro durante indisponibilidad](spec.md#aceptación-de-contrato) | B1–B4, B8–B10, F4–F7 |
| [AV-06C · Separación de audiencias](spec.md#aceptación-de-contrato) | B1–B3, B5–B8, F1–F3 |

> Contrato N6. Incluí AV-06A, AV-06B, AV-06C en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/notificaciones/etapas/n06-clientes/plan.md. Completá K0 y K1. Comprobá en particular «100.000 contactos y un retiro a mitad de lote». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

### Límites físicos de esta entrega

Padrón, preferencias, supresión y callbacks de baja son del núcleo. Públicos, campañas y ensayos comerciales viven en Automations. La UI de baja sin cuenta solo vive en public. Mover los archivos de importación por StoredFiles sin almacenar otra copia.

**Alcance del 20/12 · AV-06C.** B1–B3, B5–B8, F1–F3 cubren el caso de la spec en contrato, implementación y prueba dirigida. D5 y D6. No reutilizar autorizaciones de trabajo para promociones ni incluir datos de clientes en plantillas convertidas. Respetar los retiros incluso sin módulo o durante una restauración. Aplicar la [matriz por canal](../../creacion-asistida.md#matriz-de-operación-y-canal) y verificar el [transporte](../../entrega-programada.md) con el productor de esta fase.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `Domain/Notifications/ContactAuthorization.cs` · Distinguir alta, retiro, queja, rebote permanente y bloqueo. Vincular evidencia al destino y versión | `Domain/Authorization/Role.cs` · `CampaignContactAuthorizationTests.cs` → Una carga antigua o cambio de teléfono no reautoriza |
| Pendiente · B2 (R) | B1 | `Application/Services/Notifications/ContactSuppressionService.cs` · Registrar en catálogo, recursos es/en y seed de los roles de sistema aplicables `notifications.consents.manage` y `automations.consents.manage`, con prueba de aislamiento entre ambos. Aceptar baja anónima y propia fuera del módulo. Registrar primero un bloqueo durable consultable en toda admisión, propagar por referencia y confirmar | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignContactSuppressionServiceTests.cs` → Destino en mantenimiento y repetición del enlace con respuesta neutra |
| Pendiente · B3 (R) | B2 | `Application/Services/Notifications/PersonalSubscriptionService.cs` · Resolver participante y lado de interacción con permiso actual y proyección mínima | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignPersonalSubscriptionServiceTests.cs` → El mismo usuario como miembro nunca ve el consentimiento del padrón laboral desde Personal |
| Pendiente · B4 (R) | B3 | `Application/Modules/Automations/Services/ConsentImportService.cs` · Validar vínculo a StoredFiles, formato tipado, evidencia, exclusiones, modo ensayo y avance por fila. No resolver cuentas globales | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignConsentImportServiceTests.cs` → Duplicados, evidencia ausente, retiro previo y reanudación |
| Pendiente · B5 (R) | B4 | `Domain/Automations/CampaignSnapshot.cs` · Implementar estados preparando, sellado, inválido y vencido. Fijar huella y revisión de audiencia | `Domain/Authorization/Role.cs` · `CampaignSnapshotTests.cs` → Cambio de criterio o plantilla invalida la aprobación incluso con el mismo número de filas |
| Pendiente · B6 (R) | B5 | `Application/Modules/Automations/Services/AudienceMaterializationService.cs` · Expandir por páginas con posición estable y límite del panel. Reutilizar lector de criterios autorizados | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignAudienceMaterializationServiceTests.cs` → Un alta posterior no aparece y un corte incompleto no se aprueba |
| Pendiente · B7 (R) | B6 | `Application/Modules/Automations/Services/CampaignService.cs` · Separar edición, previsión de costo, ensayo, envío de prueba y aprobación. Exigir remitente propio y revisión vigente | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignServiceTests.cs` → Una prueba nunca usa la audiencia real ni afecta entregas comerciales |
| Pendiente · B8 (R) | B7 | `Application/Modules/Automations/Services/CampaignDispatchService.cs` · Revalidar permiso y exclusiones, reservar frecuencia transversal y costo por efecto, respetar freno y vencimiento | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignDispatchServiceTests.cs` → Dos campañas concurrentes del mismo emisor no exceden el tope de contacto |
| Pendiente · B9 (R) | B8 | `Infrastructure/Modules/Automations/CommercialMailAdapter.cs` · Aislar proveedor y dominio comercial, gestionar autenticación, cabeceras de baja y correlación del incidente. Sin recurrir a credenciales de identidad | `Domain/WhatsApp/WhatsAppCustomer.cs` · `CampaignCommercialMailAdapterTests.cs` → Remitente deshabilitado bloquea nuevas admisiones |
| Pendiente · B10 (R) | B9 | `Application/Services/Notifications/MailFeedbackService.cs` · Recibir solo eventos autenticados. Conciliar rebotes transitorios, permanentes, baja y queja, sin deshacer revocaciones | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · `CampaignMailFeedbackServiceTests.cs` → Evento duplicado, fuera de orden y proveedor desconocido |
| Pendiente · B11 (R) | B10 | `Infrastructure/Modules/Automations/Persistence/Configurations/CampaignConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `CampaignMigrationTests.cs` → El corte no crece y el retirado no recibe otra admisión |
| Pendiente · B12 (R) | B11 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/CampaignIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `CampaignIsolationTests.cs` → La supresión prevalece y se revisa el perfil |
| Pendiente · B13 (R) | B12 | `Application/Modules/Automations/Services/CampaignReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `CampaignCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

**Datos bajo control de la migración.** `ContactAuthorizations`, `ContactAuthorizationEvents`, `PersonalSubscriptions`, `AutomationAudiences`, `AudienceSnapshots`, `CampaignRecipients`, `AutomationCampaigns`, `ConsentImportRuns`, `SendingIdentities`, `UnsubscribeProofs`, `MailFeedbackEvents`, `ContactSuppressionBarriers`, `ContactFrequencyWindows`. La primera tarea que use una tabla introduce su mapeo y lector mínimo en la misma unidad compilable. La tarea de persistencia integra las configuraciones, revisa el inventario de tablas, ejecuta la migración y compara el snapshot. Registrar sujetos en la exportación y el cierre y comprobar la purga también en organizaciones suspendidas.

**Trabajo con carga.** Selección por páginas con corte estable, deduplicación por identidad autorizada y cuota por lote. Revalidar supresiones sin descargar la lista al navegador.

**Paso entre versiones.** Habilitar primero retiro y supresión en todos los destinos, después altas verificadas y recién entonces campañas. Conciliar la posición de retiros antes de abrir un emisor. Al desactivar la venta, mantener preferencias y recepción de quejas.

> Back N6. Seguí docs/plans/notificaciones/etapas/n06-clientes/plan.md con el contrato cerrado. Ejecutá B1 a B13 en orden. Hacé fallar el caso «Abrir GET de gestión y luego POST automático dos veces», implementá y comprobá «GET no retira, POST suprime una sola vez sin revelar identidad». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

**AV-06C · F1–F3.** Aplicar los [cambios de Diseño](../../diseno/general.md#avisos-puntuales-internos) y la [prueba de la spec](spec.md#aceptación-de-contrato) en las tareas indicadas. Aplicar [NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) en los pares indicados en [Pantallas](spec.md#pantallas) y conservar la base en lo demás.

Referencia real para estructura y estados en `src/modules/whatsapp/broadcasts/pages/NewBroadcastPage.tsx`. El detalle funcional de cada fila está en [Pantallas](spec.md#pantallas). Usar la estructura del propietario, clientes en `api/`, códigos en `errors.ts`, textos es/en y carga diferida de páginas. Compartir en `shared/` únicamente presentación y contratos neutrales.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| Pendiente · F1 (R) | K1 | `NT-Publicos` · `V3C-Publicos` → `src/modules/automations/pages/AudienceEditorPage.tsx` | `AudienceEditorPage.test.tsx` · En móvil condiciones verticales y resumen sin listado nominal. Un origen cambiado requiere recalcular. Una estimación no autoriza el envío. |
| Pendiente · F2 (R) | F1 | `NT-Campana` · `V3C-Campana` → `src/modules/automations/pages/CampaignEditorPage.tsx` | `CampaignEditorPage.test.tsx` · En móvil pasos con resumen persistente. Bloquear remitente no verificado, tope superado y audiencia en preparación. Diferenciar prueba real de ensayo. |
| Pendiente · F3 (R) | F2 | `NT-Campana-Revision` · `V3C-Revision` → `src/modules/automations/pages/CampaignReviewPage.tsx` | `CampaignReviewPage.test.tsx` · En móvil mostrar destino y costo antes de confirmar. Una baja reduce el envío. Una ampliación origina otra revisión y nunca añade filas al corte aprobado. |
| Pendiente · F4 (R) | F3 | `NT-Consentimientos` · `V3C-Consentimientos` → `src/areas/business/communications/pages/ConsentRegisterPage.tsx` | `ConsentRegisterPage.test.tsx` · En teléfono mostrar estado y fecha, ocultar destino completo. La retirada se conserva con módulo apagado. No conceder consentimiento en nombre del cliente. |
| Pendiente · F5 (R) | F4 | `NT-Importacion` · `V3C-Importacion` → `src/modules/automations/pages/ConsentImportPage.tsx` | `ConsentImportPage.test.tsx` · En teléfono ofrecer resumen y motivos de fila sin consultar identidades globales. Ante interrupción reanudar sin duplicados. Evidencia ausente mantiene al contacto excluido. |
| Pendiente · F6 (R) | F5 | `NT-Suscripciones-Organizaciones` · `V3C-Suscripciones` → `src/areas/personal/communications/pages/ContactSubscriptionsPage.tsx` | `ContactSubscriptionsPage.test.tsx` · En teléfono resaltar la organización antes de retirar. No aparecen roles laborales. Un cambio en Delta no altera Bosque y prevalece frente a una importación. |
| Pendiente · F7 (R) | F6 | `NT-Baja` · `V3C-Baja` → `src/areas/public/communications/pages/ContactOptOutPage.tsx` | `ContactOptOutPage.test.tsx` · En teléfono acción visible sin rastreo ni contenido privado. Visita automática, prueba vencida y doble envío no revelan contactos. El POST automático del proveedor es independiente. |
| Pendiente · F8 (R) | F7 | `NT-Dominio` · `V3C-Remitente` → `src/modules/automations/pages/SendingIdentityPage.tsx` | `SendingIdentityPage.test.tsx` · En teléfono presentar cada requisito en una fila. Dominio pendiente o suspendido impide publicar. Nunca usar el remitente de ingreso como reserva. |

Al completar el primer componente de cada acceso, enlazar la ruta del dueño, consulta, permisos, retorno y caché. Las escenas compartidas se montan en los contenedores de `src/areas/personal/notifications/pages/` y `src/areas/business/notifications/pages/` según su acceso, con pruebas por separado. No cargar páginas de módulos desde layouts. El adaptador de acción se incorpora con su formulario, siguiendo `src/areas/business/roles/assistantActions.ts`.

> Front N6. Tomá docs/plans/notificaciones/etapas/n06-clientes/plan.md. Con K1 cerrado, resolvé F1 a F8 con los estados descritos en la spec. Mostrá cómo se verifica «Ejecutar el corte de 100.000 con dobles y contacto duplicado, retirar consentimientos por las tres entradas y perder la conexión con el destino. Inspeccionar cobertura, costo y retiro persistente después de recontratar.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

NT-Publicos y NT-Campana aceptan borradores con referencias existentes. La edición de condiciones anidadas queda en el editor. org_campaign_status, org_audience_estimate y dataset campaign_outcomes por canal, período y propósito con grupos protegidos. El padrón, los desafíos y las autorizaciones no se exponen a credenciales.

Guardados que se prueban con una propuesta tipada por acceso y recurso, cada uno con su versión separada.

- `audiences.create@1` → `POST /api/organization/automations/audiences`
- `audiences.edit@1` → `PUT /api/organization/automations/audiences/{id}`
- `audiences.remove@1` → `DELETE /api/organization/automations/audiences/{id}`
- `campaigns.create@1` → `POST /api/organization/automations/campaigns`
- `campaigns.edit@1` → `PUT /api/organization/automations/campaigns/{id}`
- `campaigns.remove@1` → `DELETE /api/organization/automations/campaigns/{id}`

Usar `Application/Modules/Automations/Services/CampaignActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`. Implementar los writers dentro de `Api/Modules/Automations/` por recurso, con `Api/Modules/Forms/FormCatalogMcpWriter.cs` de referencia. Comparar el digest del pedido y reautorizar al reanudar.

Comparar lecturas con `RoleReadSource.cs` y datasets con `FormCatalogDatasetSource.cs`. Declarar filtros en la consulta base, dimensiones y medidas tipadas. Revisar `McpDocumentationTests`, `AssistantActionDeclarationTests` y `CapabilityCoverageTests`. Las rutas H de la spec llevan razón humana y exclusión comprobada sin elevar el máximo histórico.

## Revisión y cierre

**Control de consentimiento y costo.** Preparar un corte recuperable fuera de HTTP. Fijar posición de origen, versión de segmento y hash del conjunto antes de aprobar. Una fuente sin instantánea reproducible necesita materialización completa verificada. Cada envío vuelve a comprobar supresión y autorización. Una importación nunca otorga derechos por coincidencia de correo. Cruzar con el [backlog](../../../../backlog.md) y las [reglas de verificación](../../verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, comunicaciones, remitentes y permisos, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n6-clientes

Cruzar AV-06A, AV-06B, AV-06C con los resultados de los dos carriles y el [criterio común de aceptación](../../verificacion.md#aceptación-por-etapa). En la copia del corte, reproducir el recorrido de usuario y la pérdida de autoridad o el fallo indicado en la spec. Verificar efectos persistidos y efectos ausentes.

Ejecutar el corte de 100.000 con dobles y contacto duplicado, retirar consentimientos por las tres entradas y perder la conexión con el destino. Inspeccionar cobertura, costo y retiro persistente después de recontratar.

Inés pertenece también a Delta. Verificar su lado Personal y un contacto externo sin cuenta. Importar sin consentimiento, retirar mientras el lote espera, repetir el enlace, cambiar de dirección y probar exclusiones de Bosque. Revisar que no haya crecimiento de la audiencia congelada.

En el front, `scripts/test-e2e-real-n6.mjs` recorre los casos de [Cómo se cierra](spec.md#cómo-se-cierra). `scripts/recorrido-usuario-n6.mjs` y `docs/design/recorridos/n6-clientes.json` conservan identidad inicial, regreso y resultado. `scripts/galeria-etapa-n6.mjs` contrasta `NT-Publicos`, `NT-Campana`, `NT-Campana-Revision`, `NT-Consentimientos`, `NT-Importacion`, `NT-Suscripciones-Organizaciones`, `NT-Baja`, `NT-Dominio` y variantes móviles como antecedentes. La referencia visual definitiva es `V3C-Publicos`, `V3C-Campana`, `V3C-Revision`, `V3C-Consentimientos`, `V3C-Importacion`, `V3C-Suscripciones`, `V3C-Baja`, `V3C-Remitente` con sus pares `M-` en las cuatro marcas. Cubrir 1440, 390 y 320, con control del quiebre a 768. Verificar contrato y E2E una vez en la copia del corte. Proveedores reales solo con autorización explícita.

## Relación con otras etapas

- **Usa de las anteriores.** [N5](../n05-plataforma/plan.md) · Comunicación institucional, acuse por organización y control de cobertura independientes de la compra del módulo.
- **Deja para las siguientes.** Cortes verificables, preferencias independientes del módulo comercial, baja sin cuenta y campaña B2C con remitente autorizado. Consumidores directos [N7](../n07-whatsapp/plan.md), [N11](../n11-canales/plan.md).

## Cambios al contrato

## Para decidir

Producto cerrado según [NOT-048–054 y D1–D7](../../plan-maestro.md#decisiones-y-alcance). Las [ampliaciones visuales](../../diseno/general.md#ampliaciones-del-20-de-diciembre) conservan su propia validación. La validación visual pertenece al lienzo de esta tanda.

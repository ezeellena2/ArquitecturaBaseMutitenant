# N2 · Recordatorios y escalamientos

**Estado:** pendiente · [V3B aprobada · 04–09](2026-12-17-notificaciones-n1-n3-diseno.md) · [Programa](2026-12-15-notificaciones.md) · [Criterios de corrección](2026-12-16-notificaciones-trazabilidad.md)

**Spec:** [n2-escalamientos.md](formularios/n2-escalamientos.md)

**Resultado exigido.** El núcleo recuerda sin suscripción. Automations escalona una sola vez la tarea de aprobación todavía abierta.

**Escenario de entrega.** Cada escalamiento consulta al dueño del caso al abrir, al vencer y antes de mostrar. Solo la identidad final genera la novedad.

## Forma de trabajo

[Conductor](../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `Application/Modules/Forms/Services/FormApprovalService.cs`
- `Application/Modules/Forms/Services/FormsModuleLimitContributor.cs`
- `Infrastructure/Queues/OrganizationTurnConsumer.cs`
- `tests/ArquitecturaBaseMultitenant.ArchitectureTests/CoreTextsNeutralTests.cs`
- `tests/ArquitecturaBaseMultitenant.ArchitectureTests/ModuleRemovalGuideTests.cs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

N1 verificada en el contrato. Confirmar el turno vigente, la exclusión de autor y la disponibilidad del catálogo comercial.

- Contrastar el caso «Cada escalamiento consulta al dueño del caso al abrir, al vencer y antes de mostrar.» con las fuentes, los [datos y la conducta](formularios/n2-escalamientos.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Cotejar con el [pedido de Diseño](2026-12-15-notificaciones-diseno.md) los 6 elementos de esta tanda y sus pares en teléfono. Comprobar el tablero aprobado, estado alternativo y regreso desde cada enlace. Solo se programa la pantalla aprobada.
- **Riesgo a resolver.** Usar TenantId del espacio Personal con el turno registrado y guardar propietario en la fila. Reservar Lane a definiciones que lo declaren. La espera por hora no ocupa hilo ni conexión. Calendario descubre vencimientos. El rescate técnico depende de la familia de transporte.

### K1 · Espera K0 (R) · pendiente

Publicar las **20 operaciones** del [contrato de la spec](formularios/n2-escalamientos.md#contrato). La [base común](2026-12-15-notificaciones-contratos.md) fija tipos, cuotas, privacidad, headers y errores. La siguiente tabla separa las familias de controllers. Dividir cada familia por recurso cuando cambie el permiso o la capacidad.

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Controllers/Account/PersonalEscalationController.cs` | 5 · `propio` | Un usuario con dos accesos conserva el estado personal. |
| `Api/Controllers/Account/BusinessSelfEscalationController.cs` | 5 · `propio` | Miembro activo sin rol de administración y credencial sin persona. |
| `Api/Modules/Automations/Controllers/BusinessEscalationController.cs` | 10 · `automations.read`, `automations.manage` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |

Los contratos van en la carpeta hermana `Contracts` del dueño, por recurso y verbo. Formar `EscalationContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. Comparar con `Api/Controllers/Account/NotificationsController.cs` y `Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs`. Generar OpenAPI y ejecutar `npm run contracts` en el front. La primera prueba de aceptación debe distinguir este resultado concreto. **Solo la identidad final genera la novedad.**

#### Contrato y casos dirigidos

Separar los cuerpos de alta en B2 y F2. B6 obtiene de Forms la transición durable, B7 consume su generación y B9 prueba el índice de ocurrencia. F3 muestra el efecto de pausar antes de confirmar.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-02A · Recurso del recordatorio](formularios/n2-escalamientos.md#aceptación-de-contrato) | B1–B3, F1–F2 |
| [AV-02B · Identidad del episodio](formularios/n2-escalamientos.md#aceptación-de-contrato) | B4–B7, B9, F3–F6 |

> Contrato N2. Incluí AV-02A, AV-02B en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/2026-12-15-etapa-n2-escalamientos.md. Completá K0 y K1. Comprobá en particular «A las 9 fijar el lunes, pasar al martes y volver al lunes». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

### Límites físicos de esta entrega

Los recordatorios viven en el núcleo y en páginas propias de ambos accesos. Reglas, agenda y simulador viven en Automations. Agregar registro del módulo, guía de retiro, recursos de módulo, descriptor de límites y pruebas de retiro sin incluir el recordatorio.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `Domain/Notifications/PersonalReminder.cs` · Separar recordatorio personal y laboral. Calcular reemplazo por identidad de ocurrencia con referencia tipada | `Domain/Authorization/Role.cs` · `EscalationPersonalReminderTests.cs` → A → B → A ejecuta la última y nunca las anteriores |
| Pendiente · B2 (R) | B1 | `Application/Services/Notifications/ReminderService.cs` · Validar zona, propietario, período, fecha y origen. Registrar materialización en ReminderDueService sin importar Automations | `Application/Modules/Forms/Services/FormApprovalService.cs` · `EscalationReminderServiceTests.cs` → Sin licencia hay recordatorio y una sola entrada por vencimiento |
| Pendiente · B3 (R) | B2 | `Infrastructure/BackgroundJobs/ReminderDueJob.cs` · Descubrir espacios con fecha vencida y materializar trabajo por lote, sin ejecutar transporte remoto | `Application/Modules/Forms/Services/FormApprovalsNotificationSource.cs` · `EscalationReminderDueJobTests.cs` → Un espacio activo entre cientos inactivos y dos copias |
| Pendiente · B4 (R) | B3 | `Domain/Automations/AutomationRule.cs` · Versionar borrador, firma, transición, episodio y paso diferido. Mantener solo un activo por firma | `Domain/Authorization/Role.cs` · `EscalationAutomationRuleTests.cs` → Dos altas iguales compiten y una se rechaza |
| Pendiente · B5 (R) | B4 | `Application/Modules/Automations/Services/AutomationRuleService.cs` · Registrar módulo, feature, permisos y topes efectivos. Separar simulador puro y activación con autorización del origen | `Application/Modules/Forms/Services/FormApprovalService.cs` · `EscalationAutomationRuleServiceTests.cs` → Simular no escribe, guardar por writer no activa |
| Pendiente · B6 (R) | B5 | `Application/Modules/Forms/Services/FormApprovalsNotificationSource.cs` · Implementar puerto de vigencia y guardado de la apertura en Forms. Compartir orden de locks y exclusión de autor | `Application/Modules/Forms/Services/FormApprovalService.cs` · `EscalationFormApprovalsNotificationSourceTests.cs` → Decisión concurrente, corrección, ausencia de rol y exclusión de quien solicita |
| Pendiente · B7 (R) | B6 | `Application/Modules/Automations/Services/EscalationService.cs` · Resolver candidatos por página y producir intención única, interrumpir en pausa o baja. Implementar agenda autorizada por lector | `Application/Modules/Forms/Services/FormApprovalService.cs` · `EscalationServiceTests.cs` → Reintento tras media página sin duplicar candidatos ya resueltos |
| Pendiente · B8 (R) | B7 | `Infrastructure/Modules/Automations/AutomationsInfrastructureModule.cs` · Registrar cola, consumidor de turnos, ItemTypes y DI removible. Separar proyecto de transporte del reloj de negocio | `Application/Modules/Forms/Services/FormApprovalsNotificationSource.cs` · `EscalationAutomationsInfrastructureModuleTests.cs` → 600 contra uno, Redis caído, retiro con base vacía y acceso al núcleo |
| Pendiente · B9 (R) | B8 | `Infrastructure/Modules/Automations/Persistence/Configurations/EscalationConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `EscalationMigrationTests.cs` → Solo la identidad final genera la novedad |
| Pendiente · B10 (R) | B9 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/EscalationIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `EscalationIsolationTests.cs` → Recordatorio funciona y el módulo responde 404 |
| Pendiente · B11 (R) | B10 | `Application/Modules/Automations/Services/EscalationReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `EscalationCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

**Datos bajo control de la migración.** `PersonalReminders`, `MemberReminders`, `AutomationRules`, `AutomationRuleRevisions`, `AutomationScheduledSteps`. La primera tarea que use una tabla introduce su mapeo y lector mínimo en la misma unidad compilable. La tarea de persistencia integra las configuraciones, revisa el inventario de tablas, ejecuta la migración y compara el snapshot. Registrar sujetos en la exportación y el cierre y comprobar la purga también en organizaciones suspendidas.

**Trabajo con carga.** Separar turnos del núcleo y del módulo. Reclamar lotes por destino, guardar cursor de expansión y resolver roles por página. Sin recorrido ciego de organizaciones.

**Paso entre versiones.** Probar la instalación sin reglas y con una aprobación abierta anterior al alta. Sembrar solo el catálogo y los límites en pantalla. Activar para episodios posteriores. Al retirar Automations invalidar su agenda, mantener los recordatorios y ejecutar la guía de retiro con base vacía.

> Back N2. Seguí docs/plans/2026-12-15-etapa-n2-escalamientos.md con el contrato cerrado. Ejecutá B1 a B11 en orden. Hacé fallar el caso «Vencer la espera», implementá y comprobá «Supresión explícita y ninguna derivación al autor». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

Referencia real para estructura y estados en `src/modules/forms/pages/FormRulesPage.tsx`. El detalle funcional de cada fila está en [Pantallas](formularios/n2-escalamientos.md#pantallas). Usar la estructura del propietario, clientes en `api/`, códigos en `errors.ts`, textos es/en y carga diferida de páginas. Compartir en `shared/` únicamente presentación y contratos neutrales.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| Pendiente · F1 (R) | K1 | `NT-Recordatorios` · `V3B-Recordatorios` → `src/shared/notifications/components/ReminderList.tsx` | `ReminderList.test.tsx` · En teléfono agrupar por fecha civil con más resultados al final. Al vencer durante una edición cerrar el editor con el estado actual sin crear otra ocurrencia. |
| Pendiente · F2 (R) | F1 | `NT-Recordatorio` · `V3B-Recordatorio` → `src/shared/notifications/components/ReminderEditor.tsx` | `ReminderEditor.test.tsx` · En teléfono usar controles de fecha del sistema. Fecha pasada, hora inexistente, recurso revocado y doble toque tienen explicación y salida. Mostrar la corrección por cambio horario antes de guardar. |
| Pendiente · F3 (R) | F2 | `NT-Reglas` · `V3B-Reglas` → `src/modules/automations/pages/AutomationRulesPage.tsx` | `AutomationRulesPage.test.tsx` · Sin módulo se retira la navegación. En teléfono distinguir el estado activo del borrador. Pausar exige leer el efecto sobre el trabajo recuperable. |
| Pendiente · F4 (R) | F3 | `NT-Regla` · `V3B-Regla` → `src/modules/automations/pages/AutomationRuleEditorPage.tsx` | `AutomationRuleEditorPage.test.tsx` · En móvil una decisión por sección. Duplicado abre la definición accesible. Si falta el rol, impedir activación y permitir corregir. No revelar miembros. |
| Pendiente · F5 (R) | F4 | `NT-Simulacion` · `V3B-Simulacion` → `src/modules/automations/pages/AutomationPreviewPage.tsx` | `AutomationPreviewPage.test.tsx` · En móvil lista vertical. Revocar el caso durante la vista y eliminar los datos. Volver al editor sin producir entradas, cuota de envío ni auditoría de entrega. |
| Pendiente · F6 (R) | F5 | `NT-Agenda` · `V3B-Agenda` → `src/modules/automations/pages/AutomationSchedulePage.tsx` | `AutomationSchedulePage.test.tsx` · En móvil fecha y estado primero. Mostrar atraso, cancelación por corrección y cambio de revisión. La agenda vacía explica si nunca hubo un caso elegible. |

Al completar el primer componente de cada acceso, enlazar la ruta del dueño, consulta, permisos, retorno y caché. Las escenas compartidas se montan en los contenedores de `src/areas/personal/notifications/pages/` y `src/areas/business/notifications/pages/` según su acceso, con pruebas por separado. No cargar páginas de módulos desde layouts. El adaptador de acción se incorpora con su formulario, siguiendo `src/areas/business/roles/assistantActions.ts`.

> Front N2. Tomá docs/plans/2026-12-15-etapa-n2-escalamientos.md. Con K1 cerrado, resolvé F1 a F6 con los estados descritos en la spec. Mostrá cómo se verifica «Programar recordatorio como persona y miembro. Crear regla en Delta, simular, pausar y reactivar. Usar Bosque sin módulo y repetir al retirar físicamente Automations. La difusión simple y Forms continúan disponibles.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

NT-Recordatorio prepara operaciones propias. NT-Regla permite writer sobre el borrador apagado. NT-Simulacion usa org_automation_preview y el origen autoriza la muestra. org_automation_rules y org_automation_schedule consultan estado. Dataset automation_schedule por estado, tipo y día con cantidad de ocurrencias. Activar, pausar y reanudar conservan intervención humana.

Guardados que se prueban con una propuesta tipada por acceso y recurso, cada uno con su versión separada.

- `personalreminders.create@1` → `POST /api/me/notifications/reminders`
- `personalreminders.edit@1` → `PUT /api/me/notifications/reminders/{id}`
- `personalreminders.remove@1` → `DELETE /api/me/notifications/reminders/{id}`
- `rules.create@1` → `POST /api/organization/automations/rules`
- `rules.edit@1` → `PUT /api/organization/automations/rules/{id}`
- `rules.remove@1` → `DELETE /api/organization/automations/rules/{id}`

Para `personalreminders.create@1`, `personalreminders.edit@1` y `personalreminders.remove@1` registrar la fuente de propuestas en `Application/Services/Notifications/` y el adaptador personal junto al formulario del núcleo. Con Asistente instalado, retirar físicamente Automations y verificar registro, propuesta, edición y guardado sobre un origen vigente. Rechazar el recurso revocado. Las filas personales A quedan fuera de descubrimiento y de llamada directa por MCP. Mantener las filas Business propias H exclusivamente humanas. Ver AV-02A.

Para las propuestas de reglas del módulo usar `Application/Modules/Automations/Services/EscalationActionSource.cs` siguiendo `Application/Services/Roles/RoleActionSource.cs`. Implementar los writers dentro de `Api/Modules/Automations/` por recurso, con `Api/Modules/Forms/FormCatalogMcpWriter.cs` de referencia. Comparar el digest del pedido y reautorizar al reanudar.

Comparar lecturas con `RoleReadSource.cs` y datasets con `FormCatalogDatasetSource.cs`. Declarar filtros en la consulta base, dimensiones y medidas tipadas. Revisar `McpDocumentationTests`, `AssistantActionDeclarationTests` y `CapabilityCoverageTests`. Las rutas H de la spec llevan razón humana y exclusión comprobada sin elevar el máximo histórico.

## Revisión y cierre

**Retiro de Automatizaciones y campañas.** Usar TenantId del espacio Personal con el turno registrado y guardar propietario en la fila. Reservar Lane a definiciones que lo declaren. La espera por hora no ocupa hilo ni conexión. Calendario descubre vencimientos. El rescate técnico depende de la familia de transporte. Cruzar con el [backlog](../backlog.md) y las [reglas de verificación](2026-12-15-notificaciones-verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, bandeja y fuentes de Forms, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n2-escalamientos

Cruzar AV-02A, AV-02B con los resultados de los dos carriles y el [criterio común de aceptación](2026-12-15-notificaciones-verificacion.md#aceptación-por-etapa). En la copia del corte, reproducir el recorrido de usuario y la pérdida de autoridad o el fallo indicado en la spec. Verificar efectos persistidos y efectos ausentes.

Programar recordatorio como persona y miembro. Crear regla en Delta, simular, pausar y reactivar. Usar Bosque sin módulo y repetir al retirar físicamente Automations. La difusión simple y Forms continúan disponibles.

Crear recordatorio A → B → A. Decidir antes, durante y después del plazo. Corregir el formulario, quitar el rol y retirar el módulo. Encolar 600 ítems frente a uno de otra organización con Redis caído. Confirmar que recordar sigue funcionando sin el módulo.

En el front, `scripts/test-e2e-real-n2.mjs` recorre los casos de [Cómo se cierra](formularios/n2-escalamientos.md#cómo-se-cierra). `scripts/recorrido-usuario-n2.mjs` y `docs/design/recorridos/n2-escalamientos.json` conservan identidad inicial, regreso y resultado. `scripts/galeria-etapa-n2.mjs` contrasta `NT-Recordatorios`, `NT-Recordatorio`, `NT-Reglas`, `NT-Regla`, `NT-Simulacion`, `NT-Agenda` y variantes móviles como antecedentes. La referencia visual definitiva es `V3B-Recordatorios`, `V3B-Recordatorio`, `V3B-Reglas`, `V3B-Regla`, `V3B-Simulacion`, `V3B-Agenda` con sus pares `M-` en las cuatro marcas. Cubrir 1440, 390 y 320, con control del quiebre a 768. Verificar contrato y E2E una vez en la copia del corte. Proveedores reales solo con autorización explícita.

## Relación con otras etapas

- **Usa de las anteriores.** [N1](2026-12-15-etapa-n1-bandeja.md) · Lectura propia en dos accesos, ciclo de membresía y actualización desde otra copia.
- **Deja para las siguientes.** El núcleo recuerda sin suscripción. Automations escalona una sola vez la tarea de aprobación todavía abierta. Consumidores directos [N3](2026-12-15-etapa-n3-correo.md).

## Cambios al contrato

## Para decidir

Las [siete decisiones de producto](2026-12-15-notificaciones.md#decisiones-y-alcance) están confirmadas. La validación visual pertenece al lienzo de esta tanda.

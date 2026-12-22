# N4 · Políticas, plantillas y aprobaciones

_Fecha de origen · 2026-12-15_

**Estado:** pendiente · [V3C aprobada · 15–22](../../diseno/n4-n6.md) · [Programa](../../plan-maestro.md) · [Criterios de corrección](../../trazabilidad.md)

**Spec:** [Spec de n4 politicas](spec.md)

**Resultado exigido.** Política efectiva, contenido revisado, doble control y simulación aislada utilizables por comunicados y campañas.

**Escenario de entrega.** Una empresa con una sola administradora puede confirmar dentro de su límite. Para un alcance superior queda pendiente hasta que exista evidencia admisible o alguien independiente. Se rechaza y sigue vigente la anterior.

## Forma de trabajo

[Conductor](../../../../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `Application/Services/Platform/PlatformSettingsService.cs`
- `Api/Authorization/RecentPlatformProof.cs`
- `Application/Services/Platform/PlatformActionGuard.cs`
- `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Assistant/VersionedContractTests.cs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

N3 aporta propósito, presupuesto y perfil operacional. Confirmar permisos individuales de Plataforma, roles de organización y procedencia de cualquier prueba de identidad Business. RecentPlatformProof permanece exclusivo de operadores. Sin evidencia empresarial compatible, el modo propio de alto riesgo queda indisponible y se exige revisión independiente.

- Contrastar el caso «Una empresa con una sola administradora puede confirmar dentro de su límite. Para un alcance superior queda pendiente hasta que exista evidencia admisible o alguien independiente.» con las fuentes, los [datos y la conducta](spec.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Cotejar con el [pedido de Diseño](../../diseno/general.md) los 8 elementos de esta tanda y sus pares en teléfono. Comprobar el tablero aprobado, estado alternativo y regreso desde cada enlace. Solo se programa la pantalla aprobada.
- **Riesgo a resolver.** Sellar contenido, audiencia, reglas referenciadas, dominio, costo, moneda, vigencia, canal y versión de política. Comparar contra lo efectivamente mostrado. Rechazar mutaciones indirectas. El autor no se convierte en revisor por cambiar de rol.

### K1 · Espera K0 (R) · pendiente

Publicar las **46 operaciones** del [contrato de la spec](spec.md#contrato). La [base común](../../contratos.md) fija tipos, cuotas, privacidad, headers y errores. La siguiente tabla separa las familias de controllers. Dividir cada familia por recurso cuando cambie el permiso o la capacidad.

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Controllers/Platform/PlatformNoticeGovernanceController.cs` | 17 · `platform.notifications.read`, `platform.notifications.manage`, `platform.notifications.approve` | Operador individual, evidencia y motivo donde corresponda. Sin entrar a una organización desde la transacción. |
| `Api/Modules/Automations/Controllers/BusinessNoticeGovernanceController.cs` | 19 · `automations.read`, `automations.manage`, `automations.approve` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Modules/Automations/Controllers/BusinessOneTimeNoticeController.cs` | 8 · `automations.read`, `automations.manage` | Nueva audiencia requiere nueva revisión. El borrador no despacha. |
| `Api/Controllers/Account/MemberOneTimeNoticeController.cs` | 2 · `propio` | Exigir destinatario, empresa cuando corresponda y período activos. Lectura y acuse de avisos recibidos siguen disponibles al retirar Automations. |

Los contratos van en la carpeta hermana `Contracts` del dueño, por recurso y verbo. Formar `NoticeGovernanceContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. Comparar con `Api/Controllers/Account/NotificationsController.cs` y `Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs`. Generar OpenAPI y ejecutar `npm run contracts` en el front. La primera prueba de aceptación debe distinguir este resultado concreto. **Se rechaza y sigue vigente la anterior.**

#### Contrato y casos dirigidos

En B1–B4 fijar la clave completa en lectura, edición y aplicación. B7 y B8 sellan transición y versión efectiva. El front envía la misma combinación que mostró y exige nueva lectura tras conflicto. B9 prueba plantillas y reglas con muestras, sin depender de campañas futuras.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-04A · Política exacta](spec.md#aceptación-de-contrato) | B1–B4, B7–B8, F1–F2 |
| [AV-04B · Confirmación y autoría](spec.md#aceptación-de-contrato) | B2, B5–B9, F4–F8 |
| [AV-04C · Aviso interno y aprobación](spec.md#aceptación-de-contrato) | B5–B9, B13–B14, F6–F9 |

> Contrato N4. Incluí AV-04A, AV-04B, AV-04C en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/notificaciones/etapas/n04-politicas/plan.md. Completá K0 y K1. Comprobá en particular «Mínimo independiente de Plataforma». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

### Límites físicos de esta entrega

Separar políticas, plantillas y aprobaciones institucionales de las definiciones de organización. Solo compartir invariantes y esquemas de campos neutrales. Los recursos de sistema conservan paridad. El texto empresarial nunca se incluye en resx del núcleo.

**Alcance del 20/12 · AV-04C.** B5–B9, B13–B14, F6–F9 cubren el caso de la spec en contrato, implementación y prueba dirigida. D6. Escribir desde el Centro o un recurso. Elegir destinatarios autorizados, campana o correo, momento, zona y acuse. El contenido usa texto localizado o plantilla por revisión. Incluir la selección en el sello de N4. Proteger los textos obligatorios de E10. Aplicar la [matriz por canal](../../creacion-asistida.md#matriz-de-operación-y-canal) y verificar el [transporte](../../entrega-programada.md) con el productor de esta fase.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `Domain/Automations/AutomationPolicy.cs` · Resolver restricciones por finalidad, canal, riesgo, costo y volumen acumulado. Denegar combinaciones sin regla aplicable | `Domain/Authorization/Role.cs` · `NoticeGovernanceAutomationPolicyTests.cs` → Dividir lotes no elude el mínimo de aprobación |
| Pendiente · B2 (R) | B1 | `Domain/Automations/AutomationApproval.cs` · Modelar decisión única, huella de dependencias, vigencia, autor y estados de devolución | `Domain/Authorization/Role.cs` · `NoticeGovernanceAutomationApprovalTests.cs` → Cambiar un campo indirecto invalida lo sellado |
| Pendiente · B3 (R) | B2 | `Application/Services/Platform/NoticePolicyService.cs` · Gestionar mínimos globales, motivo y SecurityEvent con prueba de Plataforma. Publicar generación | `Application/Services/Platform/PlatformSettingsService.cs` · `NoticeGovernanceNoticePolicyServiceTests.cs` → Reducción concurre con activación sin permitir una política local más débil |
| Pendiente · B4 (R) | B3 | `Application/Modules/Automations/Services/EffectivePolicyService.cs` · Calcular el efectivo contra la generación vigente y revalidar admisiones diferidas | `Application/Services/Platform/PlatformSettingsService.cs` · `NoticeGovernanceEffectivePolicyServiceTests.cs` → Falta de política o generación obsoleta detiene solo la combinación afectada |
| Pendiente · B5 (R) | B4 | `Application/Modules/Automations/Services/TemplateRevisionService.cs` · Validar idioma elegido, campos permitidos y destino registrado. Separar renderizador de datos ficticios y contenido real | `Application/Services/Platform/PlatformSettingsService.cs` · `NoticeGovernanceTemplateRevisionServiceTests.cs` → Una variable retirada bloquea la revisión y una variante voluntaria funciona |
| Pendiente · B6 (R) | B5 | `Application/Services/Platform/PlatformNoticeTemplateService.cs` · Mantener revisión institucional es/en y paridad tipada sin importar el módulo comercial | `Application/Services/Platform/PlatformSettingsService.cs` · `NoticeGovernancePlatformNoticeTemplateServiceTests.cs` → Traducción incompleta no publica y una actualización no edita lo aprobado |
| Pendiente · B7 (R) | B6 | `Application/Modules/Automations/Services/ApprovalService.cs` · Verificar identidad humana, revisión y prueba Business admitida o segunda persona. Releer permisos después del lock | `Application/Services/Platform/PlatformSettingsService.cs` · `NoticeGovernanceApprovalServiceTests.cs` → Sin revisor disponible ni evidencia suficiente permanece pendiente |
| Pendiente · B8 (R) | B7 | `Application/Services/Platform/PlatformNoticeApprovalService.cs` · Registrar `platform.notifications.approve` en el catálogo de Plataforma y los recursos es/en. Probar 403 con solo gestión. Aplicar doble control a operadores por permisos individuales y prueba reciente sobre esa revisión | `Application/Services/Platform/PlatformSettingsService.cs` · `NoticeGovernancePlatformNoticeApprovalServiceTests.cs` → Cambiar operador o caducar prueba antes de guardar obliga a revalidar |
| Pendiente · B9 (R) | B8 | `Infrastructure/Modules/Automations/SimulationSink.cs` · Aislar resultados del entorno de ensayo y rechazar un destino real en la composición de DI | `Api/Authorization/RecentPlatformProof.cs` · `NoticeGovernanceSimulationSinkTests.cs` → Aunque falte un adaptador simulado no se utiliza el de producción |
| Pendiente · B10 (R) | B9 | `Infrastructure/Modules/Automations/Persistence/Configurations/NoticeGovernanceConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `NoticeGovernanceMigrationTests.cs` → Se rechaza y sigue vigente la anterior |
| Pendiente · B11 (R) | B10 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/NoticeGovernanceIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `NoticeGovernanceIsolationTests.cs` → Cero solicitudes reales y resultados ficticios aislados |
| Pendiente · B12 (R) | B11 | `Application/Modules/Automations/Services/NoticeGovernanceReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `NoticeGovernanceCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |
| Pendiente · B13 (R) | B12 | `Application/Modules/Automations/Services/OneTimeNoticeService.cs` · Separar lectura y acuse personales en los servicios de N1 sin FeatureGate. Cubrir retiro con acuse pendiente. Guardar revisión, simular el alcance y validar sello, fecha y zona al programar por outbox. Cancelar el saldo reversible | `Application/Modules/Forms/Services/FormApprovalService.cs` · `OneTimeNoticeTests.cs` → Un cambio de destinatarios invalida la aprobación. El alta W repetida no envía |
| Pendiente · B14 (R) | B13 | `Application/Modules/Automations/Services/NoticeReceiptService.cs` · Resolver elegibilidad por ámbito, publicar proyecciones y separar lectura, entrega y acuse | `Application/Modules/Forms/Services/FormApprovalService.cs` · `NoticeReceiptTests.cs` → Una revocación retira el enlace. Dos acuses dejan un comprobante |

**Datos bajo control de la migración.** `PlatformNoticePolicies`, `AutomationPolicies`, `PlatformNoticeTemplates`, `AutomationTemplates`, `PlatformNoticeApprovals`, `AutomationApprovals`, `AutomationSimulationRuns`, `AutomationNotices`, `AutomationNoticeRecipients`. La primera tarea que use una tabla introduce su mapeo y lector mínimo en la misma unidad compilable. La tarea de persistencia integra las configuraciones, revisa el inventario de tablas, ejecuta la migración y compara el snapshot. Registrar sujetos en la exportación y el cierre y comprobar la purga también en organizaciones suspendidas.

**Trabajo con carga.** Resolver política efectiva por lote y generación. Indexar revisiones activas y no recalcular todas las organizaciones al editar un máximo.

**Paso entre versiones.** Sembrar categorías y bloquear las sin política. Migrar reglas internas a revisiones sin ampliar facultades. Informar las que requieran revisión y pausar solo las incompatibles. Al volver, mantener la política más restrictiva vigente.

> Back N4. Seguí docs/plans/notificaciones/etapas/n04-politicas/plan.md con el contrato cerrado. Ejecutá B1 a B14 en orden. Hacé fallar el caso «Intentar confirmar como revisor y luego usar otra cuenta elegible», implementá y comprobá «Solo la identidad distinta puede aprobar». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

**AV-04C · F6–F9.** Aplicar los [cambios de Diseño](../../diseno/general.md#avisos-puntuales-internos) y la [prueba de la spec](spec.md#aceptación-de-contrato) en las tareas indicadas. Aplicar [NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) en los pares indicados en [Pantallas](spec.md#pantallas) y conservar la base en lo demás.

Referencia real para estructura y estados en `src/areas/platform/settings/pages/PlatformSettingsPage.tsx`. El detalle funcional de cada fila está en [Pantallas](spec.md#pantallas). Usar la estructura del propietario, clientes en `api/`, códigos en `errors.ts`, textos es/en y carga diferida de páginas. Compartir en `shared/` únicamente presentación y contratos neutrales.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| Pendiente · F1 (R) | K1 | `Plat-NT-Politicas` · `V3C-Politicas` → `src/areas/platform/notifications/pages/PlatformNoticePoliciesPage.tsx` | `PlatformNoticePoliciesPage.test.tsx` · En móvil mostrar primero el valor efectivo. Rechazar huecos, solapamientos ambiguos y cambios sin motivo. Publicación concurrente fuerza comparación. |
| Pendiente · F2 (R) | F1 | `NT-Politicas` · `V3C-Controles` → `src/modules/automations/pages/LocalNoticePoliciesPage.tsx` | `LocalNoticePoliciesPage.test.tsx` · En móvil apilar los tres valores con rótulo. Una reducción de Plataforma muestra qué se detuvo sin reactivar lo anterior. |
| Pendiente · F3 (R) | F2 | `NT-Plantillas` · `V3C-Plantillas` → `src/modules/automations/pages/NoticeTemplatesPage.tsx` | `NoticeTemplatesPage.test.tsx` · En teléfono mantener idioma y revisión. No permitir borrar una revisión usada. Sin permiso de edición conservar lectura cuando corresponda. |
| Pendiente · F4 (R) | F3 | `NT-Plantilla` · `V3C-Plantilla` → `src/modules/automations/pages/NoticeTemplateEditorPage.tsx` | `NoticeTemplateEditorPage.test.tsx` · En móvil alternar edición y vista previa sin perder el texto. Campo retirado invalida la publicación. Sin variante requerida no emitir. No exigir dos traducciones al cliente. |
| Pendiente · F5 (R) | F4 | `Plat-NT-Plantillas` · `V3C-Servicio` → `src/areas/platform/notifications/pages/PlatformNoticeTemplatesPage.tsx` | `PlatformNoticeTemplatesPage.test.tsx` · En teléfono señalar idioma faltante sin duplicar formularios. Una categoría de identidad reservada no se ofrece en promociones. Falta de paridad bloquea publicación. |
| Pendiente · F6 (R) | F5 | `NT-Aprobaciones` · `V3C-Aprobaciones` → `src/modules/automations/pages/AutomationApprovalsPage.tsx` | `AutomationApprovalsPage.test.tsx` · Mostrar si se necesita prueba reciente, si es el mismo autor o si venció la revisión. En móvil fijar el resumen de costo antes de confirmar, sin ocultar diferencias. |
| Pendiente · F7 (R) | F6 | `Plat-NT-Aprobaciones` · `V3C-Operadores` → `src/areas/platform/notifications/pages/PlatformBulletinApprovalsPage.tsx` | `PlatformBulletinApprovalsPage.test.tsx` · En móvil explicar el bloqueo de identidad. Si se retira el permiso antes de aceptar, cerrar el detalle y no modificar la aprobación. |
| Pendiente · F8 (R) | F7 | `NT-Ensayo` · `V3C-Ensayo` → `src/modules/automations/pages/AutomationSandboxPage.tsx` | `AutomationSandboxPage.test.tsx` · En teléfono conservar la advertencia en cada paso. Un adaptador sin soporte de ensayo bloquea el escenario. Salir nunca convierte el ensayo en envío. |
| Pendiente · F9 (R) | F8 | [Avisos puntuales, Crear aviso y Seguimiento del aviso](../../diseno/general.md#avisos-puntuales-internos) → `src/modules/automations/pages/OneTimeNoticePage.tsx` | `OneTimeNoticePage.test.tsx` · Volver desde la ficha al listado filtrado. Probar revisión, exclusiones, costo y zona, acuse propio en 01, alta posterior en el rol, incertidumbre y cancelación parcial. Una copia nace sin audiencia ni despacho. |

Al completar el primer componente de cada acceso, enlazar la ruta del dueño, consulta, permisos, retorno y caché. Las escenas compartidas se montan en los contenedores de `src/areas/personal/notifications/pages/` y `src/areas/business/notifications/pages/` según su acceso, con pruebas por separado. No cargar páginas de módulos desde layouts. El adaptador de acción se incorpora con su formulario, siguiendo `src/areas/business/roles/assistantActions.ts`.

> Front N4. Tomá docs/plans/notificaciones/etapas/n04-politicas/plan.md. Con K1 cerrado, resolvé F1 a F9 con los estados descritos en la spec. Mostrá cómo se verifica «En dos sesiones comparar una revisión, retirar un permiso en la segunda, cambiar una variante asociada y confirmar el bloqueo. Repetir en Plataforma, como Business con riesgo bajo y con revisión independiente obligatoria.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

NT-Plantilla prepara un idioma por operación. org_automation_templates, org_automation_policy y dataset automation_approvals por estado y finalidad, sin texto, prueba ni autor. La simulación persistida es una orden humana, distinta de la vista previa de lectura. Políticas y aprobaciones tienen trámite propio. Las operaciones P quedan fuera del catálogo Business.

Guardados que se prueban con una propuesta tipada por acceso y recurso, cada uno con su versión separada.

- `templates.create@1` → `POST /api/organization/automations/templates`
- `templates.edit@1` → `PUT /api/organization/automations/templates/{id}`
- `templates.remove@1` → `DELETE /api/organization/automations/templates/{id}`
- `notices.create@1` → `POST /api/organization/automations/notices`
- `notices.edit@1` → `PUT /api/organization/automations/notices/{id}`

Comprobar cada writer en `AssistantActionDeclarationTests` y `CapabilityCoverageTests`, incluido el rechazo tras revocación.

Usar `Application/Modules/Automations/Services/NoticeGovernanceActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`. Implementar los writers dentro de `Api/Modules/Automations/` por recurso, con `Api/Modules/Forms/FormCatalogMcpWriter.cs` de referencia. Comparar el digest del pedido y reautorizar al reanudar.

Comparar lecturas con `RoleReadSource.cs` y datasets con `FormCatalogDatasetSource.cs`. Declarar filtros en la consulta base, dimensiones y medidas tipadas. Revisar `McpDocumentationTests`, `AssistantActionDeclarationTests` y `CapabilityCoverageTests`. Las rutas H de la spec llevan razón humana y exclusión comprobada sin elevar el máximo histórico.

## Revisión y cierre

**Aprobaciones y ediciones indirectas.** Sellar contenido, audiencia, reglas referenciadas, dominio, costo, moneda, vigencia, canal y versión de política. Comparar contra lo efectivamente mostrado. Rechazar mutaciones indirectas. El autor no se convierte en revisor por cambiar de rol. Cruzar con el [backlog](../../../../backlog.md) y las [reglas de verificación](../../verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, comunicaciones, remitentes y permisos, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n4-politicas

Cruzar AV-04A, AV-04B, AV-04C con los resultados de los dos carriles y el [criterio común de aceptación](../../verificacion.md#aceptación-por-etapa). En la copia del corte, reproducir el recorrido de usuario y la pérdida de autoridad o el fallo indicado en la spec. Verificar efectos persistidos y efectos ausentes.

En dos sesiones comparar una revisión, retirar un permiso en la segunda, cambiar una variante asociada y confirmar el bloqueo. Repetir en Plataforma, como Business con riesgo bajo y con revisión independiente obligatoria.

Intentar bajar el mínimo heredado. Aprobar desde otro rol de la misma identidad. Dos revisores compiten. Cambiar público tras aprobar. Quitar el permiso del revisor. Probar la versión anterior de una plantilla y desactivar un proveedor.

En el front, `scripts/test-e2e-real-n4.mjs` recorre los casos de [Cómo se cierra](spec.md#cómo-se-cierra). `scripts/recorrido-usuario-n4.mjs` y `docs/design/recorridos/n4-politicas.json` conservan identidad inicial, regreso y resultado. `scripts/galeria-etapa-n4.mjs` contrasta `Plat-NT-Politicas`, `NT-Politicas`, `NT-Plantillas`, `NT-Plantilla`, `Plat-NT-Plantillas`, `NT-Aprobaciones`, `Plat-NT-Aprobaciones`, `NT-Ensayo` y variantes móviles como antecedentes. La referencia visual definitiva es `V3C-Politicas`, `V3C-Controles`, `V3C-Plantillas`, `V3C-Plantilla`, `V3C-Servicio`, `V3C-Aprobaciones`, `V3C-Operadores`, `V3C-Ensayo` con sus pares `M-` en las cuatro marcas. Cubrir 1440, 390 y 320, con control del quiebre a 768. Verificar contrato y E2E una vez en la copia del corte. Proveedores reales solo con autorización explícita. En F9 sumar `NA-Revision`, `NA-Crear` y `NA-Seguimiento` y sus pares móviles. Probar búsqueda, programación con versión vigente y 409 si cambió.

## Relación con otras etapas

- **Usa de las anteriores.** [N3](../n03-correo/plan.md) · Aceptación idempotente por efecto, correo operativo separado de identidad y diagnóstico propio.
- **Deja para las siguientes.** Política efectiva, contenido revisado, doble control y simulación aislada utilizables por comunicados y campañas. Consumidores directos [N5](../n05-plataforma/plan.md), [N11](../n11-canales/plan.md).

## Cambios al contrato

## Para decidir

Producto cerrado según [NOT-048–054 y D1–D7](../../plan-maestro.md#decisiones-y-alcance). Las [ampliaciones visuales](../../diseno/general.md#ampliaciones-del-20-de-diciembre) conservan su propia validación. La validación visual pertenece al lienzo de esta tanda.

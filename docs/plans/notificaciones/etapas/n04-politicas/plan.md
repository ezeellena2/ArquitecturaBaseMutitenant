# N4 · Políticas, plantillas y aprobaciones

**Estado:** pendiente · escrito el 16/12/2026. Se rehace contra el código cuando le toque · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [N4 · Políticas, plantillas y aprobaciones](spec.md)

**Resultado exigido.** Política efectiva, contenido revisado, doble control y simulación aislada utilizables por comunicados y campañas.

## Antes de programarla

Comprobado contra esta spec el 26/12/2026, y sin resolver. Cada punto se cierra en K0.

- **Quien prepara no ve si se la devolvieron.** Las lecturas de aprobaciones piden el permiso de aprobar. Falta que el autor vea las suyas.
- **Lo que se aprueba no guarda la fecha ni a quiénes.** La solicitud guarda una huella, y ninguna tabla guarda lo que devolvió la vista previa (`impactRef`): quien aprueba no puede verlo, y al programar no se puede decir qué cambió.
- **Una política propuesta no se distingue de la vigente.** Las dos tablas tienen revisión y ninguna tiene estado.
- **Simular el impacto de una política no tiene ruta.** Está en la pantalla y no en el contrato.
- **Ninguna tarea registra `automations.approve`.**

## Contrato

### K0 · Lo que dejaron las etapas anteriores

Contrastar la spec con `main` y con lo que espera de verdad. Lo que cambió va a «Cambios al contrato».

### K1 · Espera K0

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Controllers/Platform/PlatformNoticeGovernanceController.cs` | 17 · `platform.notifications.read`, `platform.notifications.manage`, `platform.notifications.approve` | Operador individual, evidencia y motivo donde corresponda. Sin entrar a una organización desde la transacción. |
| `Api/Modules/Automations/Controllers/BusinessNoticeGovernanceController.cs` | 19 · `automations.read`, `automations.manage`, `automations.approve` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Modules/Automations/Controllers/BusinessOneTimeNoticeController.cs` | 8 · `automations.read`, `automations.manage` | Nueva audiencia requiere nueva revisión. El borrador no despacha. |
| `Api/Controllers/Account/MemberOneTimeNoticeController.cs` | 2 · `propio` | Exigir destinatario, empresa cuando corresponda y período activos. Lectura y acuse de avisos recibidos siguen disponibles al retirar Automations. |

Formar `NoticeGovernanceContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. **Se rechaza y sigue vigente la anterior.**

#### Contrato y casos dirigidos

En B1–B4 fijar la clave completa en lectura, edición y aplicación. B7 y B8 sellan transición y versión efectiva. El front envía la misma combinación que mostró y exige nueva lectura tras conflicto. B9 prueba plantillas y reglas con muestras, sin depender de campañas futuras.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-04A · Política exacta](spec.md#aceptación-de-contrato) | B1–B4, B7–B8, F1–F2 |
| [AV-04B · Confirmación y autoría](spec.md#aceptación-de-contrato) | B2, B5–B9, F4–F8 |
| [AV-04C · Aviso interno y aprobación](spec.md#aceptación-de-contrato) | B5–B9, B13–B14, F6–F9 |

### Límites físicos de esta entrega

Separar políticas, plantillas y aprobaciones institucionales de las definiciones de organización. Solo compartir invariantes y esquemas de campos neutrales. Los recursos de sistema conservan paridad. El texto empresarial nunca se incluye en resx del núcleo.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| B1 | K1 | `Domain/Automations/AutomationPolicy.cs` · Resolver restricciones por finalidad, canal, riesgo, costo y volumen acumulado. Denegar combinaciones sin regla aplicable | `Domain/Authorization/Role.cs` · `NoticeGovernanceAutomationPolicyTests.cs` → Dividir lotes no elude el mínimo de aprobación |
| B2 | B1 | `Domain/Automations/AutomationApproval.cs` · Modelar decisión única, huella de dependencias, vigencia, autor y estados de devolución | `Domain/Authorization/Role.cs` · `NoticeGovernanceAutomationApprovalTests.cs` → Cambiar un campo indirecto invalida lo sellado |
| B3 | B2 | `Application/Services/Platform/NoticePolicyService.cs` · Gestionar mínimos globales, motivo y SecurityEvent con prueba de Plataforma. Publicar generación | `Application/Services/Platform/PlatformSettingsService.cs` · `NoticeGovernanceNoticePolicyServiceTests.cs` → Reducción concurre con activación sin permitir una política local más débil |
| B4 | B3 | `Application/Modules/Automations/Services/EffectivePolicyService.cs` · Calcular el efectivo contra la generación vigente y revalidar admisiones diferidas | `Application/Services/Platform/PlatformSettingsService.cs` · `NoticeGovernanceEffectivePolicyServiceTests.cs` → Falta de política o generación obsoleta detiene solo la combinación afectada |
| B5 | B4 | `Application/Modules/Automations/Services/TemplateRevisionService.cs` · Validar idioma elegido, campos permitidos y destino registrado. Separar renderizador de datos ficticios y contenido real | `Application/Services/Platform/PlatformSettingsService.cs` · `NoticeGovernanceTemplateRevisionServiceTests.cs` → Una variable retirada bloquea la revisión y una variante voluntaria funciona |
| B6 | B5 | `Application/Services/Platform/PlatformNoticeTemplateService.cs` · Mantener revisión institucional es/en y paridad tipada sin importar el módulo comercial | `Application/Services/Platform/PlatformSettingsService.cs` · `NoticeGovernancePlatformNoticeTemplateServiceTests.cs` → Traducción incompleta no publica y una actualización no edita lo aprobado |
| B7 | B6 | `Application/Modules/Automations/Services/ApprovalService.cs` · Verificar identidad humana, revisión y prueba Business admitida o segunda persona. Releer permisos después del lock | `Application/Services/Platform/PlatformSettingsService.cs` · `NoticeGovernanceApprovalServiceTests.cs` → Sin revisor disponible ni evidencia suficiente permanece pendiente |
| B8 | B7 | `Application/Services/Platform/PlatformNoticeApprovalService.cs` · Registrar `platform.notifications.approve` en el catálogo de Plataforma y los recursos es/en. Probar 403 con solo gestión. Aplicar doble control a operadores por permisos individuales y prueba reciente sobre esa revisión | `Application/Services/Platform/PlatformSettingsService.cs` · `NoticeGovernancePlatformNoticeApprovalServiceTests.cs` → Cambiar operador o caducar prueba antes de guardar obliga a revalidar |
| B9 | B8 | `Infrastructure/Modules/Automations/SimulationSink.cs` · Aislar resultados del entorno de ensayo y rechazar un destino real en la composición de DI | `Api/Authorization/RecentPlatformProof.cs` · `NoticeGovernanceSimulationSinkTests.cs` → Aunque falte un adaptador simulado no se utiliza el de producción |
| B10 | B9 | `Infrastructure/Modules/Automations/Persistence/Configurations/NoticeGovernanceConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `NoticeGovernanceMigrationTests.cs` → Se rechaza y sigue vigente la anterior |
| B11 | B10 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/NoticeGovernanceIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `NoticeGovernanceIsolationTests.cs` → Cero solicitudes reales y resultados ficticios aislados |
| B12 | B11 | `Application/Modules/Automations/Services/NoticeGovernanceReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `NoticeGovernanceCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |
| B13 | B12 | `Application/Modules/Automations/Services/OneTimeNoticeService.cs` · Separar lectura y acuse personales en los servicios de N1 sin FeatureGate. Cubrir retiro con acuse pendiente. Guardar revisión, simular el alcance y validar sello, fecha y zona al programar por outbox. Cancelar el saldo reversible | `Application/Modules/Forms/Services/FormApprovalService.cs` · `OneTimeNoticeTests.cs` → Un cambio de destinatarios invalida la aprobación. El alta W repetida no envía |
| B14 | B13 | `Application/Modules/Automations/Services/NoticeReceiptService.cs` · Resolver elegibilidad por ámbito, publicar proyecciones y separar lectura, entrega y acuse | `Application/Modules/Forms/Services/FormApprovalService.cs` · `NoticeReceiptTests.cs` → Una revocación retira el enlace. Dos acuses dejan un comprobante |

## Front

Referencia real para estructura y estados en `src/areas/platform/settings/pages/PlatformSettingsPage.tsx`.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| F1 | K1 | `Plat-NT-Politicas` · `V3C-Politicas` → `src/areas/platform/notifications/pages/PlatformNoticePoliciesPage.tsx` | `PlatformNoticePoliciesPage.test.tsx` · En móvil mostrar primero el valor efectivo. Rechazar huecos, solapamientos ambiguos y cambios sin motivo. Publicación concurrente fuerza comparación. |
| F2 | F1 | `NT-Politicas` · `V3C-Controles` → `src/modules/automations/pages/LocalNoticePoliciesPage.tsx` | `LocalNoticePoliciesPage.test.tsx` · En móvil apilar los tres valores con rótulo. Una reducción de Plataforma muestra qué se detuvo sin reactivar lo anterior. |
| F3 | F2 | `NT-Plantillas` · `V3C-Plantillas` → `src/modules/automations/pages/NoticeTemplatesPage.tsx` | `NoticeTemplatesPage.test.tsx` · En teléfono mantener idioma y revisión. No permitir borrar una revisión usada. Sin permiso de edición conservar lectura cuando corresponda. |
| F4 | F3 | `NT-Plantilla` · `V3C-Plantilla` → `src/modules/automations/pages/NoticeTemplateEditorPage.tsx` | `NoticeTemplateEditorPage.test.tsx` · En móvil alternar edición y vista previa sin perder el texto. Campo retirado invalida la publicación. Sin variante requerida no emitir. No exigir dos traducciones al cliente. |
| F5 | F4 | `Plat-NT-Plantillas` · `V3C-Servicio` → `src/areas/platform/notifications/pages/PlatformNoticeTemplatesPage.tsx` | `PlatformNoticeTemplatesPage.test.tsx` · En teléfono señalar idioma faltante sin duplicar formularios. Una categoría de identidad reservada no se ofrece en promociones. Falta de paridad bloquea publicación. |
| F6 | F5 | `NT-Aprobaciones` · `V3C-Aprobaciones` → `src/modules/automations/pages/AutomationApprovalsPage.tsx` | `AutomationApprovalsPage.test.tsx` · Mostrar si se necesita prueba reciente, si es el mismo autor o si venció la revisión. En móvil fijar el resumen de costo antes de confirmar, sin ocultar diferencias. |
| F7 | F6 | `Plat-NT-Aprobaciones` · `V3C-Operadores` → `src/areas/platform/notifications/pages/PlatformBulletinApprovalsPage.tsx` | `PlatformBulletinApprovalsPage.test.tsx` · En móvil explicar el bloqueo de identidad. Si se retira el permiso antes de aceptar, cerrar el detalle y no modificar la aprobación. |
| F8 | F7 | `NT-Ensayo` · `V3C-Ensayo` → `src/modules/automations/pages/AutomationSandboxPage.tsx` | `AutomationSandboxPage.test.tsx` · En teléfono conservar la advertencia en cada paso. Un adaptador sin soporte de ensayo bloquea el escenario. Salir nunca convierte el ensayo en envío. |
| F9 | F8 | [Avisos puntuales, Crear aviso y Seguimiento del aviso](spec.md#pantallas) → `src/modules/automations/pages/OneTimeNoticePage.tsx` | `OneTimeNoticePage.test.tsx` · Volver desde la ficha al listado filtrado. Probar revisión, exclusiones, costo y zona, acuse propio en 01, alta posterior en el rol, incertidumbre y cancelación parcial. Una copia nace sin audiencia ni despacho. |

## IA, reportes y MCP de la etapa

- `templates.create@1` → `POST /api/organization/automations/templates`
- `templates.edit@1` → `PUT /api/organization/automations/templates/{id}`
- `templates.remove@1` → `DELETE /api/organization/automations/templates/{id}`
- `notices.create@1` → `POST /api/organization/automations/notices`
- `notices.edit@1` → `PUT /api/organization/automations/notices/{id}`

Comprobar cada writer en `AssistantActionDeclarationTests` y `CapabilityCoverageTests`, incluido el rechazo tras revocación.

Usar `Application/Modules/Automations/Services/NoticeGovernanceActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`.

## Verificación de la etapa n4-politicas

En dos sesiones comparar una revisión, retirar un permiso en la segunda, cambiar una variante asociada y confirmar el bloqueo. Repetir en Plataforma, como Business con riesgo bajo y con revisión independiente obligatoria.

Dos revisores compiten.

`scripts/galeria-etapa-n4.mjs` contrasta `Plat-NT-Politicas`, `NT-Politicas`, `NT-Plantillas`, `NT-Plantilla`, `Plat-NT-Plantillas`, `NT-Aprobaciones`, `Plat-NT-Aprobaciones`, `NT-Ensayo` y variantes móviles como antecedentes. La referencia visual definitiva es `V3C-Politicas`, `V3C-Controles`, `V3C-Plantillas`, `V3C-Plantilla`, `V3C-Servicio`, `V3C-Aprobaciones`, `V3C-Operadores`, `V3C-Ensayo` con sus pares `M-` en las cuatro marcas. En F9 sumar `NA-Revision`, `NA-Crear` y `NA-Seguimiento` y sus pares móviles. Probar búsqueda, programación con versión vigente y 409 si cambió.

## Relación con otras etapas

- **Espera de verdad:** [N2](../n02-escalamientos/plan.md) B, por el módulo y las reglas. Solo la parte de correo, [N3](../n03-correo/plan.md).
- **Deja:** Política efectiva, contenido revisado, doble control y simulación aislada utilizables por comunicados y campañas.

## Cambios al contrato

Vacía.

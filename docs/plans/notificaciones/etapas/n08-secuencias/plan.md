# N8 · Catálogo de eventos, empresas y secuencias

**Estado:** pendiente · escrito el 16/12/2026. Se rehace contra el código cuando le toque · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [N8 · Catálogo de eventos, empresas y secuencias](spec.md) · [Armador y orígenes](spec-parte-armador-y-origenes.md)

**Resultado exigido.** Orígenes registrados, calendario, secuencia finita, seguimiento por objeto y variante de empresa con autoridad declarada.

## Contrato

### K0 · Lo que dejaron las etapas anteriores

Contrastar la spec con `main` y con lo que espera de verdad. Lo que cambió va a «Cambios al contrato».

### K1 · Espera K0

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessAutomationSequenceController.cs` | 10 · `automations.read`, `automations.manage` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Modules/Automations/Controllers/CompanyAutomationSequenceController.cs` | 11 · `company.automations.read`, `company.automations.manage` | Comparar empresa ajena, permiso específico, cualquier empresa y delegación revocada. |
| `Api/Controllers/Account/PersonalAutomationSequenceController.cs` | 2 · `propio` | Un usuario con dos accesos conserva el estado personal. |
| `Api/Controllers/Account/BusinessSelfAutomationSequenceController.cs` | 2 · `propio` | Miembro activo sin rol de administración y credencial sin persona. |
| `Api/Modules/Automations/Controllers/CompanyOneTimeNoticeController.cs` | 8 · `company.automations.read`, `company.automations.manage` | Nueva audiencia requiere nueva revisión. El borrador no despacha. |

Formar `AutomationSequenceContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. **Ningún dato de Sur en listado, herramientas ni reporte.**

#### Contrato y casos dirigidos

B1 y B8 evolucionan el esquema de revisiones simples con lectura compatible. B4 crea el borrador de origen por el servicio del módulo y B10 añade la acción y writer originrules.create@1. F1 usa el editor de F2 y su adaptador. Probar el contrato anterior antes de habilitar el nuevo tipo.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-08A · Alta general y compatibilidad](spec.md#aceptación-de-contrato) | B1–B5, B8, B10, F1–F4 |
| [AV-08B · Seguimiento y calendario](spec.md#aceptación-de-contrato) | B2, B5–B7, F3–F6 |
| [AV-08C · Secuencia, coincidencias y empresa](spec.md#aceptación-de-contrato) | B1–B5, B7–B11, F1–F5, F7 |

### Límites físicos de esta entrega

Forms conserva cálculo y ACL de respuesta y catálogo. Calendario y secuencia viven en Automations. La preferencia por objeto pertenece al núcleo. Las rutas de empresa separan autorización empresarial y de organización.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| B1 | K1 | `Domain/Automations/AutomationSequence.cs` · Validar nodos, tipos, saltos, salidas, ciclos entre reglas y límites configurados. Prohibir causalidad por el propio envío | `Domain/Authorization/Role.cs` · `AutomationSequenceTests.cs` → Ciclo transitivo inválido y escalamiento finito válido |
| B2 | B1 | `Domain/Automations/AutomationCalendar.cs` · Combinar semana civil, fin de mes, feriados y silencio. Aceptar ventana flexible solo si se autorizó | `Domain/Authorization/Role.cs` · `AutomationSequenceAutomationCalendarTests.cs` → Mes corto y cambio de hora dan una sola ocurrencia |
| B3 | B2 | `Application/Modules/Forms/Services/FormCatalogService.cs` · Publicar cambios relevantes de opciones por clave estable y lote. Incorporar hechos autorizados de documento sin trasladar cálculos | `Application/Modules/Forms/Services/FormCatalogService.cs` · `AutomationSequenceFormCatalogServiceTests.cs` → Renombrar, retirar, importar y repetir sin disparo espurio |
| B4 | B3 | `Application/Modules/Automations/Services/AutomationOriginService.cs` · Construir catálogo versionado y resolver campos y permisos por lote. Delegación exclusiva en hechos empresariales | `Application/Modules/Forms/Services/FormCatalogService.cs` · `AutomationSequenceAutomationOriginServiceTests.cs` → Omitir filtro no amplía la empresa permitida |
| B5 | B4 | `Application/Modules/Automations/Services/TimelineService.cs` · En K1 situar el evaluador puro de condiciones y próxima fecha en `Domain/Notifications/`, ajeno al módulo. Usarlo en simulación y ejecución desde N8 y N12. Probar N12 sin Automations. Resolver evidencia de interacción por tipo | `Application/Modules/Forms/Services/FormCatalogService.cs` · `AutomationSequenceTimelineServiceTests.cs` → Lectura desconocida o canal sin recibo no satisface no leído |
| B6 | B5 | `Application/Services/Notifications/NoticeFollowService.cs` · Aplicar elección por objeto, prioridad de baja y retiro al terminar relación | `Application/Modules/Forms/Services/FormCatalogService.cs` · `AutomationSequenceNoticeFollowServiceTests.cs` → Silenciar un ticket no cancela un tema institucional obligatorio. AV-08B aplica el [contrato de canal opcional](spec.md#seguimiento-por-canal) para leer, guardar y restablecer por recurso y versión, incluida la escritura concurrente. |
| B7 | B6 | `Infrastructure/Modules/Automations/Persistence/Readers/SequenceDueReader.cs` · Resolver por referencia el paso vigente sin barrer pendientes. Programar el siguiente en outbox con generación de episodio | `Infrastructure/Persistence/Readers/RoleReader.cs` · `AutomationSequenceSequenceDueReaderTests.cs` → Dos réplicas y edición simultánea conservan una sola transición |
| B8 | B7 | `Infrastructure/Modules/Automations/Persistence/Configurations/AutomationSequenceConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `AutomationSequenceMigrationTests.cs` → Ningún dato de Sur en listado, herramientas ni reporte |
| B9 | B8 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/AutomationSequenceIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `AutomationSequenceIsolationTests.cs` → Se conserva período confirmado y se cancelan pasos obsoletos |
| B10 | B9 | `Application/Modules/Automations/Services/AutomationSequenceReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `AutomationSequenceCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |
| B11 | B10 | `Application/Modules/Automations/Services/CompanyNoticeService.cs` · Extender D6 por permiso empresarial sobre el servicio N4 y comprobar D5 y D7 al despachar | `Application/Modules/Forms/Services/FormApprovalService.cs` · `CompanyNoticeTests.cs` → Retirar Norte no habilita Sur. Sin reenvío de un efecto cubierto |

## Front

Referencia real para estructura y estados en `src/modules/forms/pages/CatalogsPage.tsx`.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| F1 | K1 | `NT-Origenes` · `V3D-Origenes` → `src/modules/automations/pages/AutomationOriginsPage.tsx` | `AutomationOriginsPage.test.tsx` · En teléfono describir el evento en lenguaje de negocio. Un módulo apagado retira sus orígenes y deja la revisión dependiente pausada. |
| F2 | F1 | `NT-Secuencia` · `V3D-Secuencia` → `src/modules/automations/pages/AutomationSequencePage.tsx` | `AutomationSequencePage.test.tsx` · En móvil un paso por tarjeta numerada. Mostrar ramas sin salida, referencias cruzadas y ciclo directo antes de publicar. Desconocido no equivale a no leído. |
| F3 | F2 | `NT-Calendario` · `V3D-Calendario` → `src/modules/automations/pages/AutomationCalendarPage.tsx` | `AutomationCalendarPage.test.tsx` · En teléfono agenda cronológica. Ver hora faltante o repetida y día sin disponibilidad. Un cambio genera nueva revisión y no resucita períodos ejecutados. En 41, el 07/11/2027 a la 01:30 de Nueva York, mostrar una sola ejecución a las 05:30 UTC y la omisión de las 06:30 UTC. |
| F4 | F3 | `NT-Simulacion-Temporal` · `V3D-Simulacion` → `src/modules/automations/pages/TimelinePreviewPage.tsx` | `TimelinePreviewPage.test.tsx` · En teléfono lista vertical antes y después. Nunca enviar ni avanzar el cursor. Un cambio de permisos elimina la muestra. |
| F5 | F4 | `NT-Empresa` · `V3D-Empresa` → `src/modules/automations/pages/CompanyAutomationsPage.tsx` | `CompanyAutomationsPage.test.tsx` · En teléfono confirmar contexto al cambiar de empresa. Una asignación revocada limpia la lista. Sin autoridad empresarial no aparece la delegación. |
| F6 | F5 | `NT-Seguimiento` · `V3D-Seguimiento` → `src/shared/notifications/components/ObjectFollowing.tsx` | `ObjectFollowing.test.tsx` · En teléfono acción en menú del recurso. El silencio no bloquea comunicaciones obligatorias. Al retirar acceso desaparece la referencia y se cancela lo recuperable. En 44, silenciar el correo de S-082, recargar y comprobar campana, S-083, obligatorios y restablecimiento. |
| F7 | F6 | [Variantes de las tres vistas de N4](../n04-politicas/spec.md#pantallas) → `src/modules/automations/pages/CompanyNoticePage.tsx` | `CompanyNoticePage.test.tsx` · Compartir lista, editor y seguimiento de N4. Cambiar de empresa durante la simulación, invalidar la muestra y no filtrar datos al volver. Probar retirada de acceso y acuse propio. |

## IA, reportes y MCP de la etapa

- `companyrules.create@1` → `POST /api/companies/{companyId}/automations/rules`
- `companyrules.edit@1` → `PUT /api/companies/{companyId}/automations/rules/{id}`
- `companyrules.remove@1` → `DELETE /api/companies/{companyId}/automations/rules/{id}`
- `personalfollows.edit@1` → `PUT /api/me/notifications/follows/{id}`
- `originrules.create@1` → `POST /api/organization/automations/origins/{sourceRef}/rules`
- `companynotices.create@1` → `POST /api/companies/{companyId}/automations/notices`
- `companynotices.edit@1` → `PUT /api/companies/{companyId}/automations/notices/{id}`

Comprobar cada writer en `AssistantActionDeclarationTests` y `CapabilityCoverageTests`, incluido el rechazo tras revocación.

Para `personalfollows.edit@1` registrar la fuente de propuestas en `Application/Services/Notifications/` y el adaptador personal junto al formulario del núcleo. Con Asistente instalado, retirar físicamente Automations y verificar registro, propuesta, edición y guardado sobre un origen vigente. Rechazar el recurso revocado. Las filas personales A quedan fuera de descubrimiento y de llamada directa por MCP. Mantener las filas Business propias H exclusivamente humanas. Ver AV-08B.

Para las propuestas de reglas del módulo usar `Application/Modules/Automations/Services/AutomationSequenceActionSource.cs` siguiendo `Application/Services/Roles/RoleActionSource.cs`.

## Verificación de la etapa n8-secuencias

En Norte editar un calendario y simular una secuencia. En Sur intentar abrirla. Repetir el caso al quitar permiso específico, al conservar AnyCompany y al reasignar el caso. Confirmar que la opción de catálogo usa ID estable.

`scripts/galeria-etapa-n8.mjs` contrasta `NT-Origenes`, `NT-Secuencia`, `NT-Calendario`, `NT-Simulacion-Temporal`, `NT-Empresa`, `NT-Seguimiento` y variantes móviles como antecedentes. La referencia visual definitiva es `V3D-Origenes`, `V3D-Secuencia`, `V3D-Calendario`, `V3D-Simulacion`, `V3D-Empresa`, `V3D-Seguimiento` con sus pares `M-` en las cuatro marcas. En F7 incluir `NA-Revision`, `NA-Crear` y `NA-Seguimiento` con pares móviles y dos empresas. En `NA-Condiciones` respetar el cálculo único del horario repetido sin selector de ocurrencia.

## Relación con otras etapas

- **Espera de verdad:** [N4](../n04-politicas/plan.md), por la aprobación, sobre las reglas de [N2](../n02-escalamientos/plan.md) B. WhatsApp es un canal más de un paso: no lo espera.
- **Deja:** Orígenes registrados, calendario, secuencia finita, seguimiento por objeto y variante de empresa con autoridad declarada.

## Cambios al contrato

Vacía.

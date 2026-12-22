# N8 · Catálogo de eventos, empresas y secuencias

_Fecha de origen · 2026-12-15_

**Estado:** pendiente · [V3D aprobada · 39–44](../../diseno/n7-n9.md) · [Programa](../../plan-maestro.md) · [Criterios de corrección](../../trazabilidad.md)

**Spec:** [Spec de n8 secuencias](spec.md)

**Resultado exigido.** Orígenes registrados, calendario, secuencia finita, seguimiento por objeto y variante de empresa con autoridad declarada.

**Escenario de entrega.** El administrador de una empresa edita casos de su empresa sin conocer datos de otra. Ningún dato de Sur en listado, herramientas ni reporte.

## Forma de trabajo

[Conductor](../../../../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `Api/Controllers/Organization/CompanyRolesController.cs`
- `Application/Modules/Forms/Services/FormCatalogService.cs`
- `Application/Modules/Forms/Services/FormApprovalService.cs`
- `tests/ArquitecturaBaseMultitenant.ArchitectureTests/ScheduledJobFrequencyArchitectureTests.cs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

N7 y módulos de Forms, catálogos y atención. Verificar permisos efectivos y la semántica empresarial real de cada origen. Definir calendario de negocio con datos de referencia.

- Contrastar el caso «El administrador de una empresa edita casos de su empresa sin conocer datos de otra.» con las fuentes, los [datos y la conducta](spec.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Cotejar con el [pedido de Diseño](../../diseno/general.md) los 6 elementos de esta tanda y sus pares en teléfono. Comprobar el tablero aprobado, estado alternativo y regreso desde cada enlace. Solo se programa la pantalla aprobada.
- **Riesgo a resolver.** Una respuesta, lectura, acuse y resolución son señales diferentes. Una lectura desconocida jamás dispara por sí sola una condición negativa. Revalidar el permiso de cada ámbito y el grafo de referencias completo incluidas las publicaciones anteriores.

### K1 · Espera K0 (R) · pendiente

Publicar las **33 operaciones** del [contrato de la spec](spec.md#contrato). La [base común](../../contratos.md) fija tipos, cuotas, privacidad, headers y errores. La siguiente tabla separa las familias de controllers. Dividir cada familia por recurso cuando cambie el permiso o la capacidad.

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessAutomationSequenceController.cs` | 10 · `automations.read`, `automations.manage` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Modules/Automations/Controllers/CompanyAutomationSequenceController.cs` | 11 · `company.automations.read`, `company.automations.manage` | Comparar empresa ajena, permiso específico, cualquier empresa y delegación revocada. |
| `Api/Controllers/Account/PersonalAutomationSequenceController.cs` | 2 · `propio` | Un usuario con dos accesos conserva el estado personal. |
| `Api/Controllers/Account/BusinessSelfAutomationSequenceController.cs` | 2 · `propio` | Miembro activo sin rol de administración y credencial sin persona. |
| `Api/Modules/Automations/Controllers/CompanyOneTimeNoticeController.cs` | 8 · `company.automations.read`, `company.automations.manage` | Nueva audiencia requiere nueva revisión. El borrador no despacha. |

Los contratos van en la carpeta hermana `Contracts` del dueño, por recurso y verbo. Formar `AutomationSequenceContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. Comparar con `Api/Controllers/Account/NotificationsController.cs` y `Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs`. Generar OpenAPI y ejecutar `npm run contracts` en el front. La primera prueba de aceptación debe distinguir este resultado concreto. **Ningún dato de Sur en listado, herramientas ni reporte.**

#### Contrato y casos dirigidos

B1 y B8 evolucionan el esquema de revisiones simples con lectura compatible. B4 crea el borrador de origen por el servicio del módulo y B10 añade la acción y writer originrules.create@1. F1 usa el editor de F2 y su adaptador. Probar el contrato anterior antes de habilitar el nuevo tipo.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-08A · Alta general y compatibilidad](spec.md#aceptación-de-contrato) | B1–B5, B8, B10, F1–F4 |
| [AV-08B · Seguimiento y calendario](spec.md#aceptación-de-contrato) | B2, B5–B7, F3–F6 |
| [AV-08C · Secuencia, coincidencias y empresa](spec.md#aceptación-de-contrato) | B1–B5, B7–B11, F1–F5, F7 |

> Contrato N8. Incluí AV-08A, AV-08B, AV-08C en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/notificaciones/etapas/n08-secuencias/plan.md. Completá K0 y K1. Comprobá en particular «Empresa Norte delegada». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

### Límites físicos de esta entrega

Forms conserva cálculo y ACL de respuesta y catálogo. Calendario y secuencia viven en Automations. La preferencia por objeto pertenece al núcleo. Las rutas de empresa separan autorización empresarial y de organización.

**Alcance del 20/12 · AV-08C.** B1–B5, B7–B11, F1–F5, F7 cubren el caso de la spec en contrato, implementación y prueba dirigida. D3–D7. Usar el constructor tipado, el calendario y las revisiones autorizadas de empresa. Agrupar por episodio, destinatario y finalidad compatibles. Mantener nombre y detalle de reglas fuera del alcance del destinatario cuando sean privados. Aplicar D6 solo con fuente empresarial demostrable. Aplicar la [matriz por canal](../../creacion-asistida.md#matriz-de-operación-y-canal) y verificar el [transporte](../../entrega-programada.md) con el productor de esta fase.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `Domain/Automations/AutomationSequence.cs` · Validar nodos, tipos, saltos, salidas, ciclos entre reglas y límites configurados. Prohibir causalidad por el propio envío | `Domain/Authorization/Role.cs` · `AutomationSequenceTests.cs` → Ciclo transitivo inválido y escalamiento finito válido |
| Pendiente · B2 (R) | B1 | `Domain/Automations/AutomationCalendar.cs` · Combinar semana civil, fin de mes, feriados y silencio. Aceptar ventana flexible solo si se autorizó | `Domain/Authorization/Role.cs` · `AutomationSequenceAutomationCalendarTests.cs` → Mes corto y cambio de hora dan una sola ocurrencia |
| Pendiente · B3 (R) | B2 | `Application/Modules/Forms/Services/FormCatalogService.cs` · Publicar cambios relevantes de opciones por clave estable y lote. Incorporar hechos autorizados de documento sin trasladar cálculos | `Application/Modules/Forms/Services/FormCatalogService.cs` · `AutomationSequenceFormCatalogServiceTests.cs` → Renombrar, retirar, importar y repetir sin disparo espurio |
| Pendiente · B4 (R) | B3 | `Application/Modules/Automations/Services/AutomationOriginService.cs` · Construir catálogo versionado y resolver campos y permisos por lote. Delegación exclusiva en hechos empresariales | `Application/Modules/Forms/Services/FormCatalogService.cs` · `AutomationSequenceAutomationOriginServiceTests.cs` → Omitir filtro no amplía la empresa permitida |
| Pendiente · B5 (R) | B4 | `Application/Modules/Automations/Services/TimelineService.cs` · En K1 situar el evaluador puro de condiciones y próxima fecha en `Domain/Notifications/`, ajeno al módulo. Usarlo en simulación y ejecución desde N8 y N12. Probar N12 sin Automations. Resolver evidencia de interacción por tipo | `Application/Modules/Forms/Services/FormCatalogService.cs` · `AutomationSequenceTimelineServiceTests.cs` → Lectura desconocida o canal sin recibo no satisface no leído |
| Pendiente · B6 (R) | B5 | `Application/Services/Notifications/NoticeFollowService.cs` · Aplicar elección por objeto, prioridad de baja y retiro al terminar relación | `Application/Modules/Forms/Services/FormCatalogService.cs` · `AutomationSequenceNoticeFollowServiceTests.cs` → Silenciar un ticket no cancela un tema institucional obligatorio. AV-08B aplica el [contrato de canal opcional](spec.md#seguimiento-por-canal) para leer, guardar y restablecer por recurso y versión, incluida la escritura concurrente. |
| Pendiente · B7 (R) | B6 | `Infrastructure/Modules/Automations/Persistence/Readers/SequenceDueReader.cs` · Resolver por referencia el paso vigente sin barrer pendientes. Programar el siguiente en outbox con generación de episodio | `Infrastructure/Persistence/Readers/RoleReader.cs` · `AutomationSequenceSequenceDueReaderTests.cs` → Dos réplicas y edición simultánea conservan una sola transición |
| Pendiente · B8 (R) | B7 | `Infrastructure/Modules/Automations/Persistence/Configurations/AutomationSequenceConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `AutomationSequenceMigrationTests.cs` → Ningún dato de Sur en listado, herramientas ni reporte |
| Pendiente · B9 (R) | B8 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/AutomationSequenceIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `AutomationSequenceIsolationTests.cs` → Se conserva período confirmado y se cancelan pasos obsoletos |
| Pendiente · B10 (R) | B9 | `Application/Modules/Automations/Services/AutomationSequenceReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `AutomationSequenceCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |
| Pendiente · B11 (R) | B10 | `Application/Modules/Automations/Services/CompanyNoticeService.cs` · Extender D6 por permiso empresarial sobre el servicio N4 y comprobar D5 y D7 al despachar | `Application/Modules/Forms/Services/FormApprovalService.cs` · `CompanyNoticeTests.cs` → Retirar Norte no habilita Sur. Sin reenvío de un efecto cubierto |

**Datos bajo control de la migración.** `AutomationCalendars`, `AutomationSequences`, `AutomationEpisodes`, `AutomationInteractions`, `PersonalNoticeFollows`, `MemberNoticeFollows`, `AutomationRuleRevisions` (ampliación de N2), `AutomationConditionWindows`. La primera tarea que use una tabla introduce su mapeo y lector mínimo en la misma unidad compilable. La tarea de persistencia integra las configuraciones, revisa el inventario de tablas, ejecuta la migración y compara el snapshot. Registrar sujetos en la exportación y el cierre y comprobar la purga también en organizaciones suspendidas.

**Trabajo con carga.** Limitar nodos, expansión, horizonte, repeticiones y coincidencias en pantalla. Persistir la próxima ocurrencia y resolver por rango, sin materializar años de agenda.

**Paso entre versiones.** Publicar primero lectores de tipos y calendario. Representar la regla sencilla como una secuencia equivalente de un paso conservando episodio y claves anteriores. Validar paridad por simulación. Congelar secuencias incompatibles al revertir.

> Back N8. Seguí docs/plans/notificaciones/etapas/n08-secuencias/plan.md con el contrato cerrado. Ejecutá B1 a B11 en orden. Hacé fallar el caso «Reprocesar la misma importación», implementá y comprobá «La clave estable evita nueva ocurrencia». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

**AV-08C · F1–F5, F7.** Aplicar los [cambios de Diseño](../../diseno/general.md#avisos-puntuales-internos) y la [prueba de la spec](spec.md#aceptación-de-contrato) en las tareas indicadas. Aplicar [NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) en los pares indicados en [Pantallas](spec.md#pantallas) y conservar la base en lo demás. Ver también [constructor e impacto](../../diseno/general.md#variantes-compartidas).

Referencia real para estructura y estados en `src/modules/forms/pages/CatalogsPage.tsx`. El detalle funcional de cada fila está en [Pantallas](spec.md#pantallas). Usar la estructura del propietario, clientes en `api/`, códigos en `errors.ts`, textos es/en y carga diferida de páginas. Compartir en `shared/` únicamente presentación y contratos neutrales.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| Pendiente · F1 (R) | K1 | `NT-Origenes` · `V3D-Origenes` → `src/modules/automations/pages/AutomationOriginsPage.tsx` | `AutomationOriginsPage.test.tsx` · En teléfono describir el evento en lenguaje de negocio. Un módulo apagado retira sus orígenes y deja la revisión dependiente pausada. |
| Pendiente · F2 (R) | F1 | `NT-Secuencia` · `V3D-Secuencia` → `src/modules/automations/pages/AutomationSequencePage.tsx` | `AutomationSequencePage.test.tsx` · En móvil un paso por tarjeta numerada. Mostrar ramas sin salida, referencias cruzadas y ciclo directo antes de publicar. Desconocido no equivale a no leído. |
| Pendiente · F3 (R) | F2 | `NT-Calendario` · `V3D-Calendario` → `src/modules/automations/pages/AutomationCalendarPage.tsx` | `AutomationCalendarPage.test.tsx` · En teléfono agenda cronológica. Ver hora faltante o repetida y día sin disponibilidad. Un cambio genera nueva revisión y no resucita períodos ejecutados. En 41, el 07/11/2027 a la 01:30 de Nueva York, mostrar una sola ejecución a las 05:30 UTC y la omisión de las 06:30 UTC. |
| Pendiente · F4 (R) | F3 | `NT-Simulacion-Temporal` · `V3D-Simulacion` → `src/modules/automations/pages/TimelinePreviewPage.tsx` | `TimelinePreviewPage.test.tsx` · En teléfono lista vertical antes y después. Nunca enviar ni avanzar el cursor. Un cambio de permisos elimina la muestra. |
| Pendiente · F5 (R) | F4 | `NT-Empresa` · `V3D-Empresa` → `src/modules/automations/pages/CompanyAutomationsPage.tsx` | `CompanyAutomationsPage.test.tsx` · En teléfono confirmar contexto al cambiar de empresa. Una asignación revocada limpia la lista. Sin autoridad empresarial no aparece la delegación. |
| Pendiente · F6 (R) | F5 | `NT-Seguimiento` · `V3D-Seguimiento` → `src/shared/notifications/components/ObjectFollowing.tsx` | `ObjectFollowing.test.tsx` · En teléfono acción en menú del recurso. El silencio no bloquea comunicaciones obligatorias. Al retirar acceso desaparece la referencia y se cancela lo recuperable. En 44, silenciar el correo de S-082, recargar y comprobar campana, S-083, obligatorios y restablecimiento. |
| Pendiente · F7 (R) | F6 | [Variantes de las tres vistas de N4](../../diseno/general.md#avisos-puntuales-internos) → `src/modules/automations/pages/CompanyNoticePage.tsx` | `CompanyNoticePage.test.tsx` · Compartir lista, editor y seguimiento de N4. Cambiar de empresa durante la simulación, invalidar la muestra y no filtrar datos al volver. Probar retirada de acceso y acuse propio. |

Al completar el primer componente de cada acceso, enlazar la ruta del dueño, consulta, permisos, retorno y caché. Las escenas compartidas se montan en los contenedores de `src/areas/personal/notifications/pages/` y `src/areas/business/notifications/pages/` según su acceso, con pruebas por separado. No cargar páginas de módulos desde layouts. El adaptador de acción se incorpora con su formulario, siguiendo `src/areas/business/roles/assistantActions.ts`.

> Front N8. Tomá docs/plans/notificaciones/etapas/n08-secuencias/plan.md. Con K1 cerrado, resolvé F1 a F7 con los estados descritos en la spec. Mostrá cómo se verifica «En Norte editar un calendario y simular una secuencia. En Sur intentar abrirla. Repetir el caso al quitar permiso específico, al conservar AnyCompany y al reasignar el caso. Confirmar que la opción de catálogo usa ID estable.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

NT-Origenes prepara el borrador de organización mediante `originrules.create@1`. NT-Empresa prepara datos planos del borrador empresarial y NT-Seguimiento una preferencia propia. org_automation_origins y org_automation_timeline resuelven por origen. Dataset automation_steps por empresa autorizada, paso y salida. El chat puede completar un borrador complejo mediante una referencia autorizada a la propuesta validada, sin Items anidados. El editor conserva la edición directa H y la activación humana.

Guardados que se prueban con una propuesta tipada por acceso y recurso, cada uno con su versión separada.

- `companyrules.create@1` → `POST /api/companies/{companyId}/automations/rules`
- `companyrules.edit@1` → `PUT /api/companies/{companyId}/automations/rules/{id}`
- `companyrules.remove@1` → `DELETE /api/companies/{companyId}/automations/rules/{id}`
- `personalfollows.edit@1` → `PUT /api/me/notifications/follows/{id}`
- `originrules.create@1` → `POST /api/organization/automations/origins/{sourceRef}/rules`
- `companynotices.create@1` → `POST /api/companies/{companyId}/automations/notices`
- `companynotices.edit@1` → `PUT /api/companies/{companyId}/automations/notices/{id}`

Comprobar cada writer en `AssistantActionDeclarationTests` y `CapabilityCoverageTests`, incluido el rechazo tras revocación.

Para `personalfollows.edit@1` registrar la fuente de propuestas en `Application/Services/Notifications/` y el adaptador personal junto al formulario del núcleo. Con Asistente instalado, retirar físicamente Automations y verificar registro, propuesta, edición y guardado sobre un origen vigente. Rechazar el recurso revocado. Las filas personales A quedan fuera de descubrimiento y de llamada directa por MCP. Mantener las filas Business propias H exclusivamente humanas. Ver AV-08B.

Para las propuestas de reglas del módulo usar `Application/Modules/Automations/Services/AutomationSequenceActionSource.cs` siguiendo `Application/Services/Roles/RoleActionSource.cs`. Implementar los writers dentro de `Api/Modules/Automations/` por recurso, con `Api/Modules/Forms/FormCatalogMcpWriter.cs` de referencia. Comparar el digest del pedido y reautorizar al reanudar.

Comparar lecturas con `RoleReadSource.cs` y datasets con `FormCatalogDatasetSource.cs`. Declarar filtros en la consulta base, dimensiones y medidas tipadas. Revisar `McpDocumentationTests`, `AssistantActionDeclarationTests` y `CapabilityCoverageTests`. Las rutas H de la spec llevan razón humana y exclusión comprobada sin elevar el máximo histórico.

## Revisión y cierre

**Alcance empresarial y precisión temporal.** Una respuesta, lectura, acuse y resolución son señales diferentes. Una lectura desconocida jamás dispara por sí sola una condición negativa. Revalidar el permiso de cada ámbito y el grafo de referencias completo incluidas las publicaciones anteriores. Cruzar con el [backlog](../../../../backlog.md) y las [reglas de verificación](../../verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, integraciones, Asistente y MCP, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n8-secuencias

Cruzar AV-08A, AV-08B, AV-08C con los resultados de los dos carriles y el [criterio común de aceptación](../../verificacion.md#aceptación-por-etapa). En la copia del corte, reproducir el recorrido de usuario y la pérdida de autoridad o el fallo indicado en la spec. Verificar efectos persistidos y efectos ausentes.

En Norte editar un calendario y simular una secuencia. En Sur intentar abrirla. Repetir el caso al quitar permiso específico, al conservar AnyCompany y al reasignar el caso. Confirmar que la opción de catálogo usa ID estable.

Publicar y renombrar una opción sin duplicar. Probar Norte y Sur con una membresía revocada, filtro omitido y recurso transversal. Simular fin de mes, feriado, hora repetida, acuse tardío y un ciclo. Cancelar una secuencia tras corregir el caso.

En el front, `scripts/test-e2e-real-n8.mjs` recorre los casos de [Cómo se cierra](spec.md#cómo-se-cierra). `scripts/recorrido-usuario-n8.mjs` y `docs/design/recorridos/n8-secuencias.json` conservan identidad inicial, regreso y resultado. `scripts/galeria-etapa-n8.mjs` contrasta `NT-Origenes`, `NT-Secuencia`, `NT-Calendario`, `NT-Simulacion-Temporal`, `NT-Empresa`, `NT-Seguimiento` y variantes móviles como antecedentes. La referencia visual definitiva es `V3D-Origenes`, `V3D-Secuencia`, `V3D-Calendario`, `V3D-Simulacion`, `V3D-Empresa`, `V3D-Seguimiento` con sus pares `M-` en las cuatro marcas. Cubrir 1440, 390 y 320, con control del quiebre a 768. Verificar contrato y E2E una vez en la copia del corte. Proveedores reales solo con autorización explícita. En F7 incluir `NA-Revision`, `NA-Crear` y `NA-Seguimiento` con pares móviles y dos empresas. En `NA-Condiciones` respetar el cálculo único del horario repetido sin selector de ocurrencia.

## Relación con otras etapas

- **Usa de las anteriores.** [N7](../n07-whatsapp/plan.md) · Canal de organización certificado y conversaciones enlazadas desde reglas o campañas sin motor de envío paralelo.
- **Deja para las siguientes.** Orígenes registrados, calendario, secuencia finita, seguimiento por objeto y variante de empresa con autoridad declarada. Consumidores directos [N9](../n09-asistente-mcp/plan.md), [N11](../n11-canales/plan.md).

## Cambios al contrato

## Para decidir

Producto cerrado según [NOT-048–054 y D1–D7](../../plan-maestro.md#decisiones-y-alcance). Las [ampliaciones visuales](../../diseno/general.md#ampliaciones-del-20-de-diciembre) conservan su propia validación. La validación visual pertenece al lienzo de esta tanda.

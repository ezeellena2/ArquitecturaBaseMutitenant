# N12 · Resultados, operación y cierre integral

**Estado:** pendiente · escrito el 16/12/2026. Se rehace contra el código cuando le toque · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [N12 · Resultados, operación y cierre integral](spec.md) · [Guardia, incidencias y cierre](spec-parte-guardia-e-incidencias.md)

**Resultado exigido.** Matriz de certificación, métricas explicables, frenos mínimos y recuperación con resultados de los tres accesos.

## Contrato

### K0 · Lo que dejaron las etapas anteriores

Contrastar la spec con `main` y con lo que espera de verdad. Lo que cambió va a «Cambios al contrato».

### K1 · Espera K0

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessNoticeOperationsController.cs` | 5 · `automations.read`, `automations.export` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Controllers/Platform/PlatformNoticeOperationsController.cs` | 8 · `platform.notifications.read`, `platform.notifications.operate` | Operador individual, evidencia y motivo donde corresponda. Sin entrar a una organización desde la transacción. |
| `Api/Controllers/Platform/PlatformAlertRuleController.cs` | 10 · `platform.notifications.read`, `platform.notifications.manage` | Prueba de operador. Rechazar destinatarios de cliente. |
| `Api/Modules/Automations/Controllers/BusinessNoticeIncidentController.cs` | 5 · `automations.read`, `automations.incidents.manage` | Comprobar autoridad del origen. Dos tomas concurrentes dejan un responsable. |
| `Api/Controllers/Platform/PlatformNoticeIncidentController.cs` | 5 · `platform.notifications.read`, `platform.notifications.operate` | Comprobar autoridad del origen. Dos tomas concurrentes dejan un responsable. |

Formar `NoticeOperationsContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. **Contar efectos únicos, señalar cobertura y separar monedas.**

#### Contrato y casos dirigidos

B4 aplica al archivo agregado el ciclo de autorización de entrega sin compartir el permiso de origen implícitamente. B6 y B8 fijan tramo y generación en la transición. F3 conserva estado de regreso y F4 aplica solo el avance elegido y vuelve a consultar.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-12A · Apertura por tramos](spec.md#aceptación-de-contrato) | B1, B5–B7, B9, F2–F4 |
| [AV-12B · Medición y descarga](spec.md#aceptación-de-contrato) | B2–B4, B7–B10, F1, F3 |
| [AV-12C · Guardia e incidencias](spec.md#aceptación-de-contrato) | B5–B10, B11–B14, F1–F6 |

### Límites físicos de esta entrega

Resultados y exportaciones de organización viven en Automations. Salud, órdenes y recuperación se alojan en el núcleo de Plataforma. Las proyecciones operativas se consumen por puertos sin importar el módulo desde la infraestructura común.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| B1 | K1 | `Domain/Notifications/NoticeOperationOrder.cs` · Modelar frenos por alcance, generación y reapertura explícita. Separar salud de permisos comerciales | `Domain/Authorization/Role.cs` · `NoticeOperationsNoticeOperationOrderTests.cs` → Eliminar la restricción menos específica no levanta otra activa |
| B2 | B1 | `Application/Modules/Automations/Services/AutomationResultsService.cs` · Definir numeradores, denominadores, privacidad por cohorte y moneda. Publicar reporte semántico | `Application/Services/Messaging/MessageQuotaGuard.cs` · `NoticeOperationsAutomationResultsServiceTests.cs` → Ventanas con datos incompletos no muestran éxito del cien por ciento |
| B3 | B2 | `Infrastructure/Modules/Automations/Persistence/Readers/AutomationResultsReader.cs` · Agregar por posición confirmada y reconstruir sin duplicar eventos tardíos | `Infrastructure/Persistence/Readers/RoleReader.cs` · `NoticeOperationsAutomationResultsReaderTests.cs` → Repetir proyección produce el mismo costo y volumen |
| B4 | B3 | `Application/Modules/Automations/Services/AutomationExportService.cs` · Generar por páginas y sellar filtros. Volver a autorizar antes de descargar y vincular sujetos | `Application/Services/Messaging/MessageQuotaGuard.cs` · `NoticeOperationsAutomationExportServiceTests.cs` → Permiso revocado, descarga caducada y baja de titular |
| B5 | B4 | `Application/Services/Platform/NoticeOperationsService.cs` · Validar permiso individual, evidencia, motivo, versión y alcance. Propagar freno durable a admisión y despacho | `Application/Services/Messaging/MessageQuotaGuard.cs` · `NoticeOperationsServiceTests.cs` → Dos operadores cambian a la vez y el segundo debe releer |
| B6 | B5 | `Application/Services/Platform/NoticeRecoveryService.cs` · Exigir verificación ordenada de barrera, linaje, supresiones, cuotas, posiciones y pruebas limitadas por organización | `Application/Services/Messaging/MessageQuotaGuard.cs` · `NoticeOperationsNoticeRecoveryServiceTests.cs` → Cambio de destino incompleto impide abrir el siguiente tramo |
| B7 | B6 | `Infrastructure/Notifications/NoticeHealthReader.cs` · Consolidar salud por familia con cardinalidad limitada. Separar alerta y diagnóstico autorizado | `Infrastructure/Persistence/Readers/AuditEntryDatasetSource.cs` · `NoticeOperationsNoticeHealthReaderTests.cs` → Telemetría de prueba sin cuerpos, contactos ni tokens y sin identificador personal en etiqueta |
| B8 | B7 | `Infrastructure/Modules/Automations/Persistence/Configurations/NoticeOperationsConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `NoticeOperationsMigrationTests.cs` → Contar efectos únicos, señalar cobertura y separar monedas |
| B9 | B8 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/NoticeOperationsIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `NoticeOperationsIsolationTests.cs` → No abrir hasta resolver o aislar su alcance y reconstituir retiros |
| B10 | B9 | `Application/Modules/Automations/Services/NoticeOperationsReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `NoticeOperationsCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |
| B11 | B10 | `Application/Services/Platform/PlatformAlertRuleService.cs` · Registrar señales autorizadas, calendario, guardia y revisiones. Aplicar el evaluador compartido y el sello de N4 | `Application/Services/Platform/NoticePolicyService.cs` · `PlatformAlertRuleTests.cs` → Sin Automations instalado, simular, aprobar y pausar. Excluir datos de clientes |
| B12 | B11 | `Application/Services/Platform/PlatformIncidentService.cs` · Correlacionar señales, liberación de responsable, escalamiento y recuperación de guardia | `Application/Services/Platform/NoticePolicyService.cs` · `PlatformIncidentTests.cs` → La recuperación frena la escalada sin enviar un boletín |
| B13 | B12 | `Application/Modules/Automations/Services/BusinessIncidentService.cs` · Separar acuse, toma y resolución por evidencia. Aplicar versión, permiso empresarial y origen | `Application/Modules/Forms/Services/FormApprovalService.cs` · `BusinessIncidentTests.cs` → Dos tomas simultáneas, revocación del encargado y evidencia ajena |
| B14 | B13 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/NotificationIncidentIsolationTests.cs` · Probar ambos accesos, filtros, vínculos y acciones directas, permisos nuevos y continuidad de D7 al recuperar | `LiveNoticesMultiCopyTests.cs` · `NotificationIncidentIsolationTests.cs` → Cero cruce, ninguna reemisión tras reanudar y sin alertar al público |

## Front

Referencia real para estructura y estados en `src/modules/assistant/components/AssistantReportCard.tsx`.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| F1 | K1 | `NT-Resultados` · `V3E-Resultados` → `src/modules/automations/pages/AutomationResultsPage.tsx` | `AutomationResultsPage.test.tsx` · En móvil mostrar tendencia y detalle accesible sin gráficos obligatorios. Suprimir cohortes identificables y combinaciones que las reconstruyan. Atraso visible. |
| F2 | F1 | `Plat-NT-Operacion` · `V3E-Operacion` → `src/areas/platform/notifications/pages/NoticeOperationsPage.tsx` | `NoticeOperationsPage.test.tsx` · En teléfono separar consulta de cambio operativo. Mostrar alcance antes de confirmar y límites aún activos. El freno comercial no desactiva Identidad. |
| F3 | F2 | `NT-Detalle-Ejecucion` · `V3E-Detalle` → `src/modules/automations/pages/AutomationTracePage.tsx` | `AutomationTracePage.test.tsx` · En teléfono un hecho por fila. Diferenciar falta de confirmación, entrega y lectura. La evidencia tardía se agrega sin borrar la incertidumbre anterior. |
| F4 | F3 | `Plat-NT-Recuperacion` · `V3E-Recuperacion` → `src/areas/platform/notifications/pages/RecoveryChecklistPage.tsx` | `RecoveryChecklistPage.test.tsx` · En móvil solo controles cuyo alcance se puede revisar completo. Evidencia faltante mantiene el bloqueo. El panel no restaura bases ni ejecuta comandos. |
| F5 | F4 | [Reglas de guardia y Editor de alertas de Plataforma](spec.md#pantallas) → `src/areas/platform/notifications/pages/PlatformAlertRulePage.tsx` | `PlatformAlertRulePage.test.tsx` · Desde 59 recorrer lista, borrador, ausencia de guardia, cobertura desconocida, simulación D7, aprobación separada y reanudación. Al volver de una caída, un episodio y solo borrador N5 si se solicita. |
| F6 | F5 | [Centro de incidencias y Detalle de incidencia](spec.md#pantallas) → `src/shared/notifications/components/IncidentCenter.tsx` | `IncidentCenter.test.tsx` · Desde 58 o 59, comprobar filtros, detalle, acuse, dos tomas simultáneas, reasignación, pérdida de permiso y foco seguro. Resolver en origen y verificar otro episodio enlazado. Sin selector de acceso. |

## IA, reportes y MCP de la etapa

No se agrega un guardado conversacional en esta etapa. Las operaciones humanas con efectos quedan en su trámite autorizado.

## Verificación de la etapa n12-operacion

Combinar restauración, pérdida de Redis, consumidor reiniciado, dos versiones y destino trasladado. Conciliar costos antes de reabrir. Repetir los recorridos de Plataforma, Organización y Personal y el alta de un origen ficticio.

`scripts/galeria-etapa-n12.mjs` contrasta `NT-Resultados`, `Plat-NT-Operacion`, `NT-Detalle-Ejecucion`, `Plat-NT-Recuperacion` y variantes móviles como antecedentes. La referencia visual definitiva es `V3E-Resultados`, `V3E-Operacion`, `V3E-Detalle`, `V3E-Recuperacion` con sus pares `M-` en las cuatro marcas. Agregar revisión transversal de arquitectura y pasada integral con el usuario, con los clics a cargo del agente. Incluir `NA-Guardia`, `NA-Alerta`, `NA-Incidencias`, `NA-Detalle`, `NA-Operacion` y `NA-Operativa` y sus pares móviles. Probar búsquedas y el filtro Sin resolver, fechas completas localizadas y ausencia de selector de empresa y estado de módulo del cliente en Plataforma.

## Relación con otras etapas

- **Espera de verdad:** cada parte, lo suyo: incidencias, [N2](../n02-escalamientos/plan.md) B; resultados, [N3](../n03-correo/plan.md) B; guardia ante una caída total, el monitor de la etapa 10. El cierre, todas.
- **Deja:** Matriz de certificación, métricas explicables, frenos mínimos y recuperación con resultados de los tres accesos. Referencia para Soporte, ARCA y nuevas áreas.

## Cambios al contrato

Vacía.

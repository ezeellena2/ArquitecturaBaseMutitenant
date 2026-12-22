# N12 · Resultados, operación y cierre integral

_Fecha de origen · 2026-12-15_

**Estado:** pendiente · [V3E aprobada · 58–61](../../diseno/n10-n12.md) · [Programa](../../plan-maestro.md) · [Criterios de corrección](../../trazabilidad.md)

**Spec:** [Spec de n12 operacion](spec.md)

**Resultado exigido.** Matriz de certificación, métricas explicables, frenos mínimos y recuperación con resultados de los tres accesos.

**Escenario de entrega.** Un operador investiga un deterioro de entrega usando la referencia compartida por el administrador sin ver el cuerpo del mensaje. Contar efectos únicos, señalar cobertura y separar monedas.

## Forma de trabajo

[Conductor](../../../../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `Infrastructure/Queues/DispatchHost.cs`
- `Application/Services/Messaging/MessageQuotaGuard.cs`
- `Infrastructure/Persistence/Readers/AuditEntryDatasetSource.cs`
- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Hosting/ConnectionBudgetTests.cs`
- `tests/ArquitecturaBaseMultitenant.ArchitectureTests/TableRetentionTests.cs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

N11 y matriz de certificación de canales. Reunir versiones habilitadas, cuotas, dependencias reales, telemetría y condiciones de recuperación de cada entrega.

- Contrastar el caso «Un operador investiga un deterioro de entrega usando la referencia compartida por el administrador sin ver el cuerpo del mensaje.» con las fuentes, los [datos y la conducta](spec.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Cotejar con el [pedido de Diseño](../../diseno/general.md) los 4 elementos de esta tanda y sus pares en teléfono. Comprobar el tablero aprobado, estado alternativo y regreso desde cada enlace. Solo se programa la pantalla aprobada.
- **Riesgo a resolver.** Una orden de freno tiene revisión ascendente. Para reabrir deben estar levantados todos los frenos aplicables. Jamás liberar una reserva incierta por antigüedad sola ni mezclar monedas. Plataforma observa salud sin reconstruir contenido.

### K1 · Espera K0 (R) · pendiente

Publicar las **33 operaciones** del [contrato de la spec](spec.md#contrato). La [base común](../../contratos.md) fija tipos, cuotas, privacidad, headers y errores. La siguiente tabla separa las familias de controllers. Dividir cada familia por recurso cuando cambie el permiso o la capacidad.

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessNoticeOperationsController.cs` | 5 · `automations.read`, `automations.export` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Controllers/Platform/PlatformNoticeOperationsController.cs` | 8 · `platform.notifications.read`, `platform.notifications.operate` | Operador individual, evidencia y motivo donde corresponda. Sin entrar a una organización desde la transacción. |
| `Api/Controllers/Platform/PlatformAlertRuleController.cs` | 10 · `platform.notifications.read`, `platform.notifications.manage` | Prueba de operador. Rechazar destinatarios de cliente. |
| `Api/Modules/Automations/Controllers/BusinessNoticeIncidentController.cs` | 5 · `automations.read`, `automations.incidents.manage` | Comprobar autoridad del origen. Dos tomas concurrentes dejan un responsable. |
| `Api/Controllers/Platform/PlatformNoticeIncidentController.cs` | 5 · `platform.notifications.read`, `platform.notifications.operate` | Comprobar autoridad del origen. Dos tomas concurrentes dejan un responsable. |

Los contratos van en la carpeta hermana `Contracts` del dueño, por recurso y verbo. Formar `NoticeOperationsContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. Comparar con `Api/Controllers/Account/NotificationsController.cs` y `Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs`. Generar OpenAPI y ejecutar `npm run contracts` en el front. La primera prueba de aceptación debe distinguir este resultado concreto. **Contar efectos únicos, señalar cobertura y separar monedas.**

#### Contrato y casos dirigidos

B4 aplica al archivo agregado el ciclo de autorización de entrega sin compartir el permiso de origen implícitamente. B6 y B8 fijan tramo y generación en la transición. F3 conserva estado de regreso y F4 aplica solo el avance elegido y vuelve a consultar.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-12A · Apertura por tramos](spec.md#aceptación-de-contrato) | B1, B5–B7, B9, F2–F4 |
| [AV-12B · Medición y descarga](spec.md#aceptación-de-contrato) | B2–B4, B7–B10, F1, F3 |
| [AV-12C · Guardia e incidencias](spec.md#aceptación-de-contrato) | B5–B10, B11–B14, F1–F6 |

> Contrato N12. Incluí AV-12A, AV-12B, AV-12C en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/notificaciones/etapas/n12-operacion/plan.md. Completá K0 y K1. Comprobá en particular «Recibos duplicados y tardíos». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

### Límites físicos de esta entrega

Resultados y exportaciones de organización viven en Automations. Salud, órdenes y recuperación se alojan en el núcleo de Plataforma. Las proyecciones operativas se consumen por puertos sin importar el módulo desde la infraestructura común.

**Alcance del 20/12 · AV-12C.** B5–B10, B11–B14, F1–F6 cubren el caso de la spec en contrato, implementación y prueba dirigida. D1 y D2. Reutilizar D3–D7 donde corresponda. Separar señal técnica, aviso interno, incidencia compartida y boletín. Registrar la causa segura del error de eliminación de E10 sin permitir ejecutar la baja. Aplicar la [matriz por canal](../../creacion-asistida.md#matriz-de-operación-y-canal) y verificar el [transporte](../../entrega-programada.md) con el productor de esta fase.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `Domain/Notifications/NoticeOperationOrder.cs` · Modelar frenos por alcance, generación y reapertura explícita. Separar salud de permisos comerciales | `Domain/Authorization/Role.cs` · `NoticeOperationsNoticeOperationOrderTests.cs` → Eliminar la restricción menos específica no levanta otra activa |
| Pendiente · B2 (R) | B1 | `Application/Modules/Automations/Services/AutomationResultsService.cs` · Definir numeradores, denominadores, privacidad por cohorte y moneda. Publicar reporte semántico | `Application/Services/Messaging/MessageQuotaGuard.cs` · `NoticeOperationsAutomationResultsServiceTests.cs` → Ventanas con datos incompletos no muestran éxito del cien por ciento |
| Pendiente · B3 (R) | B2 | `Infrastructure/Modules/Automations/Persistence/Readers/AutomationResultsReader.cs` · Agregar por posición confirmada y reconstruir sin duplicar eventos tardíos | `Infrastructure/Persistence/Readers/RoleReader.cs` · `NoticeOperationsAutomationResultsReaderTests.cs` → Repetir proyección produce el mismo costo y volumen |
| Pendiente · B4 (R) | B3 | `Application/Modules/Automations/Services/AutomationExportService.cs` · Generar por páginas y sellar filtros. Volver a autorizar antes de descargar y vincular sujetos | `Application/Services/Messaging/MessageQuotaGuard.cs` · `NoticeOperationsAutomationExportServiceTests.cs` → Permiso revocado, descarga caducada y baja de titular |
| Pendiente · B5 (R) | B4 | `Application/Services/Platform/NoticeOperationsService.cs` · Validar permiso individual, evidencia, motivo, versión y alcance. Propagar freno durable a admisión y despacho | `Application/Services/Messaging/MessageQuotaGuard.cs` · `NoticeOperationsServiceTests.cs` → Dos operadores cambian a la vez y el segundo debe releer |
| Pendiente · B6 (R) | B5 | `Application/Services/Platform/NoticeRecoveryService.cs` · Exigir verificación ordenada de barrera, linaje, supresiones, cuotas, posiciones y pruebas limitadas por organización | `Application/Services/Messaging/MessageQuotaGuard.cs` · `NoticeOperationsNoticeRecoveryServiceTests.cs` → Cambio de destino incompleto impide abrir el siguiente tramo |
| Pendiente · B7 (R) | B6 | `Infrastructure/Notifications/NoticeHealthReader.cs` · Consolidar salud por familia con cardinalidad limitada. Separar alerta y diagnóstico autorizado | `Infrastructure/Persistence/Readers/AuditEntryDatasetSource.cs` · `NoticeOperationsNoticeHealthReaderTests.cs` → Telemetría de prueba sin cuerpos, contactos ni tokens y sin identificador personal en etiqueta |
| Pendiente · B8 (R) | B7 | `Infrastructure/Modules/Automations/Persistence/Configurations/NoticeOperationsConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `NoticeOperationsMigrationTests.cs` → Contar efectos únicos, señalar cobertura y separar monedas |
| Pendiente · B9 (R) | B8 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/NoticeOperationsIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `NoticeOperationsIsolationTests.cs` → No abrir hasta resolver o aislar su alcance y reconstituir retiros |
| Pendiente · B10 (R) | B9 | `Application/Modules/Automations/Services/NoticeOperationsReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `NoticeOperationsCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |
| Pendiente · B11 (R) | B10 | `Application/Services/Platform/PlatformAlertRuleService.cs` · Registrar señales autorizadas, calendario, guardia y revisiones. Aplicar el evaluador compartido y el sello de N4 | `Application/Services/Platform/NoticePolicyService.cs` · `PlatformAlertRuleTests.cs` → Sin Automations instalado, simular, aprobar y pausar. Excluir datos de clientes |
| Pendiente · B12 (R) | B11 | `Application/Services/Platform/PlatformIncidentService.cs` · Correlacionar señales, liberación de responsable, escalamiento y recuperación de guardia | `Application/Services/Platform/NoticePolicyService.cs` · `PlatformIncidentTests.cs` → La recuperación frena la escalada sin enviar un boletín |
| Pendiente · B13 (R) | B12 | `Application/Modules/Automations/Services/BusinessIncidentService.cs` · Separar acuse, toma y resolución por evidencia. Aplicar versión, permiso empresarial y origen | `Application/Modules/Forms/Services/FormApprovalService.cs` · `BusinessIncidentTests.cs` → Dos tomas simultáneas, revocación del encargado y evidencia ajena |
| Pendiente · B14 (R) | B13 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/NotificationIncidentIsolationTests.cs` · Probar ambos accesos, filtros, vínculos y acciones directas, permisos nuevos y continuidad de D7 al recuperar | `LiveNoticesMultiCopyTests.cs` · `NotificationIncidentIsolationTests.cs` → Cero cruce, ninguna reemisión tras reanudar y sin alertar al público |

**Datos bajo control de la migración.** `AutomationResultBuckets`, `NoticeHealthBuckets`, `NoticeOperationOrders`, `NoticeRecoverySteps`, `AutomationResultExports`, `PlatformAlertRules`, `PlatformAlertSteps`, `AutomationIncidents`, `AutomationIncidentEvents`, `PlatformIncidents`, `PlatformIncidentEvents`. La primera tarea que use una tabla introduce su mapeo y lector mínimo en la misma unidad compilable. La tarea de persistencia integra las configuraciones, revisa el inventario de tablas, ejecuta la migración y compara el snapshot. Registrar sujetos en la exportación y el cierre y comprobar la purga también en organizaciones suspendidas.

**Trabajo con carga.** Agregados incrementales, consultas acotadas y exportación por lotes. Medir con tráfico mixto, pool reducido y convivencia de versiones. Diferenciar espera de cola, base y proveedor.

**Paso entre versiones.** Reconstruir agregados hasta una posición estable. Comparar totales y moneda con un conjunto de efectos conciliados. Activar vista y después órdenes. Ante divergencia, retirar los agregados de lectura y preservar el freno efectivo mientras se reconstruyen.

> Back N12. Seguí docs/plans/notificaciones/etapas/n12-operacion/plan.md con el contrato cerrado. Ejecutá B1 a B14 en orden. Hacé fallar el caso «Retirar permiso entre generación y clic», implementá y comprobá «Negar descarga y retirar vínculo». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

**AV-12C · F1–F6.** Aplicar los [cambios de Diseño](../../diseno/general.md#centro-de-incidencias) y la [prueba de la spec](spec.md#aceptación-de-contrato) en las tareas indicadas. Aplicar [NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) en los pares indicados en [Pantallas](spec.md#pantallas) y conservar la base en lo demás. Ver también [guardia](../../diseno/general.md#reglas-de-guardia-de-plataforma).

Referencia real para estructura y estados en `src/modules/assistant/components/AssistantReportCard.tsx`. El detalle funcional de cada fila está en [Pantallas](spec.md#pantallas). Usar la estructura del propietario, clientes en `api/`, códigos en `errors.ts`, textos es/en y carga diferida de páginas. Compartir en `shared/` únicamente presentación y contratos neutrales.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| Pendiente · F1 (R) | K1 | `NT-Resultados` · `V3E-Resultados` → `src/modules/automations/pages/AutomationResultsPage.tsx` | `AutomationResultsPage.test.tsx` · En móvil mostrar tendencia y detalle accesible sin gráficos obligatorios. Suprimir cohortes identificables y combinaciones que las reconstruyan. Atraso visible. |
| Pendiente · F2 (R) | F1 | `Plat-NT-Operacion` · `V3E-Operacion` → `src/areas/platform/notifications/pages/NoticeOperationsPage.tsx` | `NoticeOperationsPage.test.tsx` · En teléfono separar consulta de cambio operativo. Mostrar alcance antes de confirmar y límites aún activos. El freno comercial no desactiva Identidad. |
| Pendiente · F3 (R) | F2 | `NT-Detalle-Ejecucion` · `V3E-Detalle` → `src/modules/automations/pages/AutomationTracePage.tsx` | `AutomationTracePage.test.tsx` · En teléfono un hecho por fila. Diferenciar falta de confirmación, entrega y lectura. La evidencia tardía se agrega sin borrar la incertidumbre anterior. |
| Pendiente · F4 (R) | F3 | `Plat-NT-Recuperacion` · `V3E-Recuperacion` → `src/areas/platform/notifications/pages/RecoveryChecklistPage.tsx` | `RecoveryChecklistPage.test.tsx` · En móvil solo controles cuyo alcance se puede revisar completo. Evidencia faltante mantiene el bloqueo. El panel no restaura bases ni ejecuta comandos. |
| Pendiente · F5 (R) | F4 | [Reglas de guardia y Editor de alertas de Plataforma](../../diseno/general.md#reglas-de-guardia-de-plataforma) → `src/areas/platform/notifications/pages/PlatformAlertRulePage.tsx` | `PlatformAlertRulePage.test.tsx` · Desde 59 recorrer lista, borrador, ausencia de guardia, cobertura desconocida, simulación D7, aprobación separada y reanudación. Al volver de una caída, un episodio y solo borrador N5 si se solicita. |
| Pendiente · F6 (R) | F5 | [Centro de incidencias y Detalle de incidencia](../../diseno/general.md#centro-de-incidencias) → `src/shared/notifications/components/IncidentCenter.tsx` | `IncidentCenter.test.tsx` · Desde 58 o 59, comprobar filtros, detalle, acuse, dos tomas simultáneas, reasignación, pérdida de permiso y foco seguro. Resolver en origen y verificar otro episodio enlazado. Sin selector de acceso. |

Al completar el primer componente de cada acceso, enlazar la ruta del dueño, consulta, permisos, retorno y caché. Las escenas compartidas se montan en los contenedores de `src/areas/personal/notifications/pages/` y `src/areas/business/notifications/pages/` según su acceso, con pruebas por separado. No cargar páginas de módulos desde layouts. El adaptador de acción se incorpora con su formulario, siguiendo `src/areas/business/roles/assistantActions.ts`.

> Front N12. Tomá docs/plans/notificaciones/etapas/n12-operacion/plan.md. Con K1 cerrado, resolvé F1 a F6 con los estados descritos en la spec. Mostrá cómo se verifica «Combinar restauración, pérdida de Redis, consumidor reiniciado, dos versiones y destino trasladado. Conciliar costos antes de reabrir. Repetir los recorridos de Plataforma, Organización y Personal y el alta de un origen ficticio.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

org_automation_results y datasets automation_channel_performance y automation_costs por período, canal, propósito y moneda. Consultas autorizadas en MCP sin exportación directa del panel. El Asistente del operador puede preparar, simular y crear el borrador D1 confirmado, sin asumir las órdenes de operación. Las órdenes de emergencia y la recuperación son de operadores.

No se agrega un guardado conversacional en esta etapa. Las operaciones humanas con efectos quedan en su trámite autorizado.



Comparar lecturas con `RoleReadSource.cs` y datasets con `FormCatalogDatasetSource.cs`. Declarar filtros en la consulta base, dimensiones y medidas tipadas. Revisar `McpDocumentationTests`, `AssistantActionDeclarationTests` y `CapabilityCoverageTests`. Las rutas H de la spec llevan razón humana y exclusión comprobada sin elevar el máximo histórico.

## Revisión y cierre

**Recuperación completa.** Una orden de freno tiene revisión ascendente. Para reabrir deben estar levantados todos los frenos aplicables. Jamás liberar una reserva incierta por antigüedad sola ni mezclar monedas. Plataforma observa salud sin reconstruir contenido. Cruzar con el [backlog](../../../../backlog.md) y las [reglas de verificación](../../verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, entrega y operación, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n12-operacion

Cruzar AV-12A, AV-12B, AV-12C con los resultados de los dos carriles y el [criterio común de aceptación](../../verificacion.md#aceptación-por-etapa). En la copia del corte, reproducir el recorrido de usuario y la pérdida de autoridad o el fallo indicado en la spec. Verificar efectos persistidos y efectos ausentes.

Combinar restauración, pérdida de Redis, consumidor reiniciado, dos versiones y destino trasladado. Conciliar costos antes de reabrir. Repetir los recorridos de Plataforma, Organización y Personal y el alta de un origen ficticio.

Comparar totales con efectos únicos y recibos tardíos. Consultar cohortes pequeñas y descargas después de revocación. Trasladar con dos copias y estados inciertos. Aislar una caída externa. Verificar los recorridos completos de las tres audiencias y la incorporación de un origen ficticio sin modificar el evaluador.

En el front, `scripts/test-e2e-real-n12.mjs` recorre los casos de [Cómo se cierra](spec.md#cómo-se-cierra). `scripts/recorrido-usuario-n12.mjs` y `docs/design/recorridos/n12-operacion.json` conservan identidad inicial, regreso y resultado. `scripts/galeria-etapa-n12.mjs` contrasta `NT-Resultados`, `Plat-NT-Operacion`, `NT-Detalle-Ejecucion`, `Plat-NT-Recuperacion` y variantes móviles como antecedentes. La referencia visual definitiva es `V3E-Resultados`, `V3E-Operacion`, `V3E-Detalle`, `V3E-Recuperacion` con sus pares `M-` en las cuatro marcas. Cubrir 1440, 390 y 320, con control del quiebre a 768. Verificar contrato y E2E una vez en la copia del corte. Proveedores reales solo con autorización explícita. Agregar revisión transversal de arquitectura y pasada integral con el usuario, con los clics a cargo del agente. Incluir `NA-Guardia`, `NA-Alerta`, `NA-Incidencias`, `NA-Detalle`, `NA-Operacion` y `NA-Operativa` y sus pares móviles. Probar búsquedas y el filtro Sin resolver, fechas completas localizadas y ausencia de selector de empresa y estado de módulo del cliente en Plataforma.

## Relación con otras etapas

- **Usa de las anteriores.** [N9](../n09-asistente-mcp/plan.md) · Lectura, propuesta y ejecución autorizada por credencial con mandato vigente, mismo efecto aunque cambie la clave externa. [N10](../n10-fuentes-externas/plan.md) · Lectura externa declarada, entrada de hechos registrada y reanudación segura por posición y versión. [N11](../n11-canales/plan.md) · Seis familias adicionales certificables por separado. Configuración y salida diferenciadas por proveedor, canal, finalidad y contexto.
- **Deja para las siguientes.** Matriz de certificación, métricas explicables, frenos mínimos y recuperación con resultados de los tres accesos. Referencia para Soporte, ARCA y nuevas áreas.

## Cambios al contrato

## Para decidir

Producto cerrado según [NOT-048–054 y D1–D7](../../plan-maestro.md#decisiones-y-alcance). Las [ampliaciones visuales](../../diseno/general.md#ampliaciones-del-20-de-diciembre) conservan su propia validación. La validación visual pertenece al lienzo de esta tanda.

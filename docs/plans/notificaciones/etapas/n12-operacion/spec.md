# N12 · Resultados, operación y cierre integral (spec)

**Estado:** pendiente · escrita el 20/12/2026. Se rehace contra el código cuando le toque · [plan](plan.md) · [spec del área](../../spec.md)

**Espera de verdad:** cada parte, lo suyo: incidencias, [N2](../n02-escalamientos/plan.md) B; resultados, [N3](../n03-correo/plan.md) B; guardia ante una caída total, el monitor de la etapa 10. El cierre, todas.

## Qué leer

1. [Spec del área](../../spec.md), [canales](../../spec-parte-canales.md) y [decisiones](../../spec-parte-decisiones.md).
2. **Fichas:** [logs](../../../../rules/logs.md), [archivos](../../../../rules/archivos.md), [auditoria](../../../../rules/auditoria.md), [rendimiento](../../../../rules/rendimiento.md), [cache](../../../../rules/cache.md), [datos-personales](../../../../rules/datos-personales.md).
3. **Código:** `Application/Services/Messaging/MessageQuotaGuard.cs`, `Infrastructure/Persistence/Readers/AuditEntryDatasetSource.cs`, `src/modules/assistant/components/AssistantReportCard.tsx`.

## Qué se construye

Administrar capacidad, calidad, auditoría y recuperación. Comprobar de punta a punta el programa en varias copias y destinos.

Un operador investiga un deterioro de entrega usando la referencia compartida por el administrador sin ver el cuerpo del mensaje.

**Condición de seguridad.** Una orden de freno tiene revisión ascendente. Para reabrir deben estar levantados todos los frenos aplicables. Jamás liberar una reserva incierta por antigüedad sola ni mezclar monedas. Plataforma observa salud sin reconstruir contenido.

## Pantallas

**Alcance visual del 20/12 · [AV-12C](#aceptación-de-contrato) · F1–F6.** Cuatro vistas nuevas. En F5, desde 59, «Reglas de guardia» y «Editor de alertas de Plataforma» con simulación, D7 y aprobación en 21. En F6, «Centro de incidencias» y «Detalle de incidencia» con entrada por 58 o 59 y dos proyecciones sin selector de acceso. Integrar la salida informativa o incidencia en el constructor. Diferenciar acuse, toma, asignación y resolución. La 60 aporta evidencia de ejecución y 61 conserva la recuperación por fases. La alerta opcional ante error de baja no expone métodos de contacto. Ver también [guardia](spec-parte-guardia-e-incidencias.md).

Comprobar que se oculta el grupo pequeño en 234, la evidencia tardía en 282 y la recuperación con la cola vacía en 325.

**Ajustes aprobados el 20/12/2026.** `guardia` con `NA-Guardia`, `NA-Alerta`. `incidencias` con `NA-Incidencias`, `NA-Detalle`, `NA-Operacion`, `NA-Operativa`. `variantes` con `NA-CampanaP`, `NA-AprobacionP`, `NA-ImpactoP`, `NA-Entrega`, `NA-Comunicado`, `NA-Baja`. En incidencias, el primer par de lista y detalle corresponde a B2B y el segundo a Plataforma.

**Base aprobada el 17/12/2026:** `V3E-Resultados`, `V3E-Operacion`, `V3E-Detalle`, `V3E-Recuperacion` y sus pares `M-`. Pasos y versión compacta, en [diseño](../../diseno.md).

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `NT-Resultados` | Resultados → Elegir período, zona, canal, finalidad y ámbito. Mostrar denominadores, exclusiones, consumo por moneda y cobertura. Exportar con vencimiento y control de descarga. | En móvil mostrar tendencia y detalle accesible sin gráficos obligatorios. Suprimir cohortes identificables y combinaciones que las reconstruyan. Atraso visible. |
| `Plat-NT-Operacion` | Plataforma → Operación. Comparar demora por fase, organización habilitada, familia, proveedor, presión de conexiones y pendientes. Congelar, conciliar o reabrir con motivo y prueba reciente. | En teléfono separar consulta de cambio operativo. Mostrar alcance antes de confirmar y límites aún activos. El freno comercial no desactiva Identidad. |
| `NT-Detalle-Ejecucion` | Desde resultados abrir cronología por referencia opaca, obligación, intento, recibo y motivo seguro. Vincular al origen solo con permiso. Contrastar demora prevista y real. | En teléfono un hecho por fila. Diferenciar falta de confirmación, entrega y lectura. La evidencia tardía se agrega sin borrar la incertidumbre anterior. |
| `Plat-NT-Recuperacion` | Desde incidente revisar aislamiento, linaje, posiciones, supresiones, conciliación y orden de apertura. Mostrar responsables y verificaciones pendientes, habilitar el siguiente tramo autorizado. | En móvil solo controles cuyo alcance se puede revisar completo. Evidencia faltante mantiene el bloqueo. El panel no restaura bases ni ejecuta comandos. |
| `NA-Guardia` · Reglas de guardia | Desde Operación, buscar por estado. Ver señal, guardia, revisión activa y borrador. Pausar, y reanudar solo para hechos nuevos. Mostrar guardia ausente o señal retirada. | En celular, las acciones autorizadas van por fila, con revisión y estado siempre a la vista. Sin permiso de gestión, solo lectura. Estar de guardia no habilita editar ni aprobar. |
| `NA-Alerta` · Editor de alertas | Elegir señal certificada, condiciones, duración, calendario, recuperación, guardia y reemplazo, campana, correo institucional y escalamiento. Simular un pico breve, uno sostenido, falta de muestras y recuperación. Comparar versiones y pasar a aprobación en la 21. | En celular, secuencia vertical y comparación del impacto antes de publicar. Sin datos de clientes. Si hay que avisarles, abre solo un borrador de N5, con su aprobación. |
| `NA-Incidencias` (organización) · `NA-Operacion` (Plataforma) | Filtrar por período, prioridad, origen, empresa, estado, responsable, confirmación y canal. Distinguir «Sin acuse», «Sin responsable» y «Sin resolver». Los totales respetan el mismo alcance. | En celular, filtros que vuelven al caso y estado escrito, además del color. Son dos vistas separadas, sin selector de acceso. Gestionar pide `automations.incidents.manage` o `platform.notifications.operate`. |
| `NA-Detalle` (organización) · `NA-Operativa` (Plataforma) | Cronología, causas y versiones, entrega, confirmación, responsable, escalamiento y recurso. Reconocer, tomar, asignar o reasignar con la versión vigente. Se cierra en su origen; a mano, solo si es puramente operativa, con motivo y evidencia. | En celular, línea de tiempo y una decisión por vez. Dos que la toman a la vez: la segunda ve quién la tiene. Si quien mira pierde el permiso, se van los datos y el foco vuelve a un lugar seguro. Leer no confirma ni asigna. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `NT-Resultados` | `/automatizaciones/resultados` | `F1` · `AutomationResultsPage.tsx` |
| `Plat-NT-Operacion` | `/plataforma/comunicaciones/operacion` | `F2` · `NoticeOperationsPage.tsx` |
| `NT-Detalle-Ejecucion` | `/automatizaciones/resultados/{id}` | `F3` · `AutomationTracePage.tsx` |
| `Plat-NT-Recuperacion` | `/plataforma/comunicaciones/recuperacion/{id}` | `F4` · `RecoveryChecklistPage.tsx` |
| `NA-Guardia`, `NA-Alerta` | `/plataforma/comunicaciones/alertas` y `/plataforma/comunicaciones/alertas/{id}` | `F5` · `PlatformAlertRulePage.tsx` |
| `NA-Incidencias`, `NA-Detalle` | `/automatizaciones/incidencias` y `/automatizaciones/incidencias/{id}` | `F6` · `IncidentCenter.tsx` |
| `NA-Operacion`, `NA-Operativa` | `/plataforma/comunicaciones/incidencias` y `/plataforma/comunicaciones/incidencias/{id}` | `F6` · `IncidentCenter.tsx` |

## Contrato

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/organization/automations/results` | B+ · `automations.read` | `from, to, zone, channel?, purpose?, scope?, after?` | 200 resultados,denominadores,cobertura | `GET` |
| `GET /api/organization/automations/results/{id}/timeline` | B+ · `automations.read` | `after?` | 200 cronología autorizada | `GET` |
| `POST /api/organization/automations/results/exports` | B+ · `automations.export` | `period, dimensions, format` | 202 exportId | `H` |
| `GET /api/organization/automations/results/exports/{id}` | B+ · `automations.export` | — | 200 estado, vencimiento y motivo seguro | `GET` |
| `GET /api/organization/automations/results/exports/{id}/file` | B+ · `automations.export` | — | 200 archivo autorizado | `GET` |
| `GET /api/platform/notifications/operations` | P · `platform.notifications.read` | `period, myAlerts?, family?, provider?, organizationRef?, page` | 200 salud y alertas | `GET` |
| `GET /api/platform/notifications/operations/{id}` | P · `platform.notifications.read` | — | 200 alcance,restricciones,versión | `GET` |
| `POST /api/platform/notifications/operations/{id}/freeze` | P · `platform.notifications.operate` | `reason, scope, version` | 200 versión y operationId | `P` |
| `POST /api/platform/notifications/operations/{id}/reconcile` | P · `platform.notifications.operate` | `reason, scope, version` | 200 versión y operationId | `P` |
| `POST /api/platform/notifications/operations/{id}/resume` | P · `platform.notifications.operate` | `reason, scope, version` | 200 versión y operationId | `P` |
| `GET /api/platform/notifications/recoveries/{id}` | P · `platform.notifications.operate` | — | 200 verificaciones,estado,version | `GET` |
| `POST /api/platform/notifications/recoveries/{id}/advance` | P · `platform.notifications.operate` | `phase, scopeRef, trancheRef, generation, evidenceRef, reason, version` | 200 versión | `P` |
| `GET /api/platform/notifications/operations/{id}/orders/{operationId}` | P · `platform.notifications.operate` | — | 200 fase y estado | `GET` |
| `GET /api/platform/notifications/alert-rules` | P · `platform.notifications.read` | `search?, state?, after?` | 200 página de reglas | `GET` |
| `GET /api/platform/notifications/alert-rules/sources` | P · `platform.notifications.read` | `after?` | 200 señales y operadores disponibles | `GET` |
| `GET /api/platform/notifications/alert-rules/{id}` | P · `platform.notifications.read` | — | 200 regla y versiones | `GET` |
| `POST /api/platform/notifications/alert-rules` | P · `platform.notifications.manage` | `sourceRef, name, steps, guardRef, calendar, outcome` | 201 borrador | `P` |
| `PUT /api/platform/notifications/alert-rules/{id}` | P · `platform.notifications.manage` | `sourceRef, name, steps, guardRef, calendar, outcome, version` | 200 revisión | `P` |
| `POST /api/platform/notifications/alert-rules/{id}/timeline` | P · `platform.notifications.manage` | `revision, fixtureRef, range, mode` | 200 impactRef, simulación e impacto | `P` |
| `POST /api/platform/notifications/alert-rules/{id}/submit` | P · `platform.notifications.manage` | `revision, reason, version` | 200 versión y referencia de solicitud N4 | `P` |
| `POST /api/platform/notifications/alert-rules/{id}/activate` | P · `platform.notifications.manage` | `revision, approvalRef, mode, impactRef?, reason, version` | 200 activa | `P` |
| `POST /api/platform/notifications/alert-rules/{id}/pause` | P · `platform.notifications.manage` | `reason, version` | 200 pausada | `P` |
| `POST /api/platform/notifications/alert-rules/{id}/resume` | P · `platform.notifications.manage` | `revision, approvalRef, reason, version` | 200 solo nuevos | `P` |
| `GET /api/organization/automations/incidents` | B+ · `automations.read` | `search?, from, to, origin?, companyRef?, priority?, owner?, ack?, channel?, state?, after?` | 200 cursor de incidencias | `GET` |
| `GET /api/organization/automations/incidents/{id}` | B+ · `automations.read` | `after?` | 200 detalle, cronología y versión | `GET` |
| `POST /api/organization/automations/incidents/{id}/assign` | B+ · `automations.incidents.manage` | `assigneeRef, reason, version` | 200 responsable | `H` |
| `POST /api/organization/automations/incidents/{id}/acknowledge` | B+ · `automations.incidents.manage` | `version` | 200 acuse operativo | `H` |
| `POST /api/organization/automations/incidents/{id}/resolve` | B+ · `automations.incidents.manage` | `reason, evidenceRef, version` | 200 cierre operativo | `H` |
| `GET /api/platform/notifications/incidents` | P · `platform.notifications.read` | `search?, from, to, origin?, priority?, owner?, ack?, channel?, state?, after?` | 200 cursor de incidencias | `GET` |
| `GET /api/platform/notifications/incidents/{id}` | P · `platform.notifications.read` | `after?` | 200 detalle, cronología y versión | `GET` |
| `POST /api/platform/notifications/incidents/{id}/assign` | P · `platform.notifications.operate` | `assigneeRef, reason, version` | 200 responsable | `P` |
| `POST /api/platform/notifications/incidents/{id}/acknowledge` | P · `platform.notifications.operate` | `version` | 200 acuse operativo | `P` |
| `POST /api/platform/notifications/incidents/{id}/resolve` | P · `platform.notifications.operate` | `reason, evidenceRef, version` | 200 cierre operativo | `P` |

### Reglas de guardia y gestión de incidencias

Aplicar [D1 y D2](spec-parte-guardia-e-incidencias.md#centro-de-incidencias). Plataforma usa el evaluador común y su propio registro de señales y guardias sin depender de la instalación de Automations de un cliente. La simulación devuelve impacto D7. Aplicar el sello de N4 antes de activar. Proyectar en la campana exclusiva del operador los avisos vigentes de su guardia a través de la consulta de operaciones, con enlace al detalle autorizado, incluso si son informativos. Una invalidación SSE solo solicita relectura. La señal de error de eliminación de E10 solo origina la alerta opcional autorizada. Las incidencias se consultan desde el Centro por período, origen, prioridad, responsable, acuse, canal y estado. En B2B filtrar por organización, empresa y permiso del origen incluso al totalizar. En Plataforma limitar al perímetro del operador, sin abrir datos de la organización.

Registrar permisos individuales de operación de Plataforma y de gestión B2B en sus catálogos y recursos. Tomar equivale a asignarse. Revalidar al responsable, exigir permiso de reasignación y rechazar una carrera de versión con 409. Leer no acusa. Cerrar exige evidencia y nueva consulta al origen. No resolver el objeto del negocio por cerrar el seguimiento. Ante pérdida de acceso liberar la asignación y ocultar detalle, vínculos y cronología.

En K1 separar la facultad de reasignar de la toma propia. Probar ausencia de esa facultad, incluso con gestión. Solo admitir cierre manual operativo. Una incidencia de negocio se resuelve en origen, con rechazo del cierre manual. Rechazar `companyRef` en Plataforma. Para la asignación exclusiva de empresa completar el contrato E+ con la matriz de N8 antes de habilitar su salida a incidencias. Nunca otorgar permisos generales por una asignación particular.

### Errores propios

- `Notifications.Export.NotReady` · 409 si la exportación sigue en preparación
- `Notifications.Operation.Unreconciled` · 409 si quedan dudas de la fase
- `Notifications.Operation.StaleScope` · 409 al cambiar el alcance
- `Notifications.Export.Forbidden` · 403 ante revocación propia
- `Notifications.Results.InvalidRange` · 422 ante período incompatible.

**Results y Recovery.** Devolver rango y zona aplicados, fecha de corte, cobertura, numerador, denominador y gastos agrupados por moneda. Una exportación informa referencia y vencimiento. La solicitud de freno identifica el alcance registrado. La respuesta incluye generación y referencia de operación. La recuperación expone fase, prerrequisitos comprobados y motivos seguros de bloqueo.

## Datos

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| T | `AutomationResultBuckets` | `PeriodStartUtc:t, Channel:k, Purpose:k, ScopeRef:g, Currency:k, Count:i, Amount:m, SourcePosition:s` | Única período, dimensiones y moneda. Reconstruible |
| G | `NoticeHealthBuckets` | `WindowUtc:t, Family:k, ProviderRef:g, OrganizationRef:g?, OldestUtc:t?, Coverage:k, Position:s` | Índice familia y fecha, sin titulares |
| G | `NoticeOperationOrders` | `ScopeRef:g, Family:k, Kind:k, Generation:i, Reason:k, ActorRef:g, CreatedAtUtc:t, State:k` | Única generación por alcance. Conservar motivo auditable |
| G | `NoticeRecoverySteps` | `IncidentId:g, Phase:k, ScopeRef:g, TrancheRef:g, Generation:i, EvidenceRef:g, ActorRef:g, CompletedAtUtc:t?` | Única por incidente, generación, ámbito, tramo y fase. Sin contenido ni secretos |
| T | `AutomationResultExports` | `RequestedBy:g, MembershipPeriodId:g, ScopeDigest:h, Filters:j, CutoffUtc:t, FileRef:g?, ExpiresAtUtc:t, State:k` | Vínculo a StoredFiles y sujetos. Depuración y revocación |
| G | `PlatformAlertRules` | `RuleId:g, Revision:i, SourceRef:g, GuardRef:g, Steps:j, Calendar:j, Outcome:k, State:k, ApprovalRef:g?` | Única regla y revisión de Plataforma. Conservar propietarios y revisiones previas protegidas |
| G | `PlatformAlertSteps` | `RuleRevisionId:g, EpisodeId:g, StepKey:k, OccurrenceId:g, Generation:i, DueAtUtc:t, Position:s, State:k` | Un paso por ocurrencia y generación. Posición y ventana para D3 sin datos privados |
| T | `AutomationIncidents` | `Origin:k, ResourceRef:g, EpisodeId:g, State:k, AssigneeRef:g?, AcknowledgedAtUtc:t?, ClosedAtUtc:t?` | Única por ámbito, recurso, origen y episodio. Índice por estado, responsable y fecha |
| T | `AutomationIncidentEvents` | `IncidentId:g, EventKey:h, ActorRef:g?, Kind:k, Reason:k, EvidenceRef:g?, OccurredAtUtc:t` | Única clave por incidencia. Historial por fecha e ID sin texto privado |
| G | `PlatformIncidents` | `Origin:k, ResourceRef:g, EpisodeId:g, State:k, AssigneeRef:g?, AcknowledgedAtUtc:t?, ClosedAtUtc:t?` | Única por ámbito, recurso, origen y episodio. Índice por estado, responsable y fecha |
| G | `PlatformIncidentEvents` | `IncidentId:g, EventKey:h, ActorRef:g?, Kind:k, Reason:k, EvidenceRef:g?, OccurredAtUtc:t` | Única clave por incidencia. Historial por fecha e ID sin texto privado |

**Despliegue y reversión.** Reconstruir agregados hasta una posición estable. Comparar totales y moneda con un conjunto de efectos conciliados. Activar vista y después órdenes. Ante divergencia, retirar los agregados de lectura y preservar el freno efectivo mientras se reconstruyen.

**Carga y aislamiento.** Agregados incrementales, consultas acotadas y exportación por lotes. Medir con tráfico mixto, pool reducido y convivencia de versiones. Diferenciar espera de cola, base y proveedor.

## Pasos

1. Panel de organización con período, zona, origen, canal y finalidad. Separar elegibles, excluidos, aceptados, entregados, inciertos, vencidos, bajas y acuses. Mostrar costo reservado y consumido por moneda. Un recibo faltante significa desconocido. Exponer objetivos y resultados cuando el módulo dueño los declare, sin inferir causalidad comercial por abrir un mensaje.

2. Panel de Plataforma por proveedor, familia, estado y organización autorizada. Mostrar pendiente más viejo, demora por fase, saturación de conexiones, cuotas, costo, conectores atrasados e incidentes. Permitir detener admisiones, congelar canal, solicitar conciliación y reabrir gradualmente con motivo, 2FA reciente y auditoría. No hay acceso a cuerpos privados. Emergencias de notificaciones nunca detienen identidad.

3. Validar restauración, migración en ambas direcciones, duplicados, corte de transporte, doble versión, cambios de identidad y bajas. Generar el manual de operación, la matriz de adaptadores certificados y el orden de recuperación. Mantener cerrada cualquier familia sin recibos reconciliados.

## Acciones del asistente

La [matriz completa](../../spec-parte-canales.md#matriz-por-operación) está en Canales.

org_automation_results y datasets automation_channel_performance y automation_costs por período, canal, propósito y moneda. Consultas autorizadas en MCP sin exportación directa del panel. El Asistente del operador puede preparar, simular y crear el borrador D1 confirmado, sin asumir las órdenes de operación. Las órdenes de emergencia y la recuperación son de operadores.

## Aceptación de contrato

### AV-12A · Apertura por tramos

El detalle devuelve fase, ámbito, tramo habilitable, generación, requisitos y versión. La evidencia corresponde al mismo incidente, linaje, ámbito, fase y tramo. Comparar orden, versión y generación al confirmar. Repetir una clave idéntica autorizada recupera el resultado. Una orden antigua o de otro tramo no sustituye evidencia.

**Prueba.** Desde la 60 abrir la 11, conciliar un recibo tardío y volver. En la 61 intentar habilitar sin evidencia, repetir un avance confirmado y aplicar esa evidencia a otro tramo de la misma fase.

**Resultado exigido.** Conservar el contexto de retorno. Sin evidencia o con dudas queda bloqueado. Un único avance por orden válida. 409 ante ámbito obsoleto y ninguna apertura adicional. La restauración requiere conciliar supresiones y escrituras anteriores.

### AV-12B · Medición y descarga

Cada agregado expone corte, posición, cobertura, zona, numerador y denominador. Distinguir intento, aceptación, entrega, lectura y acuse. Separar monedas, preservar ausencia de dato sin convertirla en cero y proteger grupos pequeños. Las exportaciones agregadas usan la disciplina de autorización y archivo temporal de N3 con alcance propio.

**Prueba.** Inyectar recibos tardíos, repetidos y fuera de orden sobre un período incompleto en dos monedas. Retirar acceso entre generación y descarga y consultar un grupo por debajo del mínimo.

**Resultado exigido.** Un efecto aceptado mantiene un solo costo. La cobertura incompleta se ve, las monedas quedan separadas, sin razón calculada sobre denominador cero. Ni pantalla ni exportación revelan el grupo protegido o el archivo revocado.

### AV-12C · Guardia e incidencias

D1 y D2. Reutilizar D3–D7 donde corresponda. Separar señal técnica, aviso interno, incidencia compartida y boletín. Registrar la causa segura del error de eliminación de E10 sin permitir ejecutar la baja.

**Prueba y resultado exigido.** Simular degradación sostenida, guardia ausente, dos tomas y revocación del responsable. Un acuse no cierra el recurso. Ante recuperación cancelar pendientes. Caída total debe avisar por el monitor independiente y dejar un único episodio al recuperar. Probar freno y reanudación sin adelantar D7.

**Comprobación visual.** Probar guardia ausente, caída total conciliada con E10 en un episodio, recuperación que frena la escalada y transición a borrador N5. En ambas proyecciones probar toma concurrente, revocación, cierre confirmado y reaparición enlazada. No repetir envíos ni alterar la baja.

## Qué verificar al arrancar

Qué canales están certificados, versiones, cupos, señales disponibles y cómo se recupera cada entrega.

## Decisiones tomadas

Matriz de certificación, métricas explicables, frenos mínimos y recuperación con resultados de los tres accesos.

Puntos de las [revisiones](../../spec-parte-decisiones.md): NOT-006, NOT-009, NOT-018, NOT-019, NOT-025, NOT-029, NOT-032, NOT-037, NOT-039, NOT-054.

## Fuera de esta etapa

Administración de secretos desde reportes, acceso a mensajes privados o recuperación que fuerce un reenvío.

El estado de la exportación identifica el corte y el vencimiento. Aplicar el control de descarga y liberación del [archivo de N3](../n03-correo/spec.md#aceptación-de-contrato) con la autorización específica de resultados. Verificar nuevamente el alcance al abrir el flujo.

## Cómo se cierra

Comparar totales con efectos únicos y recibos tardíos. Consultar cohortes pequeñas y descargas después de revocación. Trasladar con dos copias y estados inciertos. Aislar una caída externa. Verificar los recorridos completos de las tres audiencias y la incorporación de un origen ficticio sin modificar el evaluador.

| Dado | Cuando | Entonces |
|---|---|---|
| Recibos duplicados y tardíos | Comparar agregado con historial | Contar efectos únicos, señalar cobertura y separar monedas |
| Descarga preparada | Retirar permiso entre generación y clic | Negar descarga y retirar vínculo |
| Dos frenos superpuestos | Levantar solo el del proveedor | La organización sigue bloqueada y la identidad operativa |
| Recuperación desde respaldo | Cambiar linaje con un efecto incierto | No abrir hasta resolver o aislar su alcance y reconstituir retiros |

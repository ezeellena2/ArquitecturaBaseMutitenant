# N12 · Resultados, operación y cierre integral (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n12-operacion.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

1. [N9 · Asistente y servidor MCP](n9-asistente-mcp.md), [N10 · MCP saliente y bases externas](n10-fuentes-externas.md), [N11 · Push, SMS, avisos internos, webhooks y chat](n11-canales.md). Confirmar las capacidades usadas en K0.
2. Leer el [contrato común](../2026-12-15-notificaciones-contratos.md), las [decisiones aprobadas](../2026-12-15-notificaciones.md#decisiones-y-alcance) y [orígenes e integraciones](../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [logs](../../rules/logs.md), [archivos](../../rules/archivos.md), [auditoria](../../rules/auditoria.md), [rendimiento](../../rules/rendimiento.md), [cache](../../rules/cache.md), [datos-personales](../../rules/datos-personales.md). Aplicar además las [reglas por frontera](../2026-12-15-notificaciones-verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Application/Services/Messaging/MessageQuotaGuard.cs`, `Infrastructure/Persistence/Readers/AuditEntryDatasetSource.cs`, `src/modules/assistant/components/AssistantReportCard.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

## Qué se construye

Administrar capacidad, calidad, auditoría y recuperación. Comprobar de punta a punta el programa en varias copias y destinos.

Un operador investiga un deterioro de entrega usando la referencia compartida por el administrador sin ver el cuerpo del mensaje.

**Condición de seguridad.** Una orden de freno tiene revisión ascendente. Para reabrir deben estar levantados todos los frenos aplicables. Jamás liberar una reserva incierta por antigüedad sola ni mezclar monedas. Plataforma observa salud sin reconstruir contenido.

## Pantallas

**Presentación vigente.** [V3E](../2026-12-17-notificaciones-n10-n12-diseno.md) aprobada el 17/12/2026 para 58–61 en Genérico, Nexobyte, Tower Travel y Del Sud. Pasos 11–14 de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/recorridos/v3e-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/recorridos/v3e-telefono.json). Usar `V3E-Resultados`, `V3E-Operacion`, `V3E-Detalle`, `V3E-Recuperacion` y sus pares con prefijo `M-` en el [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/estudio/V3E-Notificaciones/canvas.json). Las parejas originales conservan la trazabilidad funcional. Comprobar supresión del grupo pequeño en 234, evidencia tardía en 282 y recuperación con cola vacía en 325.

[Seguimiento de Diseño](../2026-12-15-notificaciones-diseno.md). [Versión aprobada del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/estudio/NT-Bandeja/canvas.json) (front `6cbe1dc2`). Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/recorridos/avisos-n12-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/recorridos/avisos-n12-telefono.json).

**Aprobación de producto del 16/12/2026.** Pantallas 58–61 en Genérico, Nexobyte, Tower Travel y Del Sud. Escritorio de 1440 × 900 y teléfono de 390 × 844. Incluye la vista principal y los casos alternativos del recorrido vinculado en cada tamaño. Quedan fuera las copias, otras marcas y revisiones posteriores. La implementación y las pruebas de aplicación siguen pendientes.

Pares aprobados en orden de recorrido · `NT-Resultados` / `M-NT-Resultados` · `Plat-NT-Operacion` / `M-Plat-NT-Operacion` · `NT-Detalle-Ejecucion` / `M-NT-Detalle-Ejecucion` · `Plat-NT-Recuperacion` / `M-Plat-NT-Recuperacion`.

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `NT-Resultados` | Resultados → Elegir período, zona, canal, finalidad y ámbito. Mostrar denominadores, exclusiones, consumo por moneda y cobertura. Exportar con vencimiento y control de descarga. | En móvil mostrar tendencia y detalle accesible sin gráficos obligatorios. Suprimir cohortes identificables y combinaciones que las reconstruyan. Atraso visible. |
| `Plat-NT-Operacion` | Plataforma → Operación. Comparar demora por fase, organización habilitada, familia, proveedor, presión de conexiones y pendientes. Congelar, conciliar o reabrir con motivo y prueba reciente. | En teléfono separar consulta de cambio operativo. Mostrar alcance antes de confirmar y límites aún activos. El freno comercial no desactiva Identidad. |
| `NT-Detalle-Ejecucion` | Desde resultados abrir cronología por referencia opaca, obligación, intento, recibo y motivo seguro. Vincular al origen solo con permiso. Contrastar demora prevista y real. | En teléfono un hecho por fila. Diferenciar falta de confirmación, entrega y lectura. La evidencia tardía se agrega sin borrar la incertidumbre anterior. |
| `Plat-NT-Recuperacion` | Desde incidente revisar aislamiento, linaje, posiciones, supresiones, conciliación y orden de apertura. Mostrar responsables y verificaciones pendientes, habilitar el siguiente tramo autorizado. | En móvil solo controles cuyo alcance se puede revisar completo. Evidencia faltante mantiene el bloqueo. El panel no restaura bases ni ejecuta comandos. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `NT-Resultados` | `/automatizaciones/resultados` | `F1` · `AutomationResultsPage.tsx` |
| `Plat-NT-Operacion` | `/plataforma/comunicaciones/operacion` | `F2` · `NoticeOperationsPage.tsx` |
| `NT-Detalle-Ejecucion` | `/automatizaciones/resultados/{id}` | `F3` · `AutomationTracePage.tsx` |
| `Plat-NT-Recuperacion` | `/plataforma/comunicaciones/recuperacion/{id}` | `F4` · `RecoveryChecklistPage.tsx` |

Para crear desde una ficha con ID, el alta se abre desde su listado o editor y recibe la referencia al confirmar. En ningún caso se obtiene el acceso de la URL. Validar enlaces de retorno registrados. Si se pierde el permiso, salir sin conservar la carga en caché de otro perfil.

## Contrato

Cada fila define una operación. Leer acceso, tipos, cuota, 201, 202, concurrencia y control de integración con el [contrato común](../2026-12-15-notificaciones-contratos.md). Los campos seguidos de ? son opcionales. En una lectura, la tercera columna enumera filtros. En una escritura enumera el cuerpo. El permiso efectivo incluye siempre el del origen.

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/organization/automations/results` | B+ · `automations.read` | `from, to, zone, channel?, purpose?, scope?, after?` | 200 resultados,denominadores,cobertura | `GET` |
| `GET /api/organization/automations/results/{id}/timeline` | B+ · `automations.read` | `after?` | 200 cronología autorizada | `GET` |
| `POST /api/organization/automations/results/exports` | B+ · `automations.export` | `period, dimensions, format` | 202 exportId | `H` |
| `GET /api/organization/automations/results/exports/{id}` | B+ · `automations.export` | — | 200 estado, vencimiento y motivo seguro | `GET` |
| `GET /api/organization/automations/results/exports/{id}/file` | B+ · `automations.export` | — | 200 archivo autorizado | `GET` |
| `GET /api/platform/notifications/operations` | P · `platform.notifications.read` | `period, family?, provider?, organizationRef?, page` | 200 salud y alertas | `GET` |
| `GET /api/platform/notifications/operations/{id}` | P · `platform.notifications.read` | — | 200 alcance,restricciones,versión | `GET` |
| `POST /api/platform/notifications/operations/{id}/freeze` | P · `platform.notifications.operate` | `reason, scope, version` | 200 versión y operationId | `P` |
| `POST /api/platform/notifications/operations/{id}/reconcile` | P · `platform.notifications.operate` | `reason, scope, version` | 200 versión y operationId | `P` |
| `POST /api/platform/notifications/operations/{id}/resume` | P · `platform.notifications.operate` | `reason, scope, version` | 200 versión y operationId | `P` |
| `GET /api/platform/notifications/recoveries/{id}` | P · `platform.notifications.operate` | — | 200 verificaciones,estado,version | `GET` |
| `POST /api/platform/notifications/recoveries/{id}/advance` | P · `platform.notifications.operate` | `phase, scopeRef, trancheRef, generation, evidenceRef, reason, version` | 200 versión | `P` |
| `GET /api/platform/notifications/operations/{id}/orders/{operationId}` | P · `platform.notifications.operate` | — | 200 fase y estado | `GET` |

### Errores propios

- `Notifications.Export.NotReady` · 409 si la exportación sigue en preparación
- `Notifications.Operation.Unreconciled` · 409 si quedan dudas de la fase
- `Notifications.Operation.StaleScope` · 409 al cambiar el alcance
- `Notifications.Export.Forbidden` · 403 ante revocación propia
- `Notifications.Results.InvalidRange` · 422 ante período incompatible.

**Results y Recovery.** Devolver rango y zona aplicados, fecha de corte, cobertura, numerador, denominador y gastos agrupados por moneda. Una exportación informa referencia y vencimiento. La solicitud de freno identifica el alcance registrado. La respuesta incluye generación y referencia de operación. La recuperación expone fase, prerrequisitos comprobados y motivos seguros de bloqueo.

## Datos

Diccionario del [contrato común](../2026-12-15-notificaciones-contratos.md). Cada fila nueva incorpora los campos comunes de su clase y los campos particulares indicados. Las referencias entre destinos son escalares y carecen de FK física.

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| T | `AutomationResultBuckets` | `PeriodStartUtc:t, Channel:k, Purpose:k, ScopeRef:g, Currency:k, Count:i, Amount:m, SourcePosition:s` | Única período, dimensiones y moneda. Reconstruible |
| G | `NoticeHealthBuckets` | `WindowUtc:t, Family:k, ProviderRef:g, OrganizationRef:g?, OldestUtc:t?, Coverage:k, Position:s` | Índice familia y fecha, sin titulares |
| G | `NoticeOperationOrders` | `ScopeRef:g, Family:k, Kind:k, Generation:i, Reason:k, ActorRef:g, CreatedAtUtc:t, State:k` | Única generación por alcance. Conservar motivo auditable |
| G | `NoticeRecoverySteps` | `IncidentId:g, Phase:k, ScopeRef:g, TrancheRef:g, Generation:i, EvidenceRef:g, ActorRef:g, CompletedAtUtc:t?` | Única por incidente, generación, ámbito, tramo y fase. Sin contenido ni secretos |
| T | `AutomationResultExports` | `RequestedBy:g, MembershipPeriodId:g, ScopeDigest:h, Filters:j, CutoffUtc:t, FileRef:g?, ExpiresAtUtc:t, State:k` | Vínculo a StoredFiles y sujetos. Depuración y revocación |

**Despliegue y reversión.** Reconstruir agregados hasta una posición estable. Comparar totales y moneda con un conjunto de efectos conciliados. Activar vista y después órdenes. Ante divergencia, retirar los agregados de lectura y preservar el freno efectivo mientras se reconstruyen.

**Carga y aislamiento.** Agregados incrementales, consultas acotadas y exportación por lotes. Medir con tráfico mixto, pool reducido y convivencia de versiones. Diferenciar espera de cola, base y proveedor.

## Pasos

1. Panel de organización con período, zona, origen, canal y finalidad. Separar elegibles, excluidos, aceptados, entregados, inciertos, vencidos, bajas y acuses. Mostrar costo reservado y consumido por moneda. Un recibo faltante significa desconocido. Exponer objetivos y resultados cuando el módulo dueño los declare, sin inferir causalidad comercial por abrir un mensaje.

2. Panel de Plataforma por proveedor, familia, estado y organización autorizada. Mostrar pendiente más viejo, demora por fase, saturación de conexiones, cuotas, costo, conectores atrasados e incidentes. Permitir detener admisiones, congelar canal, solicitar conciliación y reabrir gradualmente con motivo, 2FA reciente y auditoría. No hay acceso a cuerpos privados. Emergencias de notificaciones nunca detienen identidad.

3. Validar restauración, migración en ambas direcciones, duplicados, corte de transporte, doble versión, cambios de identidad y bajas. Generar el manual de operación, la matriz de adaptadores certificados y el orden de recuperación. Mantener cerrada cualquier familia sin recibos reconciliados.

### Orden de implementación

El [plan de N12](../2026-12-15-etapa-n12-operacion.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `Domain/Notifications/NoticeOperationOrder.cs` y termina la parte específica en `Infrastructure/Notifications/NoticeHealthReader.cs`. El front trabaja sobre el contrato aprobado y sus datos de prueba, con los estados de la tabla de pantallas. El registro y la verificación de cada escena figuran en [Front](../2026-12-15-etapa-n12-operacion.md#front).

## Acciones del asistente

org_automation_results y datasets automation_channel_performance y automation_costs por período, canal, propósito y moneda. Consultas autorizadas en MCP sin exportación directa del panel. No se agrega ABM operativo al Asistente. Las órdenes de emergencia y la recuperación son de operadores.

El código de la última columna enlaza cada guardado con su propio contrato. `A` permite propuesta de la aplicación. `W` suma writer sólo para el recurso y el estado autorizados. `H` reserva la acción a una persona, `P` a Plataforma, `L` indica consulta sin efectos y `T` un borde técnico. Los GET no se publican automáticamente como herramientas. Aplicar la [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp).

## Aceptación de contrato

### AV-12A · Apertura por tramos

El detalle devuelve fase, ámbito, tramo habilitable, generación, requisitos y versión. La evidencia corresponde al mismo incidente, linaje, ámbito, fase y tramo. Comparar orden, versión y generación al confirmar. Repetir una clave idéntica autorizada recupera el resultado. Una orden antigua o de otro tramo no sustituye evidencia.

**Prueba.** Desde la 60 abrir la 11, conciliar un recibo tardío y volver. En la 61 intentar habilitar sin evidencia, repetir un avance confirmado y aplicar esa evidencia a otro tramo de la misma fase.

**Resultado exigido.** Conservar el contexto de retorno. Sin evidencia o con dudas queda bloqueado. Un único avance por orden válida. 409 ante ámbito obsoleto y ninguna apertura adicional. La restauración requiere conciliar supresiones y escrituras anteriores.

### AV-12B · Medición y descarga

Cada agregado expone corte, posición, cobertura, zona, numerador y denominador. Distinguir intento, aceptación, entrega, lectura y acuse. Separar monedas, preservar ausencia de dato sin convertirla en cero y proteger grupos pequeños. Las exportaciones agregadas usan la disciplina de autorización y archivo temporal de N3 con alcance propio.

**Prueba.** Inyectar recibos tardíos, repetidos y fuera de orden sobre un período incompleto en dos monedas. Retirar acceso entre generación y descarga y consultar un grupo por debajo del mínimo.

**Resultado exigido.** Un efecto aceptado mantiene un solo costo. La cobertura incompleta se ve, las monedas quedan separadas, sin razón calculada sobre denominador cero. Ni pantalla ni exportación revelan el grupo protegido o el archivo revocado.

## Qué verificar al arrancar

N11 y matriz de certificación de canales. Reunir versiones habilitadas, cuotas, dependencias reales, telemetría y condiciones de recuperación de cada entrega.

## Decisiones tomadas

Matriz de certificación, métricas explicables, frenos mínimos y recuperación con resultados de los tres accesos.

Trazabilidad de los criterios en la [matriz de correcciones](../2026-12-16-notificaciones-trazabilidad.md). NOT-006, NOT-009, NOT-018, NOT-019, NOT-025, NOT-029, NOT-032, NOT-037, NOT-039, NOT-054.

## Fuera de esta etapa

Administración de secretos desde reportes, acceso a mensajes privados o recuperación que fuerce un reenvío.

El estado de la exportación identifica el corte y el vencimiento. Aplicar el control de descarga y liberación del [archivo de N3](n3-correo.md#aceptación-de-contrato) con la autorización específica de resultados. Verificar nuevamente el alcance al abrir el flujo.

## Cómo se cierra

Comparar totales con efectos únicos y recibos tardíos. Consultar cohortes pequeñas y descargas después de revocación. Trasladar con dos copias y estados inciertos. Aislar una caída externa. Verificar los recorridos completos de las tres audiencias y la incorporación de un origen ficticio sin modificar el evaluador.

| Dado | Cuando | Entonces |
|---|---|---|
| Recibos duplicados y tardíos | Comparar agregado con historial | Contar efectos únicos, señalar cobertura y separar monedas |
| Descarga preparada | Retirar permiso entre generación y clic | Negar descarga y retirar vínculo |
| Dos frenos superpuestos | Levantar solo el del proveedor | La organización sigue bloqueada y la identidad operativa |
| Recuperación desde respaldo | Cambiar linaje con un efecto incierto | No abrir hasta resolver o aislar su alcance y reconstituir retiros |

## Requisitos previos

K0 confirma el inventario de fuentes, destino y módulos. Diseño coteja las escenas con la versión aprobada. K1 publica el contrato y sus ejemplos. En [verificación](../2026-12-15-notificaciones-verificacion.md) se distingue lo que requiere proveedor o dispositivo real.

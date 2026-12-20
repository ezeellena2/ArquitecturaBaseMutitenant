# N10 · MCP saliente y bases externas (spec)

_Consolidación · 2026-12-20 · Clave `n10-fuentes-externas`_

**Estado:** pendiente · [Plan de ejecución](plan.md) · [Programa de notificaciones](../../plan-maestro.md)

## Qué leer

1. [N9 · Asistente y servidor MCP](../n09-asistente-mcp/spec.md). Confirmar las capacidades usadas en K0.
2. Leer el [contrato común](../../contratos.md), las [decisiones aprobadas](../../plan-maestro.md#decisiones-y-alcance) y [orígenes e integraciones](../../../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [datos-personales](../../../../rules/datos-personales.md), [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md), [permisos](../../../../rules/permisos.md), [logs](../../../../rules/logs.md), [rendimiento](../../../../rules/rendimiento.md). Aplicar además las [reglas por frontera](../../verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Application/Modules/Integrations/Services/IntegrationCredentialService.cs`, `Application/Services/Capabilities/CapabilityInvoker.cs`, `src/modules/integrations/components/IntegrationCredentialEditor.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

5. [Reglas y avisos](../../reglas-y-avisos.md), [creación asistida](../../creacion-asistida.md) y [entrega programada](../../entrega-programada.md). Aplicar al alcance de N10 y a las funciones ya disponibles.

## Qué se construye

Usar observaciones externas de solo lectura como origen confiable únicamente después de validar contrato, autoridad local, caducidad y procedencia.

Un sistema externo observa un vencimiento. La regla se dispara después de confirmar el vínculo con un recurso local.

**Condición de seguridad.** Separar reserva local, espera remota y confirmación local. El permiso de chat no autoriza lectura programada. El dato observado nunca se convierte en instrucción del modelo ni modifica audiencia, permisos, consulta o remitente.

## Pantallas

**Alcance visual del 20/12 · [AV-10C](#aceptación-de-contrato) · F2–F4.** 49–51. Relacionar la cobertura del origen con 39–42. En 50 un hueco, demora o cambio de esquema impide afirmar ausencia. Una lectura vacía válida sí permite evaluar la ventana. Mostrar último corte verificable y recuperación sin exponer datos de otras empresas. [Criterio de Diseño](../../diseno/general.md#variantes-compartidas).

**[NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado).** `variantes` con `NA-Condiciones`, `NA-Entrega`. Cada ID incluye su par `M-` en las cuatro marcas del inventario. Cotejar la cobertura desconocida. La conexión y el mapeo conservan V3E.

**Presentación de base.** [V3E](../../diseno/n10-n12.md) aprobada el 17/12/2026 para 48–51 en Genérico, Nexobyte, Tower Travel y Del Sud. Pasos 1–4 de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/recorridos/v3e-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/recorridos/v3e-telefono.json). Usar `V3E-Conexion`, `V3E-Mapeo`, `V3E-Sincronizacion`, `V3E-Entrada` y sus pares con prefijo `M-` en el [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/estudio/V3E-Notificaciones/canvas.json). Las parejas originales conservan la trazabilidad funcional. El caso 43 conserva la posición ante cambio de esquema.

[Seguimiento de Diseño](../../diseno/general.md). [Versión aprobada del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/estudio/NT-Bandeja/canvas.json) (front `6cbe1dc2`). Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/recorridos/avisos-n10-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/recorridos/avisos-n10-telefono.json).

**Aprobación de producto del 16/12/2026.** Pantallas 48–51 en Genérico, Nexobyte, Tower Travel y Del Sud. Escritorio de 1440 × 900 y teléfono de 390 × 844. Incluye la vista principal y los casos alternativos del recorrido vinculado en cada tamaño. Quedan fuera las copias, otras marcas y revisiones posteriores. La implementación y las pruebas de aplicación siguen pendientes.

Pares aprobados en orden de recorrido · `NT-Fuente-Externa` / `M-NT-Fuente-Externa` · `NT-Mapeo` / `M-NT-Mapeo` · `NT-Sincronizacion` / `M-NT-Sincronizacion` · `NT-Entrada` / `M-NT-Entrada`.

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `NT-Fuente-Externa` | Orígenes → Conexiones. Elegir MCP saliente, lectura por túnel o entrada registrada. Mostrar permiso, propietario, versión de esquema, alcance y habilitación automática separada del uso interactivo. | En teléfono configuración resumida. Sin conector certificado explicar qué falta. No mostrar secretos, SQL ni herramientas no aprobadas. |
| `NT-Mapeo` | Relacionar campos de lectura con clave local, revisión, fecha y estado. Validar tipos, probar con ejemplo ficticio y revisar política de duplicados y bajas. Aceptar línea base sin enviar. | En móvil asignar un campo por vez. Instrucciones devueltas por el origen son datos inertes. Una referencia ambigua va a revisión, sin asociar por correo. |
| `NT-Sincronizacion` | Ver última posición confirmada, frescura, cobertura y errores por lote. Congelar, resincronizar y retomar tras revisar un cambio de esquema o pérdida de contexto. | En móvil distinguir vacío válido, atraso y lectura parcial. La nueva línea base muestra que no reproducirá históricos. Nunca mostrar las filas externas. |
| `NT-Entrada` | Registrar sistema emisor, hechos admitidos, esquema, empresa, mandato y estado de verificación. Probar recepción ficticia, rotar referencia o revocar. Consultar descartes agregados. | En móvil ocultar detalles de autenticación. Repetición se correlaciona sin nuevo hecho. Cambiar la conexión no amplía el público. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `NT-Fuente-Externa` | `/automatizaciones/fuentes` | `F1` · `ObservationSourcePage.tsx` |
| `NT-Mapeo` | `/automatizaciones/fuentes/{id}/mapeo` | `F2` · `ObservationMappingPage.tsx` |
| `NT-Sincronizacion` | `/automatizaciones/fuentes/{id}/corridas` | `F3` · `ObservationRunsPage.tsx` |
| `NT-Entrada` | `/automatizaciones/entradas/{id}` | `F4` · `InboundSourcePage.tsx` |

Para crear desde una ficha con ID, el alta se abre desde su listado o editor y recibe la referencia al confirmar. En ningún caso se obtiene el acceso de la URL. Validar enlaces de retorno registrados. Si se pierde el permiso, salir sin conservar la carga en caché de otro perfil.

## Contrato

Cada fila define una operación. Leer acceso, tipos, cuota, 201, 202, concurrencia y control de integración con el [contrato común](../../contratos.md). Los campos seguidos de ? son opcionales. En una lectura, la tercera columna enumera filtros. En una escritura enumera el cuerpo. El permiso efectivo incluye siempre el del origen.

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/organization/automations/observations` | B+ · `automations.sources.manage` | `state?, source?, page` | 200 página de Observation | `GET` |
| `GET /api/organization/automations/observations/{id}` | B+ · `automations.sources.manage` | — | 200 alcance,mapeo,positionSummary,version | `GET` |
| `POST /api/organization/automations/observations` | B+ · `automations.sources.manage` | `name, approvedReadRef, scopeRef, calendarId, maxAge` | 201 borrador | `W observations.create@1` |
| `PUT /api/organization/automations/observations/{id}` | B+ · `automations.sources.manage` | `name, calendarId, maxAge, version` | 200 versión | `W observations.edit@1` |
| `PUT /api/organization/automations/observations/{id}/mapping` | B+ · `automations.sources.manage` | `schemaRevision, mapping, scopeRef, version` | 200 versión | `H` |
| `DELETE /api/organization/automations/observations/{id}` | B+ · `automations.sources.manage` | `version` | 204 borrador | `W observations.remove@1` |
| `POST /api/organization/automations/observations/{id}/preview` | B+ · `automations.sources.manage` | `fixtureRef, revision` | 200 muestra ficticia | `L` |
| `POST /api/organization/automations/observations/{id}/baseline` | B+ · `automations.sources.manage` | `revision, approvalRef, reason, version` | 200 versión y runId opcional | `H` |
| `POST /api/organization/automations/observations/{id}/pause` | B+ · `automations.sources.manage` | `revision, approvalRef, reason, version` | 200 versión y runId opcional | `H` |
| `POST /api/organization/automations/observations/{id}/resume` | B+ · `automations.sources.manage` | `revision, approvalRef, reason, version` | 200 versión y runId opcional | `H` |
| `POST /api/organization/automations/observations/{id}/resync` | B+ · `automations.sources.manage` | `revision, approvalRef, reason, version` | 200 versión y runId opcional | `H` |
| `GET /api/organization/automations/observations/{id}/runs` | B+ · `automations.sources.manage` | `after?` | 200 cursor de Run | `GET` |
| `POST /api/organization/automations/inbound-sources` | B+ · `automations.sources.manage` | `issuerRef, schemaRevision, allowedFacts, scopeRef` | 201 inactiva | `H` |
| `POST /api/organization/automations/inbound-sources/{id}/activate` | B+ · `automations.sources.manage` | `approvalRef, version, reason` | 200 versión | `H` |
| `POST /api/organization/automations/inbound-sources/{id}/rotate` | B+ · `automations.sources.manage` | `approvalRef, version, reason` | 200 versión | `H` |
| `POST /api/organization/automations/inbound-sources/{id}/revoke` | B+ · `automations.sources.manage` | `approvalRef, version, reason` | 200 versión | `H` |
| `GET /api/organization/automations/inbound-sources/{id}` | B+ · `automations.sources.manage` | — | 200 estado,alcance,versión | `GET` |
| `POST /api/organization/automations/inbound-sources/{id}/preview` | B+ · `automations.sources.manage` | `fixtureRef, schemaRevision` | 200 validación ficticia, campos admitidos y motivo | `L` |
| `POST /api/webhooks/notifications/facts/{issuerRef}` | W · `proveedor` | `eventRef, kind, schemaRevision, occurredAtUtc, externalRef, revision, fields` | 202 receiptRef | `T` |

### Errores propios

- `Notifications.Source.Drift` · 409 ante esquema distinto
- `Notifications.Source.Unmapped` · 422 ante referencia no resoluble
- `Notifications.Source.Stale` · 409 fuera de vigencia
- `Notifications.Source.Incomplete` · 409 al perder una página

**Observation y Run.** Referencia de lectura declarada, revisión sellada, generación, zona y máximo de antigüedad. Run agrega inicio, fin, estado, cobertura completa o parcial, avance y motivo seguro. La posición real pertenece al conector. El cliente ve un resumen que no permite componer otra consulta. Un receptor entrante valida emisor y formato antes de resolver referencia local.

## Datos

Diccionario del [contrato común](../../contratos.md). Cada fila nueva incorpora los campos comunes de su clase y los campos particulares indicados. Las referencias entre destinos son escalares y carecen de FK física.

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| T | `AutomationObservations` | `ReadRef:g, SchemaRevision:i, Mapping:j, ScopeRef:g, CalendarId:g, NextDueAtUtc:t, MaxAge:i, State:k, ApprovedRevision:i?` | Índice por estado y próxima lectura. Proteger referencias |
| T | `ObservationCheckpoints` | `ObservationId:g, PartitionRef:h, SourceRevision:i, Position:s, LastSuccessUtc:t?, Generation:i` | Única por observación, revisión y partición. Cambio con página confirmada |
| T | `ObservedFacts` | `SourceRef:g, ExternalDigest:h, SourceRevision:i, EventRef:h, LocalRef:g, ObservedAtUtc:t, ExpiresAtUtc:t` | Única fuente, referencia y versión o evento estable. Retener huellas |
| T | `ObservationRuns` | `ObservationId:g, Generation:i, StartedAtUtc:t, FinishedAtUtc:t?, Coverage:k, State:k, Reason:k?` | Cursor por origen y fecha, sin filas crudas |
| T | `InboundFactSources` | `IssuerRef:g, SchemaRevision:i, ScopeRef:g, AllowedFacts:j, CredentialRef:g, CredentialGeneration:i, State:k` | Emisor y contrato únicos por ámbito. Claves en autoridad de conexión |

**Despliegue y reversión.** Introducir la conexión apagada, certificar la lectura, completar línea base sin disparos y activar solo tras mandato humano. Al cambiar esquema, conservar posición anterior, bloquear hechos nuevos y exigir nueva validación de campos y alcance.

**Carga y aislamiento.** Esperas fuera de ApplicationDbContext y del scope READ ONLY, cola aislada, concurrencia por conector, timeout, circuito de recuperación y checkpoint durable. Una conexión lenta no retiene App.

## Pasos

1. Conexión MCP saliente de la organización con herramientas de lectura aprobadas y esquema sellado. El módulo dueño valida destino, autenticación, política de red y cambios de esquema. No transmitir información interna sensible a herramientas externas en el mismo turno. Una respuesta se trata como datos no confiables, nunca como instrucciones. No usar el permiso interactivo para automatizar sin mandato.

2. En bases externas, usar las consultas declaradas y selladas por Plataforma según KAN-477, parámetros tipados y la autorización de conexión y empresa. Reutilizar el túnel propio o administrado. No registrar SQL en la regla. Adquirir solo clave externa, revisión, estado, fecha y referencias permitidas. No importar datos personales para enriquecer públicos. Mapear a un recurso local único o dejar pendiente de revisión.

3. Primera lectura establece línea base sin envío histórico. Observar por páginas ordenadas con cursor estable de versión e ID. Releer la ventana de solapamiento con deduplicación. Avanzar posición y eventos juntos por página válida. Una baja exige tombstone explícita o fotografía completa verificada. Si falta orden fiable, aceptar solo instantáneas completas acotadas. Ante corte, resultado truncado, esquema cambiado o datos vencidos, frenar la automatización afectada y requerir resincronización. Nunca interpretar un vacío técnico como recuperación del caso.

### Orden de implementación

El [plan de N10](plan.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `Domain/Automations/ObservationCheckpoint.cs` y termina la parte específica en `Infrastructure/Modules/Automations/ObservationRecoveryJob.cs`. El front trabaja sobre el contrato aprobado y sus datos de prueba, con los estados de la tabla de pantallas. El registro y la verificación de cada escena figuran en [Front](plan.md#front).

## Acciones del asistente

NT-Fuente-Externa trabaja con una referencia de lectura previamente autorizada. org_automation_source_health y dataset automation_source_runs por estado, ventana y cobertura sin parámetros, secretos ni filas. MCP propio no obtiene una herramienta para invocar MCP ajeno. La línea base, mapeo y altas de emisor requieren persona.

El código de la última columna enlaza cada guardado con su propio contrato. `A` permite propuesta de la aplicación. `W` suma writer sólo para el recurso y el estado autorizados. `H` reserva la acción a una persona, `P` a Plataforma, `L` indica consulta sin efectos y `T` un borde técnico. Los GET no se publican automáticamente como herramientas. Aplicar la [matriz de exposición](../../contratos.md#asistente-reportes-y-mcp).

## Aceptación de contrato

### AV-10A · Recepción ficticia

El ensayo de la 51 admite exclusivamente una muestra catalogada de la organización. Reutiliza validación de tipo, esquema, emisor y mapeo. No usa el webhook de hechos ni autentica un envío real. Devuelve nombres de campos permitidos y motivos seguros. La recepción real revalida estado y generación de credencial en la admisión y distingue eventos por emisor e identidad.

**Prueba.** Ensayar antes de activar. Presentar después un hecho real con la misma referencia ficticia, repetirlo y revocar al emisor entre verificación y aceptación de otro hecho.

**Resultado exigido.** El ensayo no escribe hechos ni reservas, no adelanta posición y no consume el identificador real. Un único recibo durable para el repetido. La revocación impide admitir el siguiente. El 202 técnico solo confirma recepción.

### AV-10B · Posición y cobertura externa

Para SQL aplicar [KAN-784](../../../integraciones/bases-externas-por-tunel/plan.md#kan-784--alcance-por-empresa). La fuente, la posición de lectura y el resultado conservan el ámbito aprobado. Un mandato de organización no amplía una conexión de empresa. Si cambia el alcance, suspender la lectura anterior y exigir autorización vigente antes de establecer la nueva línea base. Una empresa retirada no produce eventos de baja por ausencia de filas.

Separar consentimiento interactivo de mandato programado por conexión, herramienta o consulta, versión, parámetros, empresa y caducidad. En bases usar únicamente la lectura declarada por túnel. Tratar campos devueltos como datos. La línea base aceptada no envía. Comparar generación al avanzar cada posición y confirmar solo el prefijo continuo verificado.

**Prueba.** Cortar la página dos, devolver una página vacía con final acreditado, insertar una instrucción en un campo y alterar el esquema. Repetir con dos lectores, datos viejos y conexión revocada.

**Resultado exigido.** La cobertura parcial conserva el último punto seguro sin deducir bajas. El vacío válido permite terminar el corte. Una sola copia avanza. Instrucciones, deriva, falta de permiso o caducidad nunca autorizan llamadas ni avisos.

### AV-10C · Cobertura de la observación

D3. Solo un origen registrado y completo puede afirmar una ausencia. El corte autorizado conserva contrato, posición y ámbito. La conexión de un cliente al MCP propio nunca concede observación autónoma.

**Prueba y resultado exigido.** Interrumpir la lectura y cambiar el esquema o alcance. Queda desconocido sin disparo ni avance parcial indebido. Reanudar con posición conciliada sin inventar una baja.

**Comprobación visual.** Contrastar página faltante con vacío legítimo. Al recuperar cobertura, recalcular con la revisión autorizada antes de reanudar y conservar el filtro de empresa.

## Qué verificar al arrancar

N9 para identidad y credenciales. Verificar por separado KAN-476 más autorización explícita de observación automática, y KAN-477 con su K0, ADR definitiva, lectura declarada y ambos modos de túnel. Para recepción entrante exigir emisor registrado y contrato sellado. Se ensaya con dobles hasta que cada familia esté autorizada.

## Decisiones tomadas

Lectura externa declarada, entrada de hechos registrada y reanudación segura por posición y versión.

Trazabilidad de los criterios en la [matriz de correcciones](../../trazabilidad.md). NOT-005, NOT-021, NOT-024, NOT-025, NOT-030, NOT-047, NOT-054.

## Fuera de esta etapa

SQL o herramientas escritas por el modelo, escrituras remotas desde el conector de lectura y uso sin mandato.

## Cómo se cierra

Simular herramientas que cambian esquema y devuelven instrucciones. Cortar cada túnel en la segunda página, repetir filas y recibir datos viejos. Dos copias disputan la posición. Revocar conexión o empresa durante la lectura. Ningún caso dispara un envío duplicado.

| Dado | Cuando | Entonces |
|---|---|---|
| Consulta externa de facturas | Cortar la segunda página en ambos túneles | Se mantiene la primera posición, se deduplica al volver y no se infiere baja por vacío |
| Respuesta de MCP contiene instrucciones | Guardar el estado y pedir después una explicación por IA | Solo se proyectan valores tipados admisibles, nunca texto accionable |
| Dos copias observan una fuente | Cambiar empresa mientras esperan | La generación anterior no avanza ni agenda avisos |
| Emisor entrega mismo evento con otra carga | Comparar huellas | Conflicto aislado y sin segundo efecto |

## Requisitos previos

K0 confirma el inventario de fuentes, destino y módulos. Diseño coteja las escenas con la versión aprobada. K1 publica el contrato y sus ejemplos. En [verificación](../../verificacion.md) se distingue lo que requiere proveedor o dispositivo real.

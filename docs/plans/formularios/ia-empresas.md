# IA por empresa · Consultas externas y gasto

**Estado:** pendiente · propuesta para revisar antes de K0. Complementa la [spec del traspaso 22](ampliaciones-traspaso-22.md) y el [plan de evaluación](../2026-12-17-ia-empresas.md). No habilita desarrollo, despliegue ni pruebas con proveedores.

## Qué leer ✓

[Asistente](../../features/asistente.md), [turnos](../../features/asistente-turnos.md), [configuración](../../features/asistente-configuracion.md), [conversaciones](../../features/asistente-conversaciones.md), [multitenancy](../../architecture/multitenancy.md), ADR [0064](../../decisions/0064-reglas-de-toda-la-ia.md), [0074](../../decisions/0074-ia-integral-reportes-y-mcp.md) y [0079](../../decisions/0079-conexiones-mcp-salientes-del-asistente.md). Conservar [D1–D4 y KAN-784](../2026-12-07-bases-externas-por-tunel.md) y [el orden de las entregas](ampliaciones-traspaso-22.md#secuencia-de-implementación).

## Qué se construye

Una empresa selecciona un origen SQL Server, objetos, columnas y condiciones. Una persona habilitada pregunta en Inicio. Recibe una lista corta o un conteo verificable, una aclaración o una explicación de por qué no se puede responder. La organización decide destino y financiación del texto dentro de la oferta habilitada. Plataforma controla el prepago por separado. Todas las operaciones son propuestas salvo las rutas indicadas como existentes.

## Pantallas ✓

Segunda pasada en el [Estudio del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/b29c101fe49e24dd003e2ee2de6d7cdaf265f959/docs/design/estudio/IA-Empresas). Para cada sufijo hay dos tableros, `IA-` y `M-IA-`. Recorridos `ia-{dueno,empleado,admin}-{escritorio,telefono}`. Conservar V1E, V2G, BX y T22R. Los pares nuevos son propuestas. La aceptación visual de T22R para SQL sigue condicionada a K0.

| Persona | Pantallas | Prueba de uso propuesta |
|---|---|---|
| Lucía, dueña | Conexion, Tunel, Prueba, Origen, Campos, Reglas, Revision, Aprobada, Estructura, Conocimiento | En ambos túneles confirmar identidad, probar lectura, buscar una vista. Recorrer las solapas, volver con el teclado, corregir el filtro, comparar un conflicto, cancelar la salida. Simular cambio de esquema y revisar una propuesta. |
| Bruno, empleado | Pregunta, Aclarar, Resultado, Detalle, Corregir, Clientes, Limite, Cambio | Aclarar poco stock, ordenar y paginar, distinguir parcial, vacío y dato anterior. Corregir una vez y, opcionalmente, proponer. Cancelar conserva estado. Cambiar descarta el contexto. |
| Lucía, administradora | Proveedor, Claves, Modelos, Evaluacion, Privacidad, Accesos, Ensayo, Uso, Costos | Comparar la misma tarea, revisar pagador y permisos, recuperar intento, probar rotación, volver a Uso, reconciliar períodos y monedas sin sumar dos fuentes. |
| Martín, operador | Plataforma, caso independiente en la guía de administración | Sesión exclusiva de Plataforma. Ver saldo común, alerta y topes. Sin navegación desde Organización, conversaciones ni secretos. Para asistencia puntual rige T22R-Asistencia. |

## Contrato ✓

Borrador para K1. Los prefijos de organización y Plataforma son `/api/organization` y `/api/platform`. SQL usa el sufijo propuesto `/external-databases` (X) y el Asistente `/assistant` (A). Mantener los DTO y rutas actuales donde existan. Congelar nombres, perfiles de las trece cuotas existentes y errores localizados con OpenAPI antes de paralelizar. El servidor deriva la organización, operador y pertenencia. El cliente expresa la elección de empresa, nunca la autoridad.

- **Alta** con `requestId, scopeKind, companyId, name, engine, tunnelMode, destination, credentialInput`. Exigir `Company` con empresa activa o `Organization` explícita. No inferir un alcance por ausencia de empresa. Respuesta con id, alcance, revisión, estado, presencia de credencial y huella pública. Los secretos son de solo escritura y viajan solo al custodio designado. Un alta no descubre datos. Al editar exigir versión y revalidar la identidad si cambió el destino.
- **Catálogo** paginado con búsqueda, esquema, clase de objeto, identificadores opacos de campos, tipo, nulabilidad y capacidades permitidas. Sin filas de muestra. El administrador obtiene metadatos mediante una sonda acotada. DAB solo describe entidades publicadas. Descubrir una tabla nueva nunca la autoriza.
- **Lectura** con `connectionId, revision, objectId, projection, filterableFields, sortableFields, requiredPredicates, allowedOperations, definitions, schemaHash`. Aprobación explícita sobre versión y huella calculada por servidor. Predicados tipados con operadores cerrados, valores parametrizados y tratamiento de nulos. Sin texto ejecutable. Cambio incompatible suspende el uso, conserva el borrador y requiere nueva prueba y aprobación.
- **Turno** existente. El modelo solo propone `list | count | clarify`, identificador de lectura y condiciones tipadas con el fragmento de pregunta que las justifica. El servidor decide contexto, operación permitida, interpretación final y límites. Devuelve al portal `status, sourceLabel, revision, company, appliedFilters, occurredAtUtc, rows | count, nextCursor` según corresponda. Ocultar predicados reservados y valores sensibles. Cursor ligado al actor, ámbito, filtros, orden estable e identidad de revisión. Cada página exige permiso vigente. Sin resultados persistentes por defecto. Un historial autorizado muestra la hora y el alcance anteriores, sin volver a consultar ni enviar filas al proveedor. Actualizar inicia una consulta nueva.
- **Conocimiento** con `readingId, version, term, proposedMeaning, typedMapping?, status`. Enviar solo la definición revisada por la persona. El administrador valida tipo, equivalencias, códigos y condiciones antes de publicar. Descartar, revocar o volver a una definición anterior genera una decisión auditable. El texto descriptivo solo orienta. Para ejecutar un significado necesita un mapeo tipado aprobado.
- **Uso** con período UTC semiabierto, moneda, modalidad y revisión de clave opaca. Devolver estimado, reportado, reservas, alcance del desglose, fuente, hora del último éxito, estado parcial y promedio con cantidad comparable. Reservar antes de gastar. Un intento incierto sigue pendiente. `Actualizar` refresca el gasto sin comprar créditos ni enviar otra consulta.
- **Respuestas** 200/201 o 202 recuperable por `requestId`. POST con efecto y pruebas con `Idempotency-Key` ligado a actor, ámbito, operación y contenido. PUT versionado. ProblemDetails con `code` y `traceId`. Entrada inválida 400, falta de permiso 403, ajeno o módulo ausente 404, versión o reutilización incompatible 409, cuota 429 y dependencia indisponible 503. Aclaración y cero coincidencias son resultados válidos distintos. Error o interrupción nunca equivalen a cero.

## Datos ✓

PostgreSQL mantiene la autoridad. Resolver ubicación con H01 y recuperación con H07. Conexión, lectura, versión, autorización, catálogo y definición son privados, `ITenantOwned`, RLS forzada y claves compuestas por organización. Un vínculo con empresa conserva la referencia aunque se suspenda. Incluir empresa efectiva, permisos, conexión, versión, destino y huella en toda resolución, caché y mensaje que corresponda. Ante baja, traslado o revocación, invalidar mandatos y copias. Revalidar al recibir **y** entregar. Una respuesta tardía se descarta aun cuando el proveedor haya cobrado.

Credenciales SQL, MCP, túnel, inferencia y gestión de costos con protección y rotación separadas. La clave administrativa nunca llega al navegador, al modelo ni al proceso de inferencia. Solo eventos técnicos, ids opacos, decisión y cantidades permitidas. Sin secretos, preguntas, SQL, enlaces, filas ni datos personales en trazas. Definir retención, borrado, cierre de organización y restauración por revisión antes del piloto.

## Pasos ✓

1. Seleccionar empresa y conexión. Si A/Norte y A/Sur comparten una tabla, exigir una vista restringida o una clave de partición confiable asociada por el administrador a la empresa local. El servidor impone esa condición incluso al contar. Sin partición demostrable, bloquear. Una conexión general solo habilita datos comunes aprobados o lecturas con partición. Nunca sumar empresas por omisión.
2. Resolver catálogo mínimo, permisos y límites localmente. Clasificar la intención sin filas. El modelo recibe la pregunta autorizada, aliases y tipos imprescindibles, definiciones aprobadas y herramientas acotadas. Advertir que una pregunta puede contener información sensible. Filtrar o detener antes de enviar según política. Revalidar consentimiento si cambia el destino.
3. Contrastar la propuesta con los términos de la pregunta, números, fechas, negaciones y códigos. Si la cobertura no es comprobable, mostrar la interpretación y pedir confirmación antes de ejecutar. Para expresiones desconocidas pedir aclaración. No confiar en una puntuación del propio modelo. No existe una garantía general de interpretación libre.
4. Aplicar ámbito ∧ política fija ∧ filtro autorizado del usuario. Detectar contradicciones o campos reservados antes de consultar. Validar respuesta, revisión, cantidad, tamaño, tipos y origen. Construir la respuesta en el portal sin nueva inferencia. Un listado parcial no sirve como conteo.
5. Separar corrección de publicación. Aceptar una sugerencia nunca amplía datos, permisos, canales ni alcance. Repetir los casos de referencia al cambiar una definición, el esquema o el modelo. La publicación afecta solo consultas nuevas.

## Acciones del asistente ✓

Solo negocio con módulo y permisos vigentes. Las operaciones externas se excluyen del servidor MCP entrante por el destino, la identidad y el turno interactivo. No crear datasets de reportes para este piloto. La clave técnica no suplanta al empleado.

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|
| GET X, X/{id} y X/{id}/objects | Organización, bases externas, `externaldatabases.manage` y alcance | Solo pantalla. Descubrir exige prueba vigente | Metadatos paginados, sin secretos | Descripción administrativa acotada si se elige DAB | A/B y búsqueda, B1 |
| POST X, PUT X/{id}, POST X/{id}/identity, checks o suspension | Mismo alcance. Asistencia de Plataforma solo por D4 | Pantalla, confirmación explícita, sin agente para credenciales | Estado y revisión, sin filas | Prueba del destino autorizado | Certificado y 409, B1 |
| PUT X/{id}/readings/{rid}, POST …/approval | Administración de conexión y alcance | Selección y aprobación humanas | Lectura declarativa versionada | Herramientas y esquema sellados si aplica | Campo vedado y cambio de esquema, B2 |
| POST A/conversations/{id}/messages, GET A/conversations/{id}, POST A/turns/{id}/pages propuesto | `assistant.use` + autorización específica de lectura y empresa. Si aplica, módulo MCP autorizado | `external.list.v1` o `external.count.v1` de solo lectura. Confirmar interpretación dudosa en Inicio | Resultado efímero. Proteger también historial y exportación | Una tanda saliente predefinida o lector SQL | Revocar durante ejecución y reanudar, B3 |
| POST X/{id}/readings/{rid}/suggestions | Mismo permiso para consultar. Propuesta opcional | Confirmar texto depurado en la pantalla, nunca publicar desde el chat | Solo definición | Ninguno por privacidad | Dos empresas y propuesta maliciosa, B4 |
| PUT …/definitions/{id}, POST …/approval o revocation | Administración de conexión y alcance | Edición, descarte y publicación humanos | Historial de versiones | Ninguno. Definición local | Cambio concurrente y reversión, B4 |
| GET y PUT A/settings, POST …/checks, GET …/checks/{requestId} y …/changes/{requestId} | `assistant.configure` o permiso de configuración de Plataforma en su espacio | Modelo, alta, rotación y revocación en pantalla. Ensayo sintético. Probar datos exige además lectura | Estado sin clave | Sin MCP. Inferencia controlada | Intento incierto y cambio de proveedor, B5 |
| GET A/usage, POST A/usage/refresh propuesto | Organización con `assistant.configure` o Plataforma con `PlatformPermissions.Assistant.Read` en su ruta. Definir autorización de actualización al congelar contrato | Actualización explícita acotada, sin recargar saldo | Registro y extracto sin texto | Sin MCP por ser información financiera | Moneda, demora y redondeo, B6 |
| Conciliación, alertas y cierre, sin ruta pública | Trabajador con mandato, organización y revisión verificadas | Sin acción del chat | Importes técnicos y estado | Consulta financiera separada del MCP | Reentrega, rotación y baja, B6 |

## Qué verificar al arrancar ✓

- Releer la secuencia aprobada y los permisos efectivos. Revisar contratos en ambas versiones. Registrar tareas, rutas y tableros definitivos en la etapa correspondiente después del visto bueno. Distinguir el ensayo ficticio del ensayo sobre datos.
- Comparar conteos SQL con los del [plan](../2026-12-17-ia-empresas.md). Verificar negativa, visibilidad antes de contar, filtro omitido y cierre ante duda. Asegurar que un campo excluido tampoco permita ordenar, confirmar su existencia, filtrar o inferirlo por diferencias.
- Recuperar con el mismo actor y ámbito. Probar dos réplicas, una sin Redis, respuesta fuera de orden, empresa retirada, módulo retirado y versión anterior. Conservar turnos normales de Inicio, voz y canales existentes.

## Decisiones tomadas

D1–D4 y alcance opcional por empresa, sin ampliar por omisión. Constructor de lectura sujeto a K0. Acceso de Plataforma separado. Para los lienzos de esta propuesta, las cuatro solapas van en una fila desplazable y el paso activo queda a la vista.

Las [decisiones del piloto](../2026-12-17-ia-empresas.md#decisiones-del-piloto) fijan la primera instalación de DAB junto a la base del cliente con prueba técnica previa y guía de instalación. Para OpenRouter se eligieron el prepago de Plataforma sin recarga automática con clave por organización y la opción de cuenta propia. Mostrar gasto técnico, fuente y tope.

Quedan abiertos el alcance predeterminado al conectar, las sugerencias de definiciones compartidas, el permiso independiente de consumo y la activación.

## Fuera de esta etapa

SQL manual, escritura en origen, cruces, métricas de negocio, dashboards, reportes, exportación de filas externas, uso automático de conversaciones como entrenamiento, WhatsApp para estas consultas, B2C, recargas automáticas, precio comercial y conmutación automática de modelos.

## Cómo se cierra ✓

Validar primero con datos sintéticos y sin proveedores reales. Revisar por separado las decisiones de producto, los cinco bloqueantes de SQL y los contratos de permisos, financiación y privacidad. Cerrar solo con pruebas dirigidas y verificación real de la etapa autorizada, documentación vigente y galería comparada en ambos tamaños. Los lienzos demuestran navegación y contenido de ejemplo. No acreditan aislamiento, exactitud, gasto ni operación.

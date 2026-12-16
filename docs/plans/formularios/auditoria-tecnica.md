# Auditoría técnica integral · spec

**Estado:** en curso · automatización de la auditoría interna del back y del front. El método manual y el simulador de documentación se pueden usar por separado. El [plan](../2026-12-16-auditoria-tecnica.md) organiza la implementación.

## Qué leer

1. [Ficha y cálculo](../../features/auditoria-tecnica.md), [catálogo de controles](../../guides/auditoria-tecnica.md) y [simulador de QA](../../manual/pruebas/auditoria-tecnica.mdx). El catálogo v1 manda sobre los ejemplos.
2. [Revisión de arquitectura](../../guides/revisar-arquitectura.md) y [ADR 0059](../../decisions/0059-revision-de-arquitectura.md) para alcance, evidencia y dictamen. [ADR 0060](../../decisions/0060-dos-versiones-conviven.md) para versiones.
3. [Pruebas](../../rules/tests.md), [rendimiento](../../rules/rendimiento.md), [concurrencia](../../rules/concurrencia.md), [caché](../../rules/cache.md), [cuotas](../../rules/cuotas.md) y [datos personales](../../rules/datos-personales.md) para la medición y el cuidado de los resultados.
4. [CI](../../../.github/workflows/ci.yml), [mutaciones](../../../.github/workflows/mutantes.yml), [carga](../../../scripts/carga/README.md) y sus equivalentes del front según el inventario del plan.

## Qué se construye

Un informe local navegable para quien mantiene el sistema. Al finalizar cada fase muestra qué se demostró, qué falta, qué empeoró y qué corregir primero. El informe final conserva el detalle de los controles y permite comparar una corrección con el problema original. El sistema funciona sin credenciales de producción ni servicios externos de análisis en la nube.

Una corrida fija dos commits. Antes de medir registra las piezas implementadas, las exclusiones justificadas y una lista cerrada de casos obligatorios por control, módulo y horizonte. Si una herramienta aporta diez alertas del mismo defecto, hay un hallazgo con diez referencias. Una alerta por sí sola queda para revisión. Un control aplicable sin datos sigue en el denominador.

## Pantallas

No cambia el lienzo de la aplicación. Son vistas del informe privado generado fuera de los dos productos. Para el comportamiento de las barras usá el simulador como referencia.

| Vista | Qué muestra | Qué permite hacer |
|---|---|---|
| Resumen | Commits, horizonte, fase, vigencia, alertas críticas y una fila por área con dos barras, fracción, variación en puntos y conteo por gravedad | Filtrar por módulo, repo, horizonte y estado. Abrir los cuatro controles de un área |
| Área | Últimos cortes comparables en dos líneas, tabla de casos, mediciones en su unidad, origen y vacíos | Pasar de un control a su prueba y al hallazgo. Alternar gráfico y tabla |
| Arquitectura | Matriz de 36 filas por desarrollo con columnas Hoy y Gran escala. Cada celda conserva el texto del veredicto y su evidencia | Ver motivos de las reservas y distinguir costos aceptados de defectos |
| Rendimiento | Serie de latencia p50, p95 y p99, errores, pedidos por segundo, saturación de pools, espera de cola y tiempos SQL por escenario | Comparar una y varias réplicas en series separadas. Abrir el detalle local de Grafana o k6 |
| Mejoras | Lista priorizada, altas, reabiertos, cerrados verificados y antigüedad de pendientes | Ver el caso, la corrección y el test propuestos. Exportar una selección para preparar tickets |

Toda vista conserva filtros al volver al resumen. Mostrá etiquetas además de color, tabla equivalente, foco visible y navegación por teclado. A 390 px se apilan las tarjetas y solo la tabla ancha admite desplazamiento horizontal. A 1440 px se pueden contrastar dos cortes. Un enlace a un servicio detenido se identifica como no disponible y la exportación sigue siendo consultable sin conexión.

## Contrato

Contrato de archivos locales v1, sin rutas HTTP del producto, permisos adicionales ni cambios de OpenAPI. Entrada y salida en UTF-8. Cada registro referencia al identificador de corrida. Los códigos de tool y caso permanecen estables aunque cambie la redacción.

| Archivo futuro | Campos obligatorios y significado |
|---|---|
| `corte.json` | `schemaVersion`, `runId`, `startedUtc`, `backSha`, `frontSha`, `catalogVersion`, `scope`, `horizon`, `profile`, `toolVersions`, `budgets`, `previousComparableId` nullable. El perfil incluye topología, recursos, semilla y volumen |
| `casos.json` | `caseId`, `controlId`, `module`, `repo`, `required`, `expected`, `source` y `applicabilityReason` cuando se excluye. Un caso transversal se declara una sola vez y referencia los módulos |
| `mediciones.json` | `caseId`, `tool`, `toolStatus`, `metric`, `value` nullable, `unit`, `sampleSize`, `measuredUtc`, `evidenceRef` y motivo cuando falta el valor |
| `controles.json` | Una fila por control y horizonte con `controlId`, `verdict`, `reason`, `caseIds`, `findingIds` y `reviewedUtc` nullable. Matriz separada por desarrollo, criterio 1 a 36 y horizonte |
| `hallazgos.json` | Identificador estable, origen, regla, módulo, símbolo o recorrido, riesgos, gravedad, evidencia, estado, responsable, esfuerzo, recomendación, prueba de cierre y referencias a cambios. Justificación y revisión para descartes y riesgos aceptados |
| `resumen.json` | Fase, estado, último cálculo UTC y, por área, cantidades por veredicto, numeradores, denominador, porcentajes, variación nullable, bloqueos y fuentes faltantes. Incluye la lista de fallas técnicas |
| `index.html`, `resumen.md` y `mejoras.csv` | Informe autocontenido, resumen para el cierre de fase y selección de hallazgos sin secretos. Encabezados y unidades legibles sin documentación adicional |

Usá identificadores `A01.1` a `A16.4`. Clave de caso por control, módulo y escenario estable. Clave de hallazgo por regla normalizada, módulo, símbolo o recorrido y causa. La línea y el commit son evidencia variable. Cuando la identidad sea ambigua, pedí clasificación humana antes de fusionar hallazgos.

### Límites del perfil Hoy

El equipo que inicia o revisa un desarrollo usa los [límites aprobados](../../operations/auditoria-tecnica.md#límites-aprobados) en los ocho controles de seguridad, conexiones, navegación, recuperación y operación. El motor importa mediciones locales de la misma pareja de commits, aplica el perfil versionado y muestra por criterio el valor, la meta y la evidencia faltante. Las alertas se comprueban contra un receptor de ensayo. Las pruebas locales no acreditan el despliegue en Azure. No se envían avisos externos, se compran recursos ni se cambian dependencias desde el tablero.

| Acción | Evidencia | Si falta o falla | Prueba |
|---|---|---|---|
| Evaluar informes y decisiones de A04 | Informe del corte, inventario, dictamen y excepciones | Sin dictamen queda pendiente. Un incumplimiento confirmado prevalece | Verificar cobertura, plazos por gravedad y excepciones |
| Contrastar A11, A12 y A15 | Perfil, muestras y tiempos de ensayos aislados | Una muestra incompleta no acredita la meta | Probar igualdad, excesos y unidades |
| Contrastar A16 | Eventos, entrega y respuesta, consumo y presupuesto | No extrapolar consumo parcial a una factura | Probar ventanas, avisos, márgenes y tope de gasto |

### Reglas de consolidación

1. Validá versión, inventario, commits, unidades e integridad de referencias antes de importar. Separá `ok`, `sin-datos`, `error`, `cancelada` y `omitida` por fuente. Rechazá duplicados incompatibles. Marcá el corte parcial si falta una fuente necesaria.
2. Por control, un fallo confirmado prevalece. En su ausencia, evidencia incompleta deja «Sin verificar». Después prevalecen las reservas demostradas y por último el cumplimiento. «No aplica» exige que todos los casos estén justificadamente excluidos. Reportá casos pendientes aunque ya se haya probado un fallo.
3. Calculá por separado revisión, avance y cumplimiento según la ficha, por horizonte y sobre controles únicos. Un pendiente revisado conserva su estado y explicita el próximo paso. Vincular un ticket no modifica el resultado. Los filtros de presentación no cambian el universo original. Una vista de módulo recalcula solo con sus casos declarados y se rotula como tal. La suma de módulos no se usa para calcular el total.
4. Diferenciá **procesamiento terminado**, **revisión completa** y **bloqueo crítico**. Una corrida puede terminar con áreas pendientes o bloqueadas. El estado crítico prevalece incluso si falla otra herramienta. Una interrupción nunca borra resultados previos.
5. La comparación exige equivalencia de catálogo, módulos, casos, horizonte, perfil relevante, unidades y método. Mostrá ambas fracciones y el cambio sin redondeo intermedio. Guardá por separado cortes parciales. La ausencia de una alerta en un escaneo incompleto nunca cierra un hallazgo.
6. Al cerrar cada fase, escribí en un temporal y reemplazá el resumen validado de forma atómica. Una segunda importación idéntica no duplica casos, cortes ni puntos de la serie. Un bloqueo local evita dos escritores para la misma corrida.

## Datos

Sin tablas nuevas. Código y herramientas aislados de los paquetes del producto. Resultados en `.local/auditoria/<runId>/` del back. Solo rutas relativas verificadas dentro de esa corrida, sin travesías ni enlaces a otros directorios. La evidencia admite identificadores ficticios, estadísticas agregadas y fragmentos saneados. No persistir cuerpos, tokens, direcciones, consultas con valores ni conversaciones. Tratar HTML, texto y CSV como entradas no confiables. Proteger la exportación contra fórmulas.

Eliminar copias y recursos efímeros propios incluso al interrumpir. Conservar resúmenes comparables privados y el mínimo necesario para comprobar hallazgos. El historial tiene borrado explícito por corrida con vista previa. Ninguna publicación automática de resultados, tickets o cambios en los repositorios. El dictamen formal sigue su proceso vigente.

## Pasos

Primero inventario y contrato, después importadores de back y front, después pruebas aisladas y consolidación. Los archivos de referencia, pruebas y responsables están en el [plan de ejecución](../2026-12-16-auditoria-tecnica.md). Desde la primera fase se entrega un resumen, aunque las siguientes áreas sigan sin medir.

## Acciones del asistente

Sin acciones, reportes semánticos ni herramientas MCP nuevas. Se auditan los existentes. El informe de ingeniería permanece fuera del conjunto de datos del producto.

## Qué verificar al arrancar

- Compatibilidad y disponibilidad de los dos commits, SDK, Docker, Node, espacio y turno para trabajo pesado. Confirmar versiones y licencias de los analizadores antes de fijarlas.
- Fuentes de CI disponibles para esos commits, formatos de cobertura y conjuntos que incluyen. Confirmar los módulos presentes y las decisiones pendientes.
- Perfiles de carga y objetivos documentados. Registrar como pendientes los que requieren un objetivo de negocio sin definir. Distinguir proveedores simulados de los reales.

## Cómo se cierra

**Código listo** exige contrato validado, pruebas dirigidas del cálculo, adaptadores con muestras anonimizadas, revisión del manejo de datos y generación sin red. **Verificada** exige una corrida aislada del corte completo, entrega por fases, contraste de una muestra por área con su fuente y una segunda lectura comparable de un caso corregido o una muestra controlada. El informe debe mostrar los huecos reales. El cierre técnico del generador no acredita la calidad del producto.

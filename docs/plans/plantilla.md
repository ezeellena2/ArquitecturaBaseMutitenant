# E<N> · <Nombre> (spec)

Guardá esta plantilla como `spec.md` junto al plan del área y enlazala en el índice. Ajustá los enlaces relativos y borrá estas instrucciones. Sirve para programar sin adivinar: quien la toma no tiene que preguntar qué leer, qué pantallas copiar ni qué hacer primero. Tiene unas 4.000 palabras como mucho; si no entra, sigue en `spec-parte-<tema>.md` ([documentacion](../rules/documentacion.md)). `alinear-etapas` controla que estén las siete secciones marcadas con ✓.

**Estado:** pendiente · spec de la etapa N del bloque (decisiones …). Se contrasta con el código real con `/plan-etapa` cuando le toque, después de la E<N-1>.

## Qué leer ✓

Lo que tiene que leer quien programa antes de empezar, en orden:
1. **Lo anterior:** las secciones de las specs de las que depende esta etapa.
2. **Decisiones:** las de la §5 de la hoja de ruta que aplican.
3. **Fichas:** una fila por ficha de `docs/rules/` que aplica, con por qué.
4. **Código para copiar:** el archivo real de este repo, por pieza.
5. **Referencia de producto:** solo para leer, ArquitecturaBase, de donde nunca se toma código. Mandan esta spec y las reglas y los diseños de este proyecto (108).

## Qué se construye

Las reglas de producto, por tema. Lo que hace cada cosa, no cómo se programa.

## Pantallas ✓

| Tablero | Qué muestra |
| --- | --- |

Cada tablero con su nombre real del lienzo, los estados que se dibujan, el recorrido guiado y lo que manda sobre el dibujo. El tablero muestra solo lo que existe hasta esta etapa (78).

## Contrato ✓

- **Rutas y aislamiento.** Por operación indicá método, ruta, acceso, organización o empresa, dueño, módulo, permiso efectivo, entrada y salida. Incluí los rechazos y la revocación entre lectura, ejecución y entrega.
- **Errores:** código, tipo y cuándo.
- **Idempotencia y concurrencia:** qué `POST` lleva `[Idempotent]` y qué lleva versión.

## Datos ✓

Tablas y columnas nuevas, con su tipo, regla, RLS, índices y migración. Si no hay, se dice: «Sin tablas nuevas».

Para cada proceso por evento indicá familia RabbitMQ, identidad del efecto, outbox, señal, turnos, reintentos y recuperación. Separá calendario y transición de familias anteriores. Para cada estado compartido indicá la autoridad, el alcance de clave y qué pasa si solo una réplica pierde Redis. Aplicá [concurrencia y escalado horizontal](../guides/nuevo-desarrollo.md#4-probá-concurrencia-y-escalado-horizontal). Justificá lo que no aplique.

## Pasos ✓

Back y front, por separado y en orden. Cada paso dice qué hace, sus archivos, el archivo que copia y su test.

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |

## Aceptación de contrato

Para cada cambio de comportamiento, conservá un identificador estable dentro de la etapa. Si ya existe una matriz de casos, enlazala y mantenela en su lugar. Cada escenario nuevo explica qué cambia, cómo reproducirlo y qué se espera observar. Elegí `Agregado`, `Modificado` o `Retirado`. Al retirar una conducta, probá también qué pasa con el cliente anterior.

```md
### EJ-01A · Acceso revocado

**Cambio.** Modificado

**Prueba.** Con la lista abierta, retirar el permiso desde otra sesión y pedir el detalle.

**Resultado exigido.** El detalle queda oculto y la respuesta no revela datos del recurso.
```

En el plan, vinculá el caso a las tareas que lo verifican. Usá el archivo que contiene el escenario, incluso si está en una parte de la spec. Sustituí el ejemplo por las claves reales.

```md
| Caso | Tareas responsables |
|---|---|
| [EJ-01A](spec.md#aceptación-de-contrato) | B1–B3, F1 |
```

Reutilizá el identificador en las pruebas dirigidas. El manual describe únicamente el comportamiento comprobado. No copies el plan en el manual ni mantengas otra versión de la spec en OpenSpec.

## Acciones del asistente ✓

Completá la [matriz por operación](../guides/nuevo-desarrollo.md#matriz-por-operación) incluso si el módulo solo consulta. Identificá cada acción (`<área>.<verbo>@1`), pantalla, adaptador, permiso y ruta de guardado según la [receta](../guides/agregar-una-accion-al-asistente.md), [ADR 0068](../decisions/0068-acciones-del-asistente.md) y [ADR 0074](../decisions/0074-ia-integral-reportes-y-mcp.md). Cada exclusión lleva su motivo.

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | WhatsApp: empleado y cliente | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|

## Con qué se integra

Recorré la tabla «Preguntate» de [integrarse con lo común](../rules/integrarse-con-lo-comun.md#preguntate) y contestá cada pieza. Si esta etapa entrega una pieza que otros pueden usar, sumá una tabla igual con la respuesta de cada área.

| Pieza | Sí, no o pendiente | Con qué clase, por qué no o qué tarea lo hace |
| --- | --- | --- |

## Qué verificar al arrancar ✓

Lo que esta spec supone de etapas anteriores que todavía no existen en el código. Al arrancar, `/plan-etapa` lo contrasta y anota solo lo que cambió.

| Marca | Qué hay que confirmar | Qué asume esta spec |
| --- | --- | --- |

## Decisiones tomadas

Lo que no se vuelve a preguntar.

## Fuera de esta etapa

Lo único, junto con «Requisitos previos» y «Qué verificar», que puede nombrar una etapa posterior (78).

## Cómo se cierra ✓

Asigná las pruebas de aislamiento, apagado, retiro y reentrega entre copias. Medí cero consultas periódicas nuevas de pendientes en reposo. Probá la caída parcial y la recuperación de Redis si interviene. Identificá la ficha en `docs/features/`, su matriz vigente, el manual, los enlaces y la verificación de publicación en Mintlify.

La revisión de la etapa, con su lista de control ([conducir una etapa](../guides/conducir-una-etapa.md)), más lo propio: lo que recorre su verificación, el segundo hito, sobre una copia del corte (los casos del E2E real, los pasos del recorrido y los tableros de la galería; en el plan, la sección «Verificación de la etapa») y, si la etapa manda algo por WhatsApp, la prueba con Meta. No hay puerta por etapa.

## Requisitos previos

Las etapas cerradas y lo que hay que probar antes.

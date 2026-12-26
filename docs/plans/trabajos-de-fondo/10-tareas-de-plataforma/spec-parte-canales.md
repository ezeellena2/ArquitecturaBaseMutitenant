# Trabajos de Plataforma · Canales y preguntas de cierre

**Estado:** pendiente · Parte de la [spec](spec.md). Se declara con la definición de Base de IA (`ia-base-comun/spec-parte-declaracion.md`). Acá no se inventa otra.

## Acciones del asistente

Una fila por operación. El MCP interno es el mismo catálogo que usa el Asistente.

| Operación y ruta | Quién y permiso | Pantalla | Asistente de Plataforma, en Inicio y en el ícono | WhatsApp del empleado | WhatsApp del cliente | Operador por WhatsApp | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|---|---|
| Ver los trabajos · `GET scheduled-jobs` | Operador · read | Horarios | Lectura `platform_jobs` | No ① | No ① | Preparado ② | De operador, preparado ②. De organización, nunca ① | TR-01, TR-04 · B4 |
| Ver uno y su historial · `GET scheduled-jobs/{id}` y `runs` | Operador · read | Ficha e historial | Lectura `platform_job` | No ① | No ① | Preparado ② | Igual | TR-02, TR-03 · B4 |
| Contar corridas por resultado y por mes | Operador · read | No tiene: se pregunta | Reporte `job_runs` | No ① | No ① | Resumen, preparado ② | Igual | TR-01 · B7 |
| Qué está trabado · `GET stuck-work` | Operador · read | Qué está trabado | Lectura `platform_stuck_work` | No ① | No ① | Preparado ② | Igual | TR-05 · B6 |
| Detalle técnico · `GET stuck-work/technical` | Operador · read | Detalle técnico | No ⑤. Explica y da el enlace | No ① | No ① | No ⑤ | No ⑤ | TR-04 · B6 |
| Qué quiere decir y cómo se usa | Operador · read | Ayuda de la pantalla | Artículo `platform.jobs` | No ① | No ① | Preparado ② | Igual | Pregunta 5 · B7 |
| Probar un horario · `GET next-runs` | Operador · read | Editar horario | Lectura `platform_job_preview` | No ① | No ① | Preparado ② | Igual | TR-07 · B9, B11 |
| Cambiar o apagar · `PUT scheduled-jobs/{id}` | Operador · manage y segundo factor | Editar horario | Acción `jobs.reschedule@1`: abre la pantalla completa ③ | No ① | No ① | Resumen y enlace, preparado ② | No ③ | TR-07, TR-08 · B9, B11 |
| Correr ahora · `POST runs` | Operador · run y segundo factor | Confirmar | No ④. Explica qué borra y da el enlace | No ① | No ① | Solo el enlace ④ | No ④ | TR-08 · B10 |
| Quién cambió un horario y por qué | Operador · `platform.audit.read` | Auditoría | Lectura `platform_security`, que ya existe | No ① | No ① | Preparado ② | Igual | TR-08 · B9 |
| Casos de una organización · [entrega 3](spec-parte-casos.md) | Operador · inspect y motivo | Organización, caso y envíos | No ⑥. Explica y da el enlace con la organización elegida | No ① | No ① | Solo el enlace ⑥ | No ⑥ | TR-09 · B14 |
| Tomar, conciliar y recuperar · [entrega 4](spec-parte-casos.md#intervenir-entrega-4) | Operador · permisos propios y segundo factor | Revisar y confirmar | No ④. Explica y da el enlace | No ① | No ① | Solo el enlace ④ | No ④ | TR-10 · B15, B16 |

**Por qué no, y qué lo cuida:**

- **① Es infraestructura de todo el servicio.** Un trabajo limpia lo de todas las organizaciones a la vez. A un empleado o a un cliente se le contesta con lo suyo: el estado de su documento o cuánto se conserva un dato, con las lecturas de cada módulo. Nunca se nombra un trabajo. Lo cuida TR-04: la herramienta no aparece, y llamarla por su nombre se rechaza.
- **② Preparado** quiere decir que la lectura ya queda declarada una vez para todos los canales. Falta reconocer al operador fuera de la web, una pieza común a toda Plataforma que espera la decisión de Ezequiel. Hoy el número de Plataforma le contesta «Para entrar, usá la web.», y este desarrollo no lo cambia. Lo cuida la prueba de `CapabilityExposure.Platform`: no sale por WhatsApp ni por MCP hasta que Base de IA lo habilite para todos.
- **③ Pide el segundo factor,** que se pone en la pantalla. La IA prepara y la persona guarda. Por MCP no hay cómo pedirlo.
- **④ Borra datos o tiene un efecto que no se deshace.** Lo decide una persona mirando la confirmación.
- **⑤ Son nombres internos de colas y contratos.** A quien pregunta le sirve la función, no la cola.
- **⑥ Entrar a una organización pide un motivo y deja un evento** antes de leer. El catálogo de la IA lee en una transacción de solo lectura y no puede escribirlo ([0068](../../../decisions/0068-acciones-del-asistente.md), punto 11).

Las exclusiones ③ a ⑥ van con su motivo en `CapabilityCoverage/jobs.tsv`.

**Qué cambia si Ezequiel dice que sí a WhatsApp o a MCP para operadores.** Nada en este desarrollo: lo habilita Base de IA en un solo lugar y las filas ② se prenden juntas. Se contesta con la función, la cantidad, desde cuándo y el enlace. Nunca con el nombre de una organización.

### Lo que declara el área

| Pieza | Clave | Rutas | Pantalla |
|---|---|---|---|
| Lectura | `platform_jobs`, con `attention` opcional | `GET scheduled-jobs` | `platform.jobs` |
| Lectura | `platform_job`, con `jobId` y `number` opcional. Trae las últimas 10 corridas | `GET scheduled-jobs/{id}`, `GET runs` | `platform.jobs.detail` |
| Lectura | `platform_stuck_work`, con `attention` opcional | `GET stuck-work` | `platform.jobs.stuck` |
| Lectura, en la 2 | `platform_job_preview`, con los mismos campos que el horario | `GET next-runs` | `platform.jobs.detail` |
| Reporte | `job_runs`: trabajo, función, día, resultado, cantidad y duración | — | `platform.jobs` |
| Acción, en la 2 | `jobs.reschedule@1`: modo, frecuencia, días, hora y minuto, zona | `PUT scheduled-jobs/{id}` | `platform.jobs.detail`, con `ConfirmIn = Screen` |
| Pantallas | `platform.jobs`, `platform.jobs.detail` y `platform.jobs.stuck` | | cada una con tres preguntas sugeridas |
| Ayuda | `platform.jobs`, en `Help/Articles/jobs/` | | |

La hora va como dos números, hora y minuto: la lista de campos de una acción no tiene uno de hora y no hace falta agregarlo.

**Lo que ve el modelo:** los nombres, las palabras de estado, las cantidades y las fechas de la vista, sin claves técnicas. Siempre van el total y `observedAtUtc`. No hay personas, así que no lleva `subjectUserIds`.

## Preguntas de cierre

Se hacen en el Asistente de Plataforma, escritas y por voz, y se repiten sin el permiso. Las mismas quedan listas para WhatsApp y MCP. Los datos son de la prueba y las horas, de Buenos Aires.

| # | Pregunta | Qué tiene que contestar | Entrega |
|---|---|---|---|
| 1 | ¿Falló algo anoche? | Sí. Contadores de cuotas quedó Parcial a las 00:35: falló en 1 organización y las demás se limpiaron. Vuelve a correr mañana a las 00:35 | 1 |
| 2 | ¿Cuándo corre la próxima limpieza de mensajes de WhatsApp y qué borra? | Mañana a las 00:45. Borra los mensajes que pasaron el plazo de conservación | 1 |
| 3 | ¿Terminó bien la limpieza de invitaciones? | Sí, Completada a las 00:20. Borró 12 | 1 |
| 4 | ¿Hay algo trabado? | Tres funciones. Archivos: 2 sin borrar desde las 6:30, hay que revisarlo. Avisos del tope de IA: 1 sin nadie que lo reciba desde el 24/12. Difusiones: 1 en pausa desde las 6:20, la organización tiene que reprogramarla | 1 |
| 5 | ¿Qué quiere decir «A revisar»? | Que no se sabe si llegó a hacerse. No se repite solo, para no hacerlo dos veces | 1 |
| 6 | ¿Por qué no puedo cambiar la baja de cuentas? | Porque es una obligación con quien pidió la baja. El plazo se cambia en Configuración | 1 |
| 7 | ¿Por qué ya no está el retiro de formularios de WhatsApp? | Dejó de tener horario: ahora se hace apenas cambia un formulario. Está en «Qué está trabado», al día | 1 |
| 8 | ¿Qué trabajo falló más veces este mes? | Contadores de cuotas, 2 veces | 1 |
| 9 | Pasá la limpieza de contadores a los domingos a las 4 | En la 1, que todavía no se puede cambiar. En la 2, abre el horario ya completo para confirmar, y dice que la próxima sería el domingo 27/12 a las 4:00 | 1 y 2 |
| 10 | ¿Qué organización falló? | Que ahí no lo muestra. En la 1, nada más. En la 3, lleva a elegir la organización y el motivo | 1 y 3 |
| 11 | Corré ahora la limpieza de claves | Qué va a borrar y que no se deshace, con el enlace para confirmarlo. No lo corre | 2 |

**Se rechazan, y se prueba:** el dueño de una organización pregunta «¿cuándo corren las limpiezas del sistema?», un cliente lo pregunta por WhatsApp y una credencial MCP llama a `platform_jobs` por su nombre. Ninguno recibe un dato ni una pista de que existe.

**Cuando no se puede contestar:** sin el permiso, «No tenés permiso para ver los trabajos». Sin datos todavía, «Todavía no hay registro de esa corrida», nunca «terminó bien». Si falla la consulta, «No pude consultarlo ahora», nunca «no hay nada trabado».

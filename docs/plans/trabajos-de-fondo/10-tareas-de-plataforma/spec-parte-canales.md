# Trabajos de Plataforma · Canales y preguntas de cierre

**Estado:** en curso · Parte de la [spec](spec.md). Se declara con la definición de la Base de IA (`ia-base-comun/spec-parte-declaracion.md`). Acá no se inventa otra.

## Acciones del asistente

Una fila por operación. El MCP interno es el mismo catálogo que usa el Asistente.

| Operación y ruta | Quién y permiso | Pantalla | Asistente de Plataforma, en Inicio y en el ícono | WhatsApp del empleado | WhatsApp del cliente | Operador por WhatsApp | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|---|---|
| Ver los trabajos · `GET scheduled-jobs` | Operador · read | Horarios | Lectura `platform_jobs` | No ① | No ① | Preparado ② | De operador, preparado ②. De organización, nunca ① | TR-01, TR-04 · B4, B7 |
| Ver uno y su historial · `GET scheduled-jobs/{id}` y `runs` | Operador · read | Ficha e historial | Lectura `platform_job` | No ① | No ① | Preparado ② | Igual | TR-02 a TR-04 · B4, B7 |
| Contar corridas por resultado y por mes | Operador · read | No tiene: se pregunta | Reporte `job_runs`, en la 2. En la 1, las fallas de los últimos 30 días salen de `platform_jobs` | No ① | No ① | Resumen, preparado ② | Igual | TR-01, TR-04 · B11 |
| Qué está trabado · `GET stuck-work` | Operador · read | Qué está trabado | Lectura `platform_stuck_work` | No ① | No ① | Preparado ② | Igual | TR-04, TR-05 · B6, B7 |
| Detalle técnico · `GET stuck-work/technical` | Operador · read | Detalle técnico | Lectura `platform_queues` | No ① | No ① | Preparado ② | Igual | TR-04, TR-05 · B6, B7 |
| Qué quiere decir y cómo se usa | Operador · read | Ayuda de la pantalla | Artículo `platform.jobs` | No ① | No ① | Preparado ② | Igual | TR-04 y pregunta 5 · B7 |
| Probar un horario · `GET next-runs` | Operador · read | Editar horario | Lectura `platform_job_preview` | No ① | No ① | Preparado ② | Igual | TR-04, TR-07 · B9, B11 |
| Cambiar o frenar · `PUT scheduled-jobs/{id}` | Operador · manage y segundo factor | Editar horario | Acción `jobs.reschedule@1`: abre la pantalla completa ③ | No ① | No ① | El enlace ③ | No ③ | TR-04, TR-07, TR-08 · B9, B11 |
| Correr ahora · `POST runs` | Operador · run y segundo factor | Confirmar | No ④. Explica qué borra y da el enlace | No ① | No ① | El enlace ④ | No ④ | TR-04, TR-08 · B10 |
| Quién cambió un horario y cuándo | Operador · `platform.audit.read` | Auditoría | Lectura `platform_security`, que ya existe. El motivo se lee en Auditoría ⑥ | No ① | No ① | El enlace ⑥ | No ⑥ | TR-08 · B9 |
| Casos de una organización · [entrega 3](spec-parte-casos.md) | Operador · inspect y motivo | Organización, caso y envíos | No ⑤. Explica y da el enlace | No ① | No ① | El enlace ⑤ | No ⑤ | TR-09 · B14 |
| Tomar, conciliar y recuperar · [entrega 4](spec-parte-casos.md#intervenir-entrega-4) | Operador · permisos propios y segundo factor | Revisar y confirmar | No ④. Explica y da el enlace | No ① | No ① | El enlace ④ | No ④ | TR-10 · B15, B16 |

**Por qué no:**

- **① Es infraestructura de todo el servicio.** Un trabajo limpia lo de todas las organizaciones a la vez. A un empleado o a un cliente se le contesta con lo suyo, con las lecturas de cada módulo. Nunca se nombra un trabajo.
- **② Preparado** quiere decir que la lectura ya queda declarada una vez para todos los canales. Falta reconocer al operador fuera de la web, una pieza común a toda Plataforma. Ezequiel dijo que sí el 26/12, solo para preguntar, y la hace la Base de IA en su E5. Hoy el número de Plataforma le contesta «Para entrar, usá la web.», y este desarrollo no lo cambia.
- **③ Pide el segundo factor,** que se pone en la pantalla. La IA prepara y la persona guarda. Por MCP no hay cómo pedirlo.
- **④ No hay nada para preparar.** La confirmación solo pide el motivo, que escribe el operador, y su segundo factor. Como borra o tiene un efecto que no se deshace, la IA explica qué va a pasar y deja el enlace con el trabajo o el caso elegido.
- **⑤ Entrar a una organización pide un motivo y deja un evento** antes de leer. El catálogo de la IA lee en una transacción de solo lectura y no puede escribirlo ([0068](../../../decisions/0068-acciones-del-asistente.md), punto 11).
- **⑥ El motivo lo escribió una persona** y puede nombrar a otra. No sale al proveedor de IA ni por otro canal.

**Qué lo cuida.** Dos reglas en una prueba de arquitectura, y TR-04:
- las lecturas y el reporte de esta área son `Access.Platform` con `CapabilityExposure.PlatformWithoutPeople`, porque no nombran a nadie. Con otro valor falla, y también si una respuesta trae un nombre o un correo;
- una ruta con una exclusión en `CapabilityCoverage/jobs.tsv` no puede estar a la vez declarada para ese canal. Ahí van ③ a ⑥, con su motivo.

**Cuando la Base de IA habilite WhatsApp y MCP para operadores,** acá no cambia nada: las filas ② se prenden juntas desde un solo lugar. Se contesta con la función, la cantidad, desde cuándo y el enlace.

### Lo que declara el área

| Pieza | Clave | Rutas | Pantalla |
|---|---|---|---|
| Lectura | `platform_jobs`, con `attention` opcional | `GET scheduled-jobs` | `platform.jobs` |
| Lectura | `platform_job`, con `jobId` y `number` opcional. Trae las últimas 10 corridas y la última completa | `GET scheduled-jobs/{id}`, `GET runs` | `platform.jobs` |
| Lectura | `platform_stuck_work`, con `attention` y `function` opcionales | `GET stuck-work` | `platform.jobs.stuck` |
| Lectura | `platform_queues`: lo mismo por cola y mensaje | `GET stuck-work/technical` | `platform.jobs.technical` |
| Lectura, en la 2 | `platform_job_preview`, con los mismos campos que el horario | `GET next-runs` | `platform.jobs` |
| Reporte, en la 2 | `job_runs`: trabajo, función, día, resultado, cantidad y duración | — | `platform.jobs` |
| Acción, en la 2 | `jobs.reschedule@1`: modo, frecuencia, días, hora y minuto, zona y fin de la pausa | `PUT scheduled-jobs/{id}` | `platform.jobs`, con `ConfirmIn = Screen` |
| Pantallas | las tres de esta columna | | cada una con su ayuda y sus preguntas |
| Ayuda | `platform.jobs`, en `Help/Articles/jobs/`. Declara el permiso: sin eso la lee cualquier operador | | |

**El ícono** toma la pantalla de la dirección. En Horarios, la ficha y el historial usan la variante `platform.jobs.detail` de la misma pantalla. La dirección enlazable lleva `?trabajo={id}` y `useAssistantContext` comunica el registro que la ficha ya validó. Es lo único que se escribe en el front para la IA.

**Lo que ve el modelo:** los nombres, las palabras de estado, las cantidades, las fechas y los dos renglones de la vista. Las claves técnicas, solo en `platform_queues`. Siempre van el total y `observedAtUtc`. Las horas se contestan en la zona de quien pregunta. No hay personas, así que no lleva `subjectUserIds`.

**Preguntas sugeridas:** en Horarios, «¿Salió todo bien anoche?», «¿Tengo que hacer algo?» y «¿Cuándo corre la próxima?». En un trabajo, «¿Qué borra?», «¿Cuándo anduvo bien por última vez?» y «¿Qué pasa si no corre?». En Qué está trabado, «¿Hay algo trabado?», «¿A cuánta gente le pega?» y «¿Se arregla solo?». En el detalle técnico, «¿Hay alguna cola sin atender?».

## Preguntas de cierre

Se hacen en el Asistente de Plataforma, escritas y por voz, y se repiten sin el permiso. Las mismas quedan listas para WhatsApp y MCP. Los datos son de la prueba, las horas de Buenos Aires, y se pregunta el sábado 26/12 a las 9:40.

| # | Pregunta | Qué tiene que contestar | Entrega |
|---|---|---|---|
| 1 | ¿Salió todo bien anoche? | Casi. La limpieza de límites de uso quedó Parcial a las 00:35: falló en 1 organización. Nadie lo nota y vuelve a probar esta noche a las 00:35. Y hay tres funciones que requieren atención | 1 |
| 2 | ¿Cuándo corre la próxima limpieza de mensajes de WhatsApp y qué borra? | Esta noche a las 00:45. Borra los chats que pasaron el plazo de cada organización | 1 |
| 3 | ¿Cuándo anduvo bien por última vez la limpieza de límites de uso? | El 25/12 a las 00:35. En los últimos 30 días quedó a medias 2 veces | 1 |
| 4 | ¿Hay algo trabado? | Tres funciones. Difusiones: 1 en pausa desde las 6:20 y 3 personas sin recibirla; la organización la ve Pausada, con el motivo y el botón. Archivos: 2 sin borrar desde las 6:30, no los ve nadie; avisale a quien mantiene el servicio. Avisos del tope de IA: 1 sin nadie que lo reciba desde el 24/12 | 1 |
| 5 | A un cliente no le llega el código, ¿están saliendo los correos? | Correos y mensajes está al día: no hay nada esperando. No puedo ver si ese correo llegó. Con el servidor caído: están frenados desde las 9:10, hay 14 esperando, avisale ya a quien mantiene el servicio | 1 |
| 6 | ¿Qué quiere decir «A revisar»? | Que no se sabe si llegó a hacerse. No se repite solo, para no hacerlo dos veces: alguien tiene que comprobarlo | 1 |
| 7 | ¿Por qué ya no está el retiro de formularios de WhatsApp? | Dejó de tener horario: se hace apenas cambia un formulario. Se sigue en Formularios por WhatsApp | 1 |
| 8 | ¿Ya se arregló lo de ayer? | Ahora está al día. No queda registro de lo que ya se destrabó | 1 |
| 9 | ¿Qué organización falló? | No queda guardado cuál: fue en 1. Quien mantiene el servicio la busca en los registros con la corrida 481 | 1 |
| 10 | Pasá la limpieza de límites de uso a los domingos a las 4 | En la 1, que todavía no se puede cambiar. En la 2, abre el horario ya completo para poner el motivo y confirmar, y dice que la próxima sería mañana, domingo 27/12, a las 4:00 | 1 y 2 |
| 11 | Corré ahora la limpieza de respuestas guardadas | En la 1, que todavía no se puede. En la 2, qué va a borrar y que no se deshace, con el enlace para confirmarlo. No la corre | 1 y 2 |

La 6 y la 7 no salen de un dato: tienen que estar en el artículo de ayuda.

**Se rechazan, y se prueba:** el dueño de una organización pregunta «¿cuándo corren las limpiezas del sistema?», un empleado y un cliente lo preguntan por WhatsApp, y una credencial MCP llama a `platform_jobs` por su nombre. Reciben lo mismo que ante una pregunta o una clave inventada: ni un dato ni una pista de que existe.

**Cuando no se puede contestar** se usan los textos comunes de la Base de IA: a un operador sin el permiso, «No puedo mostrarte eso con tus permisos»; si falla la consulta, «No pude leerlo ahora», nunca «no hay nada trabado». El único propio es sin datos todavía: «Todavía no hay registro de esa corrida», nunca «terminó bien».

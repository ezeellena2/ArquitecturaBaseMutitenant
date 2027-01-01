# E<N> · <Nombre> (spec)

Primero creá el [plan con sus premisas](../guides/nuevo-desarrollo.md#premisas-del-plan). Guardá esta plantilla como `spec.md` a su lado y enlazala en el índice. Ajustá los enlaces relativos y borrá estas instrucciones. Si supera unas 4.000 palabras, seguí en `spec-parte-<tema>.md` ([documentación](../rules/documentacion.md)). `alinear-etapas` revisa las secciones con ✓ en la spec y las Premisas en el plan.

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

Enlazá la evaluación del paso 3 del plan, también para una consulta sobre datos existentes. Detallá por familia la conservación, recuperación y baja, el acceso operativo, histórico y analítico, el efecto de una organización grande sobre las demás y la prueba a diez años. Vinculá cada diferimiento técnico a su tarea y condición de activación.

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

## Premisas ✓

En la spec enlazá el plan. Borrá esta tabla de la copia. El [comando de planificación](../guides/nuevo-desarrollo.md#premisas-del-plan) toma de esta plantilla los diez pasos de `plan.md`. 🔴 indica una pregunta obligatoria y 🟡 una optativa. Las respuestas se revisan en el mismo plan al cerrar. Cada pregunta remite a sus fichas, a [una pieza común](../rules/integrarse-con-lo-comun.md#preguntate) o a la [condición de cierre](../guides/condicion-de-cierre.md).

**Paso 2.** Al apagar o quitar el módulo, verificar que sus operaciones desaparezcan de Claude y del Asistente y no se puedan invocar por nombre. Revalidar antes de entregar.

**Paso 3.** Respondé la [evaluación del ciclo de vida](../rules/ciclo-de-vida.md) antes de programar. En «Tarea o motivo» separá con « · » el identificador y los campos Crecimiento, Escala, Operación, Historia, Índices, Retención y Aislamiento. Empezá «Cómo se comprueba» con Volumen y describí el ensayo y el resultado esperado. Si no corresponde, escribí «No genera ni consulta datos crecientes · motivo concreto». En el cierre contrastá la decisión con el código y los resultados reales.

**Paso 7. Usarlo desde Claude u otra IA.** Por cada consulta, alta, edición o baja de la función o módulo, indicar quién puede hacerlo. Responder sí con vista genérica o detalle propio, no con motivo o después con tarea. Usar la matriz de operaciones del plan para el detalle. Reservar MCP para el nombre, permisos, contrato y pruebas. Al cerrar, comparar permisos, efectos, errores y auditoría con la web y el Asistente. Al entregar B1 de vistas, sustituir `PlannedView` por la comprobación del aporte real en `CommonPieceIntegrationTests`.

| Paso | Pregunta | Nivel | Fichas | Piezas | Cierre |
|---|---|---|---|---|---|
| 1. Qué es | Qué resuelve y para quién | 🔴 | [documentacion](../rules/documentacion.md) | — | — |
| 1. Qué es | Qué queda afuera | 🔴 | [capas-y-flujo](../rules/capas-y-flujo.md) | — | — |
| 1. Qué es | Qué puede fallar | 🔴 | [result-y-errores](../rules/result-y-errores.md) | — | — |
| 2. Módulo | Va en el núcleo o es un módulo | 🔴 | [modulos](../rules/modulos.md) | modulo | Módulos que se apagan o se quitan |
| 2. Módulo | Se quita sin romper nada | 🔴 | [modulos](../rules/modulos.md) | — | — |
| 2. Módulo | A quién necesita y quién lo necesita | 🔴 | [modulos](../rules/modulos.md) | — | — |
| 2. Módulo | Se prende por organización | 🟡 | [modulos-habilitados](../rules/modulos-habilitados.md) | — | — |
| 2. Módulo | Podría separarse como servicio | 🟡 | [capas-y-flujo](../rules/capas-y-flujo.md) | — | — |
| 3. Datos y seguridad | De quién es cada dato | 🔴 | [multitenancy](../rules/multitenancy.md) | — | — |
| 3. Datos y seguridad | Permisos | 🔴 | [permisos](../rules/permisos.md) | — | Organizaciones, permisos y datos personales |
| 3. Datos y seguridad | Base y migración, con dos versiones a la vez | 🔴 | [persistencia-ef](../rules/persistencia-ef.md) | — | Base de datos y migraciones |
| 3. Datos y seguridad | Datos personales, exportar, baja de la cuenta y fin de la membresía | 🔴 | [datos-personales](../rules/datos-personales.md) | baja-de-cuenta, fin-de-membresia | — |
| 3. Datos y seguridad | Auditoría | 🔴 | [auditoria](../rules/auditoria.md) | auditoria | — |
| 3. Datos y seguridad | Crecimiento e históricos a diez años | 🔴 | [ciclo de vida](../rules/ciclo-de-vida.md) | — | — |
| 4. Reglas del negocio | Validaciones y errores | 🔴 | [validacion](../rules/validacion.md) [result-y-errores](../rules/result-y-errores.md) [guardado](../rules/guardado.md) [textos-libres](../rules/textos-libres.md) | — | Guardado, errores y validación |
| 4. Reglas del negocio | Dos personas a la vez y no repetir | 🔴 | [concurrencia](../rules/concurrencia.md) [idempotencia](../rules/idempotencia.md) | no-repetir | — |
| 4. Reglas del negocio | Fechas, montos, monedas, teléfonos e identificación fiscal | 🟡 | [fechas-y-zonas](../rules/fechas-y-zonas.md) [numeros-y-moneda](../rules/numeros-y-moneda.md) [telefonos](../rules/telefonos.md) [identificacion-fiscal](../rules/identificacion-fiscal.md) [datos-de-referencia](../rules/datos-de-referencia.md) | — | Fechas, montos, teléfonos y formatos |
| 4. Reglas del negocio | Límites que se cambian en pantalla | 🟡 | [validacion](../rules/validacion.md) | — | — |
| 5. Pantallas | Diseño aprobado | 🔴 | [documentacion](../rules/documentacion.md) | — | Pantallas y diseño |
| 5. Pantallas | Textos y traducciones | 🔴 | [textos-y-traducciones](../rules/textos-y-traducciones.md) | — | Textos y traducciones |
| 5. Pantallas | Paginado, búsqueda y filtros | 🔴 | [paginado-y-busqueda](../rules/paginado-y-busqueda.md) | — | Paginado y volumen |
| 5. Pantallas | Celular y accesibilidad | 🔴 | [tests](../rules/tests.md) | — | — |
| 5. Pantallas | Marca | 🟡 | [integrarse-con-lo-comun](../rules/integrarse-con-lo-comun.md) | — | — |
| 5. Pantallas | Inicio | 🟡 | [integrarse-con-lo-comun](../rules/integrarse-con-lo-comun.md) | inicio | — |
| 5. Pantallas | Ver cambios sin recargar | 🟡 | [concurrencia](../rules/concurrencia.md) | en-vivo | — |
| 6. Avisos | Campana y «Para resolver» | 🔴 | [integrarse-con-lo-comun](../rules/integrarse-con-lo-comun.md) | resolver | Integrarse con lo común |
| 6. Avisos | Correo | 🟡 | [emails](../rules/emails.md) | — | — |
| 6. Avisos | WhatsApp | 🟡 | [integrarse-con-lo-comun](../rules/integrarse-con-lo-comun.md) | whatsapp | — |
| 6. Avisos | Recordatorios y demoras | 🟡 | [trabajos-de-fondo](../rules/trabajos-de-fondo.md) | — | — |
| 7. IA | Preguntar | 🔴 | [capas-y-flujo](../rules/capas-y-flujo.md) | preguntar | Asistente, WhatsApp y MCP |
| 7. IA | Pedir que lo haga | 🔴 | [capas-y-flujo](../rules/capas-y-flujo.md) | hacer | — |
| 7. IA | Ícono en la pantalla | 🔴 | [capas-y-flujo](../rules/capas-y-flujo.md) | icono | — |
| 7. IA | Usarlo desde Claude u otra IA | 🔴 | [integrarse-con-lo-comun](../rules/integrarse-con-lo-comun.md) | vista | — |
| 7. IA | Ayuda | 🔴 | [documentacion](../rules/documentacion.md) | ayuda | — |
| 7. IA | MCP | 🔴 | [api-http](../rules/api-http.md) [permisos](../rules/permisos.md) | — | — |
| 7. IA | Por WhatsApp | 🟡 | [permisos](../rules/permisos.md) | — | — |
| 7. IA | Reportes | 🟡 | [paginado-y-busqueda](../rules/paginado-y-busqueda.md) | reportes | — |
| 8. Por detrás | RabbitMQ | 🟡 | [rabbitmq](../rules/rabbitmq.md) | trabajos | Trabajos de fondo, caché y cuotas |
| 8. Por detrás | Hangfire | 🟡 | [trabajos-de-fondo](../rules/trabajos-de-fondo.md) | — | — |
| 8. Por detrás | Caché en Redis | 🟡 | [cache](../rules/cache.md) | — | — |
| 8. Por detrás | Cuotas | 🟡 | [cuotas](../rules/cuotas.md) | — | — |
| 8. Por detrás | Archivos | 🟡 | [archivos](../rules/archivos.md) | archivos | — |
| 8. Por detrás | Formularios | 🟡 | [integrarse-con-lo-comun](../rules/integrarse-con-lo-comun.md) | formularios | — |
| 8. Por detrás | Paneles de Plataforma, si hay trabajos | 🔴 | [trabajos-de-fondo](../rules/trabajos-de-fondo.md) | paneles | — |
| 8. Por detrás | Registros | 🔴 | [logs](../rules/logs.md) | — | Registros |
| 8. Por detrás | Volumen y varias copias | 🔴 | [rendimiento](../rules/rendimiento.md) | — | — |
| 9. Código | Capas | 🔴 | [capas-y-flujo](../rules/capas-y-flujo.md) | — | Arquitectura limpia y capas |
| 9. Código | SOLID y responsabilidades | 🔴 | [capas-y-flujo](../rules/capas-y-flujo.md) | — | SOLID, clean code y responsabilidades |
| 9. Código | Patrones y piezas que ya existen | 🔴 | [duplicacion](../rules/duplicacion.md) | — | Patrones y helpers |
| 9. Código | Inyección de dependencias | 🔴 | [capas-y-flujo](../rules/capas-y-flujo.md) | — | — |
| 9. Código | Librería antes que código propio | 🟡 | [duplicacion](../rules/duplicacion.md) | — | — |
| 10. Cierre | Pruebas que pueden fallar | 🔴 | [tests](../rules/tests.md) | — | Pruebas |
| 10. Cierre | Manual y documentación | 🔴 | [documentacion](../rules/documentacion.md) | — | Documentación · Carpetas con su AGENTS.md y su CLAUDE.md · Resumen en cada archivo |
| 10. Cierre | Qué se le muestra a Ezequiel | 🔴 | [tests](../rules/tests.md) | — | — |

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

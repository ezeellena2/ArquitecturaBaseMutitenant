---
title: "Empezar un desarrollo multitenant"
sidebarTitle: "Empezar un desarrollo"
icon: "rocket"
description: "Qué se define antes de escribir la primera línea."
---

Usá esta guía para pasar de un pedido a una implementación comprobable. En Codex podés escribir `$nuevo-desarrollo` seguido del pedido. La [skill del proyecto](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/nuevo-desarrollo/SKILL.md) también se aplica al trabajar desde el front.

## Premisas del plan

Para cada operación nueva o modificada, también si empezás por el front, consultá las [preguntas de seguridad](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/seguridad/instrucciones.md). En la matriz vinculá los casos aplicables y la prueba de lo permitido, lo denegado y el estado final. Si cambia una pieza común, incluí a sus consumidores. Hoy la selección por señales es manual y el detector solo comprueba el catálogo. Para un arreglo usá su prueba dirigida sin crear un plan.

En un clon nuevo, verificá que tu IA lea `AGENTS.md`. Claude lo importa desde `CLAUDE.md`. Si tu herramienta no lo carga, adjuntalo como instrucciones del proyecto. En cada copia verificá el aviso «Hooks de calidad activos». Si falta, ejecutá `node scripts/hooks/activar.mjs` en la raíz de ese clon. [La preparación automática](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/hooks/README.md#instalación) conserva los controles personalizados y te avisa si hay que combinarlos.

Después de consultar el manual, toda funcionalidad nueva empieza con el plan de su área, incluso para una spec o ficha nueva o un desarrollo de front. Enlazá el plan desde cada ficha principal nueva aunque el cambio incluya otros planes. Las subpáginas pueden compartir el plan de la ficha principal. Bugs y arreglos puntuales quedan fuera. En el back, adaptá la ruta y el título del ejemplo.

```sh
node scripts/arneses/alinear-etapas/premisas.mjs docs/plans/ejemplo/plan.md --crear "Invitaciones de hoy" --area usuarios
```

El comando genera diez pasos y muestra el conteo arriba del plan y en la terminal. 🔴 indica un bloqueo y 🟡 una pregunta optativa pendiente. La salida 2 significa que hay bloqueos aun si se creó el borrador. Omití `--area usuarios` si todavía no hay respuestas en `CommonPieces.txt`. Revisá lo heredado. Que Usuarios envíe invitaciones por WhatsApp no significa que deba enviar un mensaje al filtrar una lista.

| Decisión | En el plan | En la columna Cierre |
|---|---|---|
| Sí | Describí la tarea, el archivo de ejemplo y la prueba con resultado esperado. Al actualizar se asigna un identificador si falta. | `Hecho · src/Reader.cs · tests/ReaderTests.cs · AjenoTest devolvió 404` |
| No | Explicá por qué queda afuera. | `Revisado · motivo que sigue vigente` |
| Después | Identificá la tarea, por ejemplo `B3 · Avisar a quien invitó`. | `Derivado · B3`. Sigue pendiente y no cuenta como implementada. |

Si una pregunta reúne varias piezas, como la baja de cuenta y el fin de la membresía en Usuarios, el borrador conserva las referencias en «Ejemplo». Revisalas y completá la decisión para tu caso.

★ es obligatoria y ☆ optativa. Para una pregunta optativa sin decidir dejá las celdas vacías. Si respondés, completá la fila. El enlace lleva a la ficha y la plantilla reúne las demás referencias.

Usá el mismo comando con la ruta del plan y una de estas opciones en lugar de `--crear "Título"`.

- **`--actualizar`** agrega preguntas, numera tareas y recalcula el encabezado. Usalo al retomar y después de editar. Conserva respuestas previas. Cada responsable actualiza sus planes abiertos.
- **`--verificar`** muestra los pendientes sin escribir. El hook lee el índice y el PR recalcula los resultados en **Compilar y probar → Summary → Reglas del cambio**. Antes de iniciar o retomar cada entrega, verificá solo su plan. El coordinador (`programa.mjs --plan`) bloquea si falta un paso o hay respuestas obligatorias pendientes. En planes anteriores el hook y el PR frenan el paso a `en curso` o `cerrado` sin los diez pasos. Una edición de texto sin iniciar trabajo solo avisa.
- **`--cierre`** vuelve a recorrer las decisiones. Indicá rutas relativas al back o con prefijo `front/`. En cada «Sí» indicá el archivo entregado, la ruta de la prueba automatizada o del recorrido en `docs/guides/` y el caso con su resultado. En local se comprueba que los dos archivos existan en los clones. Quien revisa contrasta el resultado con la prueba ejecutada. GitHub verifica la versión del back y el revisor contrasta las referencias del front con su PR. Verificar una entrega deja abierto el plan mientras queden otras. Al pasar el plan a `**Estado:** cerrado`, el control es obligatorio. Retirá el plan después de integrar el cierre.

Autor y revisor contrastan cada resultado con el código y la prueba ejecutada. Una ruta existente por sí sola no demuestra que la prueba pasó. Si el resultado difiere, corregí la implementación o revisá la decisión antes de cerrar.

### Paso 3. Crecimiento e históricos a diez años

Usá la [ficha de ciclo de vida](/rules/ciclo-de-vida) también para lecturas del front y reportes. En «Tarea o motivo» separá con ` · ` el identificador y los siete campos del ejemplo. En el plan desarrollá cada familia, su costo, el análisis, la recuperación y el efecto sobre otras organizaciones. Las cifras siguientes solo ilustran el formato.

| Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba |
|---|---|---|---|
| Sí | B1 · Crecimiento ilimitado de mensajes, 500 diarios de 300 B por fila sin adjuntos · Escala 10 años, 1.825.000 por organización antes de purga · Operación bandeja con estado vigente y cursor · Historia detalle por rango y resumen diario · Índices organización, fecha e Id · Retención conservar según política vigente, recuperar por lote verificado · Aislamiento RLS, empresa y cuotas por organización | OrganizationAuditReader.cs | Volumen con 2 M de mensajes y carga sesgada, sin COUNT ni degradación fuera del perfil vecino-ruidoso |
| No | No genera ni consulta datos crecientes · Solo se modifica el color de un botón existente | — | — |

No se admite «Después» para el análisis. Si falta implementar una medida, indicá su tarea, condición y reversión. Al cerrar un «Sí», enlazá código y prueba automatizada con el resultado observado. Revalidá un «No» revisando también las consultas indirectas. La comprobación de forma no sustituye la lectura del SQL ni la medición. Un plan anterior puede seguir en el índice con aviso. Al retomarlo, ejecutá `--actualizar`, completá la nueva fila y verificá el plan antes de programar.

### Usarlo desde Claude u otra IA

**Paso 2.** Al apagar el módulo para una organización o quitarlo del sistema, comprobar que desaparezcan sus funciones de Claude y del Asistente. Probar una llamada por nombre y otra ya iniciada. No entregar datos después del retiro ni afectar a la segunda organización.

**Paso 7.** Para una función suelta y para un módulo completo, responder por operación de la matriz existente. Separar consultar, crear, editar y quitar. Nombrar la identidad que decide (organización con permiso, persona titular u operador de Plataforma con permiso individual y segundo factor reciente por cambio). Por fuera de la aplicación un operador necesita P5. Anotar **Sí** con vista genérica o detalle propio, **No** con el motivo o **Después** con la tarea. Una lectura puede responderse sin mostrar una confirmación. La fila MCP conserva el nombre, contrato, versión, permisos y pruebas. Un antecedente del área no decide por la nueva operación.

Al cerrar, cotejar web, Asistente y MCP con la misma identidad autorizada, el mismo resultado, errores, efecto único y registro de auditoría. Con una credencial distinta probar el rechazo que corresponda. La matriz generada coteja declaraciones. La prueba del comportamiento usa el caso del área, incluido el canal sin vista.

## 1. Reconstruí el recorrido

Empezá por una acción concreta. ¿Quién la inicia, con qué acceso, qué puede ver, qué cambia al confirmar y quién recibe el resultado? Seguí también los enlaces directos, trabajos, archivos, avisos y canales que pueden ejecutar o mostrar lo mismo.

- Consultá [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md), los punteros locales, las [reglas](/rules/index), la ficha funcional, las [decisiones](/decisions/index) y los [estándares](/architecture/estandares). Distinguí los estándares definidos de los propuestos. Para un área nueva seguí [agregar un área](/guides/agregar-un-area). [Roles](/features/roles) es el ejemplo general y [Personal](/features/personal) el de B2C.
- Al traer algo de ArquitecturaBase, leé sus dos repos como referencia. Compará por recorrido la pantalla, el contrato, las reglas, el almacenamiento, las integraciones, los casos de error, los tests y las mejoras posteriores. Para cada diferencia indicá qué conservar, adaptar o descartar, por qué y cómo comprobar la equivalencia. Señalá lo que falta verificar. Un traspaso por sí solo no demuestra cobertura.
- Antes de elegir arquitectura o dependencias usá [evaluar-alternativas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/evaluar-alternativas/SKILL.md). Al empezar o retomar cada tarea revisá las reglas aplicables a las rutas efectivas y su prueba. Si aparece un archivo de otra área, extendé la revisión a esa área. Evitá repetir una evaluación técnica vigente.
- Para un desarrollo nuevo creá o actualizá la [spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/plantilla.md) antes de programar. Enlazala y asociá cada riesgo a una regla, un archivo de referencia y una prueba con resultado observable. El plan de etapa asigna los pasos a tareas concretas. Si pidieron solo revisar, entregá los hallazgos y pruebas propuestas en el chat.

## 2. Delimitá responsabilidades y dependencias

Aplicá Clean Architecture, Clean Code y SOLID sobre el [flujo del proyecto](/rules/capas-y-flujo). Dibujá mentalmente qué piezas deberían cambiar al reemplazar un proveedor o sumar una variante.

1. Domain protege invariantes y transiciones. Application coordina el caso por un servicio y define puertos pequeños. Infrastructure implementa persistencia e integraciones. Api compone y traduce HTTP. Seguí el recorrido de `RoleService` y su registro explícito por inyección de dependencias. Revisá que el tiempo de vida de cada dependencia respete el alcance del pedido o del trabajo.
2. Dale una responsabilidad a cada clase, componente y hook. Elegí nombres del dominio y separá decisiones de efectos. Para compartir comportamiento preferí composición. Cuando existan variantes reales, usá polimorfismo por puerto y probá el mismo contrato con cada implementación, incluidos errores y cancelación. Respetá la lista cerrada de bases y la profundidad de [InheritanceTests](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/InheritanceTests.cs).
3. Revisá [duplicación](/rules/duplicacion) antes de crear utilidades. Buscá en las piezas comunes del back y en `src/shared/` del front. Conservá las reglas particulares en su área. Evitá llamadas entre servicios concretos, importaciones entre features y abstracciones sin un caso real.
4. Para una función opcional, definí qué aporta al núcleo mediante puertos neutrales, quién la registra y qué sigue funcionando si falta. Aplicá [módulos quitables](/rules/modulos) y [habilitación](/rules/modulos-habilitados) a ambos lados del contrato. Cada módulo es dueño de sus adaptadores, modelo, textos, tests y registros. Evitá dependencias directas entre módulos.
5. Revisá las [piezas comunes](/rules/integrarse-con-lo-comun#preguntate) en las premisas del plan y enlazalo desde la spec. Si entregás una pieza que otras áreas pueden usar, consultá a todas en el mismo PR. Las integraciones futuras se pueden detallar fuera de las tablas de Premisas.

### Cómo probar la independencia de un módulo

| Situación | Resultado que hay que comprobar |
|---|---|
| Habilitado en A y apagado en B | Con el mismo permiso, A puede operar y B recibe 404 en las rutas sujetas al módulo. La interfaz de B oculta las entradas. Los consumidores y trabajos comprueban la habilitación antes de actuar. Revisá aparte las rutas técnicas globales. |
| Apagar y volver a habilitar | Se conservan datos y permisos conforme a la retención. Probá trabajo pendiente, reactivación sin duplicados y un recorrido del núcleo y de otro módulo durante el apagado. Tomá como referencia [FormsModuleOffKeepsDataTests](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormsModuleOffKeepsDataTests.cs). |
| Falta una integración opcional | La capacidad dependiente refleja su indisponibilidad. El flujo independiente sigue funcionando. Probá también la dirección inversa, con el módulo ausente y el proveedor disponible. |
| Retiro físico | Mantené la guía de retiro con referencias externas, permisos, DI, EF, contratos, recursos, navegación y pruebas. En la etapa del módulo, una sola vez en copias descartables con base vacía, verificá compilación, tests e ingreso sin él. Seguí [el ejemplo de Integraciones](/guides/quitar-integraciones). |

## 3. Diseñá el contrato y los datos antes de dividir el trabajo

- **Accesos.** Para cada acción y lectura definí organización, empresa o persona, permiso y visibilidad. Clasificá los datos con [Aislar organizaciones](/rules/multitenancy) y sus políticas RLS. El tenant sale del contexto autenticado. Aplicá [Permisos](/rules/permisos) también a búsqueda, totales, adjuntos y exportación. Probá dos organizaciones, dos usuarios y cambios de acceso. Distinguí recurso ajeno (404) de permiso insuficiente (403). Para Plataforma respetá la autorización, el evento de seguridad y el alcance explícito.
- **Estructuras de datos.** Definí dueño, identidad, cardinalidad, unicidad, orden, tamaño máximo y crecimiento. Elegí la colección por las operaciones que necesita y estimá memoria por pedido y por copia. Revisá [persistencia](/rules/persistencia-ef), ubicación, relaciones, borrado, [auditoría](/rules/auditoria), [privacidad](/rules/datos-personales) y [Archivos](/rules/archivos). Separá las decisiones de almacenamiento planificadas de lo disponible hoy. Revisá SQL, snapshot y [convivencia de dos versiones](/guides/migracion).
- **Lecturas.** Acotá en la base antes de materializar. Elegí [página o cursor](/rules/paginado-y-busqueda), filtros comunes con el conteo, desempate único e índice acorde al ámbito y al orden. Probá empates, página fuera de rango, datos ajenos y cantidad de consultas al crecer el lote. Evitá N+1 y la descarga de todas las páginas en el front.
- **Contrato.** Precisá rutas, cuerpos, versiones, permisos, [Límites de uso](/rules/cuotas), respuestas y [errores](/rules/result-y-errores). Aplicá [validación](/rules/validacion) y [API HTTP](/rules/api-http). Actualizá los inventarios de rutas y aislamiento. Si cambia OpenAPI, regenerá los tipos del front con `npm run contracts` y adaptá sus lectores en el mismo trabajo. Para una etapa seguí [contrato y trabajo en paralelo](/guides/etapa-en-paralelo).

### Matriz por operación

Incluí los [límites de la auditoría técnica](/operations/auditoria-tecnica#límites-aprobados) al diseñar cada operación. Anotá qué controles aplican, la muestra, el entorno, la evidencia y el responsable. Revisá dependencias, avisos, licencias y análisis estático (A04), presupuesto de conexiones y SQL (A11), ciclos de navegación (A12), recuperación y pérdida de datos (A15), entrega de alertas, capacidad y costo (A16). Justificá las exclusiones. Al cerrar, compará cada valor con su meta en el mismo perfil y distinguí una prueba local de la validación en destino.

En todo módulo completá esta matriz en la spec. Incluí cada ruta y acción de pantalla, también consultas, archivos, procesos automáticos y configuraciones. Agrupá solo las operaciones con la misma autorización y conducta. Cada celda identifica su implementación prevista o el motivo preciso de la exclusión. Si conviene ver los canales uno al lado del otro, usá una columna por canal, como [Notificaciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/spec-parte-canales.md#matriz-por-operación). Al implementar, llevá la versión vigente a la ficha funcional y enlazala desde las fichas relacionadas.

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | WhatsApp: empleado y cliente | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|
| Ejemplo de consulta de un listado | Empresa, organización activa, permiso de lectura | Consulta sin escritura | Lector paginado y dataset de conteos autorizados | Empleado vinculado: resumen y enlace, con sus permisos. Cliente: excluido, su número no prueba quién es | Lectura y reporte con credencial habilitada para ese alcance | Comparar resultados, totales y exportación en A y B. Revocar entre descubrimiento y ejecución |
| Ejemplo de alta simple | Empresa, permiso de crear | Botón en el chat, con todo lo que se guarda a la vista | Ver el registro creado | Empleado que lo permitió: el mismo botón. Cliente: excluido | Guarda directo, con clave de idempotencia | Tocar dos veces, quitar el permiso antes de tocar y una propuesta vencida |
| Ejemplo de baja | Empresa, permiso de administrar | Abre la pantalla completa | — | Empleado vinculado: el enlace a la pantalla. Cliente: excluido | Guarda directo, con la versión esperada | Versión cambiada entre preparar y confirmar |
| Ejemplo de acuse personal | Sesión de la persona destinataria | Exclusivo de la persona al ver el contenido | Consultar conserva el estado de lectura | Excluido: el chat es de la organización | Excluido porque una credencial técnica no es el destinatario | Verificar que precarga, bot y credencial no consuman novedades |

**Regla del asistente contextual.** Toda funcionalidad debe poder descubrirse, entenderse y utilizarse mediante el Asistente, por voz o texto, con el contexto de la tarea, los permisos vigentes y los canales habilitados. Agregar una función o conectar una herramienta compatible no debe requerir reprogramar el agente.

Cada celda dice **sí** o el motivo por el que ese canal no puede. «Falta programarlo» no es un motivo: es una tarea. WhatsApp separa al **empleado**, que lo permitió desde la app y usa los permisos de su cuenta, del **cliente**, que recibe solo lo que la organización publicó para él. Lo que un empleado podrá consultar y confirmar por WhatsApp, y qué se contesta cuando no se puede, está en la [matriz de la base común de IA](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/inteligencia-artificial/etapas/ia-base-comun/spec-parte-canales.md) (pendiente), que sirve de modelo.

Para cada fila documentá el contexto mínimo de pantalla o conversación, la ayuda del manual permitida por acceso y la forma de volver. Si una operación es exclusiva de una persona o un canal, justificá el límite y probá la denegación. Incluí la alternativa sin IA. Esta regla guía el diseño y la revisión. La disponibilidad efectiva se verifica en cada entrega.

- La pantalla declara tarea, objeto, revisión, filtro y selección pertinentes. La persona puede ver y quitar la referencia. El servidor vuelve a resolver identidad, acceso, empresa, titularidad, módulo y permisos. Un borrador solo aporta campos elegidos explícitamente. Sin contexto válido, aclarar o denegar. Evitar enviar HTML, capturas, historial completo o secretos.
- El mismo servicio resuelve la operación desde la web, un audio transcripto, WhatsApp o una herramienta MCP admitida. Un cliente externo aporta su propio contexto autorizado. El proveedor conversa y propone. El sistema controla qué se ejecuta y cuándo corresponde confirmación. Nunca mezclar cuentas, sesiones o evidencias entre fuentes por proximidad en el chat.
- Probá el mismo pedido hablado y escrito, un cambio de selección o empresa, permiso retirado en vuelo, dos orígenes homónimos y una herramienta desconocida para el motor. Compará criterios, resultado y efecto autorizado, sin exigir idéntica redacción. Medí lecturas repetidas y duplicación de efectos ante reentrega. Revisá solo el alcance tocado.

**Identidad por canal.** Toda operación en nombre de una persona exige su cuenta registrada, autenticada y autorizada. El canal solo puede restringir los permisos vigentes. Revalidá antes de descubrir, ejecutar y entregar, incluso si la operación ya estaba en curso. El servidor resuelve la cuenta y el acceso. En empresa valida membresía, organización y, cuando corresponda, empresa. En Persona comprueba titularidad. Plataforma usa cuenta exclusiva y permisos individuales. El rol asigna permisos y la operación comprueba los permisos efectivos. El cliente, el modelo y el mensaje nunca eligen la identidad.

Documentá en cada fila la prueba de identidad, el alcance del canal y qué pasa al revocar. WhatsApp interno exige teléfono verificado y vinculado. Un cliente MCP personal exige autorización propia revocable. Separá la atención pública y las integraciones técnicas con permisos propios. Ninguna sirve de alternativa para completar una acción personal denegada. Probá cambio de empresa, acceso retirado en cola y denegación por invocación directa. [Contrato de diseño y escenarios](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/inteligencia-artificial/etapas/ia-p1-capacidades/spec-parte-identidad.md).

**Regla de extensibilidad.** Cada operación nueva o modificada de negocio se entrega con su API y su capacidad versionada para el Asistente y MCP. El módulo declara entradas, salidas, descripción, permisos, alcance, canales, confirmación y pruebas. La web, Inicio, WhatsApp y los clientes MCP reutilizan el mismo servicio y reglas. La disponibilidad depende de la identidad y del canal. Para una exclusión de seguridad o de competencia del canal registrá el motivo concreto y una prueba de denegación. Declarar una capacidad nunca la publica para todos.

Agregar una funcionalidad o conectar otro servidor compatible no debe exigir reprogramar el Asistente. Registrá la capacidad en el módulo o incorporá el contrato descubierto y aprobado en la conexión. Evitá condiciones por cliente, rubro, proveedor o nombre de herramienta en el motor, sus instrucciones y los canales. Si hace falta otro transporte o una autenticación distinta, incorporalos en su adaptador. Al revisar, demostrá que el catálogo y la ejecución cambian con el registro y los permisos aunque el motor permanezca igual.

1. **Acciones.** Para cada alta, edición, baja, reactivación y eliminación indicá ID y versión, pantalla, adaptador, datos permitidos, permiso y ruta de guardado. La IA prepara en modo de lectura y la persona confirma en la pantalla real. Decí también si es simple o delicada, según la [enmienda del 26/12 de la 0068](/decisions/0068-acciones-del-asistente#enmiendas): lo simple se va a confirmar con un botón en el chat. Aplicá [la receta del asistente](/guides/agregar-una-accion-al-asistente).
2. **Consultas y reportes.** Registrá la lectura puntual y la búsqueda. Para datos operativos analizables implementá el dataset semántico con dimensiones, métricas, filtros y límites cerrados, transacción de solo lectura y RLS. Aplicá visibilidad antes de ordenar, paginar, contar o exportar. Probá también que un campo reservado no se pueda inferir mediante filtros.
3. **MCP.** Incorporá al [catálogo existente](/features/mcp) las lecturas, reportes y escrituras admitidas por [ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp). Usá el mismo servicio de Application, credencial de la organización, permisos efectivos, cuota `integrationCall`, auditoría e idempotencia por credencial para las escrituras. Documentá las exclusiones por operación. Las credenciales técnicas no heredan una sesión humana ni los permisos de Plataforma.
4. **Pruebas.** Cruzá la matriz con las rutas, el cliente generado y el catálogo descubierto por cada perfil. Probá tanto listar como invocar directamente tras revocar el permiso o apagar el módulo. Verificá también la aplicación sin Asistente o Integraciones instalados. `AssistantActionDeclarationTests`, `CapabilityCoverageTests` y `McpDocumentationTests` controlan declaraciones e inventarios. Las pruebas de conducta demuestran el aislamiento efectivo.

## 4. Probá concurrencia y escalado horizontal

Para cada escritura explicá qué impide que dos pedidos válidos rompan la misma regla. Suponé que llegan a réplicas distintas, sin afinidad de sesión. Un bloqueo en memoria solo protege a una de ellas. Probalo con dos actores sincronizados sobre el recurso compartido. Verificá el estado final y cuántos efectos salieron.

| Caso | Control y prueba |
|---|---|
| Dos altas disputan el último cupo o la misma clave | [Guardado](/rules/guardado) con validación previa y una unidad de trabajo por método público que escribe. Dentro, locks → lecturas → reglas → escrituras. Usá restricciones o exclusión compartida según la regla. Dos procesos deben respetar el límite. |
| Dos ediciones parten de la misma versión | [Concurrencia](/rules/concurrencia) de punta a punta. La segunda recibe 409 sin pisar la primera. La pantalla permite resolverlo sin perder el borrador. |
| Doble clic, reconexión o respuesta perdida | Aplicá [No duplicar](/rules/idempotencia) a los POST que crean o envían. Conservá la clave por operación y elegí el modo adecuado. Probá repetición en curso, terminada y con otro cuerpo. Cubrí también dos claves distintas para la misma regla de negocio. |
| Caída antes o después del commit, mensaje repetido o proveedor sin respuesta | Guardá la intención en la transacción y ejecutá el efecto externo después. Probá rollback, reentrega y recuperación con [trabajos de fondo](/rules/trabajos-de-fondo). Si el proveedor pudo aceptar el envío, aplicá [resultado incierto](/decisions/0066-lo-que-no-se-sabe-si-salio) antes de reintentar. |
| Una organización concentra el tráfico o una réplica reinicia | Pasá las preguntas de [Rendimiento](/rules/rendimiento). Revisá recursos ocupados en espera y en reposo, lotes, turnos, límites distribuidos y [caché por generaciones](/rules/cache). Comprobá que otra organización pueda avanzar y nunca reciba datos de la primera. |

### Workers por evento y RabbitMQ

Para cada trabajo nuevo identificá el hecho que lo despierta, la familia, la cola, el dueño del dato y del efecto, la identidad estable, el plazo, los reintentos y cómo recuperar un resultado incierto. Aplicá [trabajos de fondo](/rules/trabajos-de-fondo) y la [transición por familia](/decisions/0083-transporte-rabbitmq).

- Encolá mediante `IMessageQueue` en la unidad de trabajo del cambio. El outbox queda en el mismo destino operativo. Infrastructure conecta con RabbitMQ. Antes de habilitar una familia verificá la ruta, los lectores de ambas versiones, el tratamiento de fallidos y la reversión. Un solo productor por efecto. Respetá el transporte vigente de las familias anteriores hasta el corte.
- Esperá señales. El publicador activa la escucha antes de drenar al arrancar o reconectar. Los reintentos corresponden a trabajo identificado. Nunca agregues consultas periódicas de pendientes en un worker, cron, chequeo de salud, métrica ni pantalla. Reservá Hangfire para calendario y respetá los rescates existentes durante la transición.
- Validá ámbito, destino y contrato al consumir. La clave de reparto no autoriza. Entrá al alcance correcto antes de abrir conexión. Revalidá permisos, pertenencia y módulo cuando el efecto dependa de ellos. Usá turnos por organización ante ráfagas. Confirmá la entrega solo con resultado durable o continuación recuperable.
- Medí SQL por origen con varias réplicas y la cola vacía. Exigí **cero consultas periódicas nuevas para descubrir pendientes**. Separá el mantenimiento común. Probá rollback, caída tras commit, pérdida del publicador, reconexión, reentrega tras el efecto y reversión. Verificá recuperación, un solo efecto por identidad y progreso de otra organización.

### Varias réplicas y Redis

Declará en la spec quién decide cada invariante. Todas las copias comparten la misma autoridad lógica por clave. Si se despliegan varios nodos Redis, probá con esa topología el cambio de primario y la desconexión de una sola API mientras la otra sigue operando. Varios Redis independientes no coordinan un cupo global.

- Con la caché caliente, revocá un permiso en una copia y consultá desde otra. Repetí con Redis lento, caído y recuperado. Verificá que se respeten las generaciones y que no se mezclen organizaciones o accesos.
- Disputá el último cupo desde dos copias. Para cuotas HTTP comprobá el paso a PostgreSQL y la vuelta. Para exclusión estricta de negocio usá la garantía transaccional de [Dos personas a la vez](/rules/concurrencia). Simulá pérdida de la reserva con un proveedor en vuelo y respuesta tardía del dueño anterior.
- Registrá qué topología se probó realmente. Una prueba con dos API y un Redis cubre el uso compartido. La conmutación de varios nodos requiere su propia prueba en el entorno que la ofrece.

**Ejemplo de traspaso de Soporte.** Si un pedido local se confirmó y se perdió la respuesta de Jira, simulá esa pérdida y la reentrega del mensaje. Comprobá que se pueda consultar el pedido local, que se reconcilie el resultado antes de volver a crear y que otra organización no lo encuentre por ID, búsqueda ni adjunto. La clave HTTP por sí sola no cubre la entrega al proveedor.

## 5. Completá la experiencia

Seguí el `AGENTS.md` del front, sus fichas y el tablero aprobado. Incluí carga, vacío, error, reintento, conflicto, acceso revocado y navegación directa según el recorrido. Revisá teclado, lector de pantalla, teléfono y escritorio. Verificá el cambio de organización con datos ya cacheados.

Usá [resources es/en](/rules/textos-y-traducciones) e i18next con claves y argumentos equivalentes. Revisá permisos, estados, validaciones, plurales, correos y mensajes además de la pantalla. Aplicá las fichas de fechas, formatos, moneda y datos de referencia que correspondan. Cuidá los datos sensibles en [Registros](/rules/logs) y errores. Si hay [avisos](/features/notificaciones-integracion), [acciones del asistente](/guides/agregar-una-accion-al-asistente), reportes o MCP, comprobá los mismos límites del servicio en cada canal.

## 6. Elegí el control que detectaría el error

1. Para una regla de negocio, escribí el [test dirigido](/rules/tests) que falla por el motivo esperado y hacelo pasar. Para RLS, locks y rollback probá contra PostgreSQL. Para efectos externos usá dobles controlados. Los proveedores reales requieren el visto bueno del usuario.
2. Para una convención transversal, revisá los tests de arquitectura, el [arnés estático](/architecture/arnes) y los [controles del cambio](/guides/reglas-del-cambio). Actualizá la ficha y extendé el control pertinente si hay una brecha. Por ejemplo, para un módulo revisá `ModuleIsolationTests`, `ModuleControllersTests`, `CoreTextsNeutralTests` y `ModuleRemovalGuideTests`.
3. Si queda una comprobación repetible que cruza archivos o repos, consultá el [catálogo de arneses](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md). Extendé el más cercano o [creá uno específico](/guides/agregar-un-arnes) si ninguno cubre el riesgo. Probá una infracción y un caso válido con fixtures, verificá archivo y causa, registralo en el catálogo y corré `--detectar`. Un detector textual no demuestra que una carrera esté resuelta.
4. Aplicá los detectores según su entrada real. `reglas` mira el índice preparado, `alinear-etapas` controla la spec, `conformidad --detectar --plan <ruta>` compara la etapa con su alcance y `realinear-docs` y `estado-docs` revisan la documentación. Desde el back usá `node scripts/arneses/arnes.mjs <nombre> --detectar` con los argumentos correspondientes. Resolvé los hallazgos propios. Informá por separado lo ajeno o pendiente.

## 7. Verificá y publicá lo que cambió

- Cerrá cada tarea de código con su prueba dirigida y el build de la solución del back o, en el front, Vitest dirigido, `tsc -b` y lint de lo tocado. Antes de subir corré `node scripts/tocado.mjs` en cada repo que tocaste. Antes del commit revisá el diff por uso real, entradas hostiles e ingreso, volumen y escala. Respetá el flujo de tickets y los [dos hitos de una etapa](/guides/conducir-una-etapa). Las suites completas y el recorrido tienen su momento en esos hitos.
- Creá o actualizá la [ficha funcional](/rules/documentacion) en `docs/features/` con su matriz vigente, «Carpetas» y «Lo verifica». Enlazá las fichas de Asistente, reportes y MCP, los punteros de carpetas nuevas, la guía de retiro y la configuración u operación afectada. Incorporá cada cambio funcional al manual con «Para probar», resultado esperado y prueba automatizada por repo afectado. Renová la captura con datos ficticios si cambia la pantalla. Los planes, las specs y las evidencias privadas quedan fuera del sitio.
- Si agregás una página, revisá su ubicación en [el menú](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/docs-site/build.mjs). Probá el convertidor con `node --test scripts/docs-site/build.test.mjs` y la salida con `node scripts/docs-site/build.mjs` cuando corresponda. Revisá los enlaces generados.
- Commiteá solo las rutas propias según el flujo vigente. Al llegar a `main`, [el workflow](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.github/workflows/docs-site.yml) valida la web y genera la rama `docs-site`. Solo CI escribe esa rama. Comprobá la ejecución correspondiente y la página en Mintlify antes de anunciarla como publicada. Si la entrega queda en un PR, el CI sigue en cola o la web aún muestra la versión anterior, indicá qué falta.

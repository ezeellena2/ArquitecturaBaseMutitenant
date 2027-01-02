# Arneses ejecutables

Un **arnés ejecutable** es una rutina que se corre a mano o programada: **detecta** con un script (0 tokens), **arregla solo** lo mecánico (0 tokens), le pasa a un modelo barato **solo** lo que pide criterio y **deja anotado para vos** lo que es una decisión de producto o un cambio de código. Termina con un commit en una copia de `HEAD` (`.local/arneses/copias/<arnés>-<fecha>`), sin ramas, worktrees ni push. Las decisiones están en el [ADR 0037](../../docs/decisions/0037-arneses-ejecutables.md).

No es lo mismo que [el arnés estático](../../docs/architecture/arnes.md) (fichas, punteros y `HarnessTests`), que **frena** el build cuando algo se rompe pero no arregla nada.

## Catálogo

| Arnés | Qué hace | Repos |
|---|---|---|
| [`reglas`](#reglas-del-cambio) | comprueba las reglas del cambio preparado. Solo detección | back |
| `coordinador` | cruza KAN con PR abiertos, commits y cambios locales. Agrupa las revisiones y propone trabajo sin tomar tickets | back y front |
| [`seguridad`](seguridad/instrucciones.md) | comprueba preguntas, controles y referencias de los dos repositorios. Solo inventario con `--detectar` | back y front |
| `regresiones` | prueba el lector de Excel y el servicio de autocarga de E25 en memoria, sin pagar un proveedor | back |
| `realinear-docs` | alinea docs y punteros con el código: corrige rutas, símbolos, `arbol.md`, punteros e índices; crea y borra lo que quedó viejo | back y front |
| `estado-docs` | dice qué documentos quedaron viejos, terminaron o están fuera de formato: el código de una ficha funcional que cambió después, los planes de etapas cerradas, lo que anuncia una etapa que ya cerró y lo que nadie enlaza. Solo informa, con `--detectar` | back |
| `alinear-etapas` | controla que las etapas que faltan programar estén completas y alineadas: secciones de cada spec, tableros contra el lienzo, permisos, decisiones, enlaces, orden de las etapas y estados, y que lo que el backlog pone antes de una etapa pendiente lo tome un plan. También revisa las propuestas IA del maestro, sus specs, anexos, vínculos entre operación, tarea y prueba, y estados de las guías en ambos anchos. Si falta el front informa la omisión. Este control no registra etapas ni autoriza el desarrollo. Solo informa, con `--detectar` | back (lee el lienzo del front) |
| `conformidad` | lo que no está en la spec no entra: de los commits con `Tarea: <clave>/`, marca las tablas y columnas de las migraciones nuevas, los códigos de error, los permisos, las funcionalidades, las rutas del contrato exportado (o de los controllers), los caminos del router y los componentes nuevos de `src/shared/ui/` que el plan, su spec y sus partes no nombran. Solo informa, con `--detectar --plan <ruta del plan>` | back y front |

## Premisas del plan

Para un desarrollo nuevo, seguí los [diez pasos](../../docs/guides/nuevo-desarrollo.md#premisas-del-plan). La [plantilla](../../docs/plans/plantilla.md#premisas-) mantiene la relación con las fichas, piezas y reglas de cierre. Desde el back, `node scripts/arneses/alinear-etapas/premisas.mjs docs/plans/ejemplo/plan.md --crear "Ejemplo"` genera un borrador. Con la misma ruta usá `--actualizar` después de editar, `--verificar` para consultar y `--cierre` para la revisión final. Salida 0 si no hay bloqueos, 2 con pendientes obligatorios y 1 para errores de uso. Sin modelo ni dependencias nuevas.

El paso 3 exige [crecimiento e históricos](../../docs/guides/nuevo-desarrollo.md#paso-3-crecimiento-e-históricos-a-diez-años). Un plan previo sin esa pregunta puede recibir ediciones de texto con aviso. Al retomarlo completá la fila. El coordinador, el índice y el CI usan el mismo evaluador. El revisor coteja el resultado observado con las pruebas.

## Reglas del cambio

Los listados directos de tablas crecientes se comprueban con las marcas del índice o de la revisión. Para filtros ambiguos se pide revisión de volumen. [Alcance y excepciones](../../docs/guides/reglas-del-cambio.md).

**Matriz de puertas.** `node scripts/arneses/reglas/puertas.mjs` genera por salida estándar la tabla TSV del índice de Git. Con `--resumen` solo muestra el conteo y los errores. Cruza OpenAPI, pantallas, acciones, capacidades y las excepciones de `CapabilityCoverage/*.tsv`. Las versiones se cotejan por separado.

La columna web distingue pantalla declarada, API y ausencia de ruta propia. **MCP declarado** indica si el contrato permite ese canal. **Acceso MCP actual** indica qué identidad admite el catálogo. Por ejemplo, una consulta de trabajos de Plataforma puede declarar «Sí» y seguir [pendiente de la conexión personal de operador de P5](../../docs/plans/inteligencia-artificial/etapas/ia-base-comun/spec-parte-operadores.md). La credencial de Empresa está sujeta a los permisos de la integración y no representa a la persona.

Las exclusiones GET por canal también se comprueban en lecturas e informes, incluso cuando la conexión está pendiente. Si el contrato contradice una exclusión, revisá la ruta y el archivo TSV indicados. Una excepción de escritura no impide usar un POST de búsqueda como lectura.

El hook y el CI lo comprueban cuando cambia alguna de esas fuentes. Una puerta sin motivo, un permiso diferente entre acción y catálogo o una ruta ausente frenan el cambio. El informe no ejecuta acciones ni acredita paridad de comportamiento. Probar por operación las mismas condiciones, efectos, errores y auditoría según la [guía](../../docs/guides/nuevo-desarrollo.md#usarlo-desde-claude-u-otra-ia).

Los [23 casos de comportamiento](../../docs/guides/reglas-del-cambio.md#los-23-casos-de-comportamiento) y [los seis de réplicas, MCP y colas](../../docs/guides/reglas-del-cambio.md#seis-casos-de-réplicas-mcp-y-colas) usan los catálogos del [back](reglas/comportamiento.mjs) y el [front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/scripts/reglas/comportamiento.mjs). El hook elige por ruta de producción preparada. En el back, `node scripts/arneses/reglas/comportamiento.mjs --listar` muestra los métodos y sin la opción los ejecuta. En el front, usá `node scripts/reglas/comportamiento.mjs --listar`. Los [12 casos del front](../../docs/guides/reglas-del-cambio.md#los-12-casos-de-comportamiento-del-front) agregan una prueba por fuente modificada para accesos, API, listados, borradores, confirmaciones y teléfonos. En tickets se agregan a la verificación de los cambios reservados. Las pruebas de integración requieren Docker.

Los [13 casos revisados](../../docs/guides/reglas-del-cambio.md#los-13-casos-de-revisión-manual) se integran en el control existente. Una alta de evidencia se identifica por la ruta, sin analizar el adjunto para clasificarlo. Para `appsettings*.json` se inspeccionan las activaciones explícitas de detalle de errores en las líneas del cambio. Los diagnósticos omiten los valores de configuración y las URL.

De los [9 casos de revisión manual](../../docs/guides/reglas-del-cambio.md#los-9-casos-de-revisión-manual), cinco agregan avisos sobre líneas tocadas. El back revisa la limpieza de archivos, el desplazamiento horario, el país del teléfono y el catálogo de WhatsApp. El front revisa respuestas simuladas en los scripts de recorrido real. Los avisos no ejecutan las pruebas de la aplicación.

El front tiene su propio [hook](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/scripts/hooks/pre-commit) y [control](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/scripts/reglas/cambio.mjs). En ese repo, usá `node scripts/reglas/cambio.mjs` o agregá `--ultimo` para revisar el último commit. El coordinador usa ese mismo módulo sobre la reserva. En GitHub buscá **CI → Summary → Reglas del cambio del front**. La [guía de los dos repos](../../docs/guides/reglas-del-cambio.md) explica qué se comprueba antes del commit y qué requiere ejecutar las pruebas.

El [hook de commit](../hooks/pre-commit) lee el índice de Git, incluso con un commit parcial. En los tickets, `revisar`, `verificar` y `entregar` usan los archivos modificados de la reserva contra HEAD, incluidos los nuevos sin agregar. En CI se compara HEAD con el estado anterior al push (`--desde <base>`) o con el primer padre del merge en un PR. El análisis usa Node y Git sin compilar, invocar modelos ni iniciar servicios.

**Dónde ver los hallazgos.** En la terminal del commit o del ticket aparece cada error o aviso con archivo, línea y ficha. En GitHub abrí **Actions → Compilar y probar → corrida → Summary → Reglas del cambio**. El detalle también queda en **Compilar y tests rápidos → Revisar reglas del cambio**. Cada aviso indica qué revisar. Un error impide continuar.

El arnés lee el contexto de los archivos C# modificados en `src/` salvo `Migrations/`. Informa las líneas modificadas, las llamadas atravesadas por un cambio y el retiro de protecciones reconocidas. Para los `.resx` de Application y Api compara solo las claves agregadas, modificadas o retiradas con el otro idioma del mismo índice o commit. En tickets usa los recursos de la reserva y, para una pareja sin cambios, HEAD. Los errores frenan la entrega. Los avisos piden revisar el caso.

Los `.cs` de `tests/` se revisan con reglas de xUnit, reloj y cancelación. Los `.md` y `.mdx` de `docs/` se comparan con la versión previa, incluso en commits exclusivamente documentales. Para los enlaces relativos nuevos con extensión, el hook y CI comprueban la existencia de destinos en lotes de rutas exactas. Las anclas se comprueban en la misma página `.md`. El coordinador también comprueba anclas entre páginas locales. El control completo de la documentación sigue en `estado-docs` y en la publicación de Mintlify.

Si una línea agregada en C# contiene un posible código de país, moneda, zona o cultura, el arnés consulta los códigos de las semillas en una sola llamada a Git por corrida. Usa el índice en el hook, el commit en CI y HEAD como referencia en tickets. La revisión de JSON y del código compilado queda en `ReferenceDataHardcodeTests`.

Para detectar posibles copias de 100 tokens, el arnés compara los archivos C# de producción del cambio en memoria, sin lecturas adicionales de Git. Solo avisa si hay un token en una línea modificada de alguno de los dos tramos. El índice de coincidencias se descarta después de cada corrida. `DuplicateCodeTests` usa Roslyn y compara también con los archivos intactos.

Consultá la [guía visual de los 34 temas](../../docs/guides/reglas-del-cambio.md) para distinguir los errores que frenan el commit de los avisos que requieren revisión. En Mintlify está en **Desarrollo → Cómo trabajamos → Arneses del cambio**.

Para anticipar el hook, ejecutá `node scripts/arneses/reglas/cambio.mjs` después de preparar el cambio. Con `--ultimo` revisa el último commit. Para obtener el informe local del índice, usá `node scripts/arneses/arnes.mjs reglas --detectar`. El análisis es textual y acotado. Los tests de arquitectura e integración siguen comprobando tipos, recorridos, aislamiento efectivo y rollback.

### Entregas pendientes en la hoja de ruta

Al modificar un plan, el hook y el PR contrastan sus entregas con la [hoja de ruta](../../docs/plans/plan-de-desarrollo.md) de la misma revisión. Al modificar solo la hoja, avisan de los retiros nuevos en los planes que enlazaba o enlaza. El aviso indica plan, línea y entrega. No bloquea, cambia estados ni habilita trabajo.

Para revisar el conjunto usá `node scripts/arneses/arnes.mjs alinear-etapas --detectar`. Para contrastar una guía local usá el mismo comando con `--guia ruta/a/guia.md`. Si existe «Terminar lo empezado», lee esa sección. El índice y el PR no necesitan la guía local. Al contrastar un plan con etapas enlazadas, leen los planes hijos de la misma revisión. El detector general usa el catálogo de la copia que revisa.

- Se toma el estado «en curso» o una entrega integrada o verificada en un plan abierto como señal de inicio. Confirmá en `main` si hay dudas. Un hito verificado no cierra los que le siguen. El estado de cada fila tiene prioridad sobre el resumen del plan.
- Usá la tabla de **Entrega**, **Fase** o **Ticket** con **Alcance**, o títulos como `## Entrega 2 · Logo`. Marcá lo completo en la columna **Estado**. Mantené lo parcial como pendiente.
- Enlazá el plan y anotá la clave de cada entrega, por ejemplo `[Soporte](soporte/plan.md) · S2 y S2b`. Para números locales escribí «entrega 2» junto al enlace. Si la clave se repite, agregá el nombre de cada parte. Si hay varios planes en una línea, escribí cada clave después de su enlace y antes del siguiente plan. Una fila verde no sustituye lo pendiente.
- Si falta una referencia, contrastá el texto y la implementación. Anotá lo pendiente ese día o aclará el cierre parcial. Las descripciones libres requieren revisión manual. No se deduce que una prueba pasó por haberla nombrado.

## Programa de entregas

El registro de [Pantallas MCP](../../docs/plans/inteligencia-artificial/etapas/ia-pantallas-mcp/plan.md) reúne el plan, la especificación y los casos en `IA-PANTALLAS-MCP`. El detector de propuestas revisa P0 a P7 por separado. Una etapa detectada sigue en su estado documental hasta verificarla.

El coordinador y el conductor consultan el mismo orden de la [hoja de ruta](../../docs/plans/plan-de-desarrollo.md). El operador necesita distinguir una entrega verificada de un diseño aprobado y un bloqueo de etapa de una reserva de archivos.

| Acción | Alcance y referencia | Si falla | Prueba |
|---|---|---|---|
| Consultar el programa local | Planes, especificaciones y decisiones del repositorio | Rechazar referencias desconocidas, duplicados y ciclos | Casos del grafo en `coordinador/programa.test.mjs` |
| Elegir un ticket | Cruzar la cola de Jira y las dependencias de etapa antes de reservar | Excluirlo de candidatos y mostrar el requisito | Cola, comparación y reserva sin escribir en Jira |
| Iniciar un plan | Verificar requisitos antes de programar | Detenerse ante un requisito abierto o sin comprobación | Conductor con agentes falsos |

El programa no asigna tickets, no cambia permisos del producto y no hace llamadas a proveedores. La comprobación de disponibilidad técnica no implica autorización para iniciar trabajo.

Desde la raíz del back, `node scripts/arneses/coordinador/programa.mjs` lista las etapas. Con `--json` devuelve el estado, los requisitos directos, los que faltan y los tickets asociados. Con `--plan docs/plans/soporte/plan.md` comprueba dependencias, contrato y los diez pasos de ese plan antes de iniciar o retomar. Si falla devuelve código 1 sin modificarlo. El lector de cada plan informa el resultado al conductor, que frena ante un bloqueo o una lectura incompleta.

Actualizá [el programa](coordinador/etapas.mjs) al aprobar una dependencia o verificar una entrega. Las filas representan condiciones de entrada. En planes de varias fases la clave indica la primera fase, y el contrato y las tareas internas conservan el orden del plan. `verificada` satisface una dependencia. Un diseño aprobado, una entrega externa por confirmar o el código listo por sí solos no la satisfacen. Validá el cambio con `node --test scripts/arneses/coordinador/programa.test.mjs` y `node scripts/arneses/arnes.mjs alinear-etapas --detectar`. N11 puede avanzar desde N4, N6 y N8. N12 requiere también la rama de N10. El cobro real espera facturación de Plataforma, y el modo de prueba tiene su propio recorrido.

La cola conserva por separado los bloqueos de Jira y los del programa. La comparación de paralelos y el inicio de una reserva exigen ambos para los tickets vinculados. Los trabajos ya reservados conservan su flujo de revisión y entrega. Las pruebas de Diseño, entorno real y proveedor se comprueban en su etapa.

## Cómo elegir el siguiente arreglo

El hito `ASIGNAR` de [etapas.mjs](coordinador/etapas.mjs) exige los cierres explícitos de Auditoría local (`REV-AUD`), RabbitMQ local (`RABBIT`) y Arneses (`ARNESES`). Mientras falte alguno, `preparar` y `paralelos` permiten analizar, e `iniciar` rechaza toda reserva nueva, incluidas las devoluciones. Las reservas existentes conservan sus controles y la posibilidad de entregar o liberar. Actualizá los estados con evidencia de cada cierre. Al quedar los tres verificados, siguen vigentes los controles propios de cada ticket.

Desde la raíz del back, con `JIRA_EMAIL`, `JIRA_TOKEN` y `GITHUB_TOKEN` en el entorno y acceso de lectura a KAN y ambos repos, corré

```bash
node scripts/arneses/coordinador/actualizar.mjs
node scripts/arneses/arnes.mjs coordinador --detectar
```

Si usás conectores, pasá el corte completo por entrada estándar a `actualizar.mjs --stdin`. El JSON lleva `issues` (Jira con key y fields de summary, status, issuetype, parent, priority, description e issuelinks) y `prs` (todos los abiertos, cada uno con repo back o front, number y title). La fecha indica cuándo se importó. El archivo local conserva títulos, nombres de archivo y datos de planificación, sin cuerpos de PR, comentarios ni descripciones completas. Si falla la consulta, actualizá antes de elegir.

Abrí `.local/arneses/coordinador/cola.md`. Revisá primero los casos sin PR identificado y compará los candidatos con `node scripts/arneses/coordinador/ticket.mjs paralelos` según [ticket](../../.agents/skills/ticket/SKILL.md). Ordena primero por tipo (errores antes que tareas) y prioridad. El último informe de regresiones de las últimas 24 horas desempata por cantidad de casos fallidos y luego se usa el número de KAN. Aparta decisiones de KAN-11, bloqueos entrantes abiertos, menciones en títulos de PR o en los últimos 200 commits por repo y coincidencias de archivo con cambios locales o trabajo en curso. Las coincidencias por nombre pueden ser parciales o falsas. Verificá el ticket y el código. Un corte de más de 24 horas deja de sugerir candidatos.

## Flujo de un ticket

**Manual y QA.** Incluí en el alcance la guía de `back/docs/manual/<área>/`, su captura si cambia la pantalla y la prueba de conducta de cada repo afectado. Actualizá en esa misma guía los pasos o el comportamiento y «Para probar» con datos, acción y resultado esperado. El control compara el contenido con la base. Cambiar solo el formato, la captura o el índice de QA no alcanza.

- Para renovar solo la pantalla modificada, desde el front ejecutá por ejemplo `node scripts/capturas-manual-funciones.mjs formularios/cargar`. El script abre la SPA con los datos de prueba de las galerías, sin usar proveedores. Para una tarea nueva agregá su caso al listado. Para el recorrido de ingreso se conserva `capturas-manual.mjs` con el entorno E2E aislado. Revisá que el archivo muestre el resultado y no tenga datos reales.
- En el back, incluí la guía en el commit del cambio. Si solo cambia el front, prepará primero el commit del manual en el back. En el mensaje del front agregá una línea `Manual-QA: <SHA completo del back>`. El commit del back tiene que estar disponible en el remoto antes del CI del front. Usá un vínculo nuevo por cambio.
- Para un cambio exclusivamente interno sin efecto observable, verificá con `ticket.mjs verificar KAN-123 --interno="motivo concreto de por qué se conserva la conducta"`. Repetí el mismo motivo en una línea `QA-interno: <motivo>` del commit. Se revisa la justificación en el PR. Esta declaración no elimina la prueba dirigida ni los requisitos de regresión del coordinador.
- El coordinador verifica antes de entregar. El trabajo de CI «Manual y QA» vuelve a comprobar cada commit. Una copia de trabajo no tiene los hooks: corré el mismo control antes de subir con `node scripts/docs-site/impacto.mjs back --ci <sha de la base> <sha final>`. El alcance se estima por rutas y la revisión confirma que la prueba, la captura y la explicación correspondan al cambio.

La [guía versionada](../../.agents/skills/ticket/SKILL.md) define el proceso y los estados. Este apartado solo describe la herramienta. Desde el back, ante una divergencia revisá los cambios locales de `.claude/skills/ticket` y `.claude/skills/pr` contra `.agents/skills/`. `node scripts/arneses/coordinador/ticket.mjs sincronizar` actualiza esas dos guías y el estándar de tickets. Volvé a leer la fuente si la sesión empezó con una copia vieja.

El ejemplo usa una clave ficticia. Reemplazá la clave y las rutas por las del caso. Actualizá el corte como se indica arriba y confirmá quién trabaja en Jira. No pegues texto del ticket como comando.

```bash
node scripts/arneses/coordinador/ticket.mjs preparar KAN-90001
node scripts/arneses/coordinador/ticket.mjs iniciar KAN-90001 back/src/ArquitecturaBaseMultitenant.Application/Services/Roles/RoleService.cs back/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Roles/RoleServiceTests.cs
node scripts/arneses/coordinador/ticket.mjs ampliar KAN-90001 front/src/areas/business/roles/pages/RoleEditorPage.tsx front/src/areas/business/roles/pages/RoleEditorPage.test.tsx
# Antes del arreglo, con las pruebas permanentes ya escritas
node scripts/arneses/coordinador/ticket.mjs rojo KAN-90001
# Después del arreglo
node scripts/arneses/coordinador/ticket.mjs revisar KAN-90001
node scripts/arneses/coordinador/ticket.mjs verificar KAN-90001
node scripts/arneses/coordinador/ticket.mjs entregar KAN-90001
node scripts/arneses/coordinador/ticket.mjs liberar KAN-90001
```

| Acción | Qué comprueba |
|---|---|
| `preparar` | Consulta archivos, planes, fichas, ADR, referencias y pruebas sin reservar. Admite rutas explícitas. |
| `paralelos [KAN-90001 KAN-90002 ...]` | Agrupa candidatos del corte sin reservar. Sin claves revisa todos los pendientes. Separa las devoluciones y los archivos sin identificar o ambiguos. |
| `iniciar` y `ampliar` | Una reserva por ticket en `.local/arneses/coordinador/KAN-<n>.activo.json`. Una reserva previa en `activo.json` sigue vigente hasta que la libere su dueño. Usá rutas completas desde `back/` o `front/`. Ampliá antes de editar. |
| `renovar-bases` | Coteja el trabajo preparado en una copia con las dos bases acordadas antes de trasladarlo. [Cómo renovar](#renovar-las-bases-de-una-reserva). |
| `rojo` | Con solo los tests modificados, exige una aserción fallida por archivo. No acepta fallos de compilación, filtros vacíos ni excepciones de entorno. Para .NET se ejecuta la clase y para Vitest o Node, el archivo. Los scripts de Node de `front/scripts/` y `back/scripts/arneses/` requieren una prueba `.test.mjs` del mismo repo. Revisá que falle por el motivo esperado. |
| `revisar` | Analiza rutas nuevas y cambios respecto de HEAD. Aparta archivos ya sucios al reservar. Las reglas y comprobaciones están en [controles.mjs](coordinador/controles.mjs). |
| `revisar KAN-90001 --ajenos="motivo" <rutas>` | Tras confirmar la independencia con el dueño, indicá todas las rutas dudosas exactas con prefijo `back/`. Solo admite texto de páginas existentes de manual o QA fuera de las áreas propias y JPG nuevos de `.codex-attachments/`. Guarda motivo, estado y huellas en la reserva. Si cambian, revisá otra vez la lista completa. |
| `verificar` | Ejecuta pruebas dirigidas y controles de arquitectura, build, TypeScript, lint o contratos según corresponda. Invalida la verificación previa. |
| `entregar` | Exige verificación vigente, archivos idénticos y base compatible. Calcula lo que guardará Git con `read-tree` y `add` en un índice temporal por repo. Así respeta los finales de línea de la base y los atributos del archivo sin modificar el índice compartido. Para lógica de C#, TS y scripts de arneses requiere pruebas permanentes en el repo correspondiente. En errores exige que sean las que fallaron antes. |
| `entregar KAN-90001 --base-verificada` | Solo para revisión sobre el commit ya probado si entró código ajeno en `src` o `tests`. Muestra las bases originales. Rechaza historia divergente y cambios en las rutas reservadas, contratos o compilación. `validar-pr` sigue comprobando el padre del commit. Para publicar sobre código incompatible hace falta verificarlo. |
| `liberar` | Quita la reserva incluso si se abandona. No da por aprobado el trabajo. |
| `validar-pr KAN-90001 back <sha>` | Antes de publicar, compara base, rutas y contenido del commit individual con la entrega. Usá el SHA completo y repetí con `front` si corresponde. |
| `reservar-ficha KAN-90001 <pr> <padre> front/docs/rules/<ficha>.md` | Solo para el exceso de líneas de una ficha web ya entregada. Comprueba el original con `validar-pr`, la punta y la base del PR abierto en GitHub y las reservas. Mantiene la entrega y la prueba anterior. |
| `validar-ficha KAN-90001 <hijo>` | En la fila rápida verifica que el único cambio de un hijo directo quite exactamente los renglones vacíos sobrantes junto a títulos. Corre «mantiene completas todas las fichas» de `src/test/harness.test.ts` en una copia del hijo y vuelve a comprobar la entrega, la reserva y el PR. Exige el informe JSON nuevo de esa ejecución de Vitest, con el archivo y el caso exactos aprobados. La consola y los informes anteriores no acreditan el resultado. Informa ambos SHA y el árbol exacto. [Procedimiento](../../.agents/skills/ticket/SKILL.md#ficha-web-ya-publicada). |
| `reservar-titulo KAN-90001 <pr> <padre> back/docs/features/<ficha>.md` | Reservá una ficha funcional del servidor incluida en la entrega validada. Exige el PR abierto del mismo repositorio y su punta y base exactas. |
| `validar-titulo KAN-90001 <hijo>` | Solo permite retirar el prefijo del ticket del título en negrita. Compara el texto fuente y el convertido para Mintlify, controla las reglas y vuelve a cotejar la reserva y la entrega. [Procedimiento](../../.agents/skills/ticket/SKILL.md#título-de-una-ficha-del-servidor). |
| `reservar-manual KAN-90001 <pr> <padre> back/docs/manual/<área>/<página>.mdx <ejemplo> <prueba> <sha256>` | Antes de editar, acordá con quien integra los dos números de línea y el SHA-256 de la fuente completa esperada en UTF-8 con LF. Solo una página ya entregada y libre. |
| `validar-manual KAN-90001 <hijo>` | Verifica las dos aclaraciones de texto en Paso a paso y Para probar, la página convertida, las reglas y la cobertura de Manual y QA. Conserva el expediente y exige revisión del incremento. [Procedimiento](../../.agents/skills/ticket/SKILL.md#aclaración-del-manual-publicado). |
| `revision KAN-90001 1 2` | Registra dos hallazgos de la primera vuelta. Invalida la entrega para el PR y conserva la base, las rutas y la huella en `KAN-90001.devuelta.json`. Cero indica aprobación. |
| `preparar` e `iniciar` con `--retomar=back/0123456789,front/abcdef0123 --motivo="Qué queda pendiente"` | Para una entrega parcial integrada en ambos repos, después de la clave y antes de las rutas. Revisá la última mención de cada lado. Si solo uno menciona el ticket, usá únicamente su referencia. Se rechaza toda mención posterior en cualquiera de los dos. [Procedimiento](../../.agents/skills/ticket/SKILL.md). |
| `preparar KAN-90001 --devolucion=1` e `iniciar KAN-90001 --devolucion=1` | Retoman solo la vuelta local indicada. Comprueban el contenido exacto, las rutas en Git y la mención revisada, si había una. Al retomar, la aprobación se comprueba en la historia de ambos repos aunque haya salido de los últimos 200 commits. No admiten rutas adicionales. La consulta no reserva. |
| `metricas [KAN-90001]` | Resume tiempo transcurrido, controles, intentos, entregas, hallazgos, devoluciones y consumo registrado localmente. |

**Trabajo en paralelo.** Un ticket por chat. Los grupos son estimaciones por nombres de archivo, carpetas y áreas de QA. Revisá el código, las dependencias funcionales y las sesiones ajenas al coordinador. Incluí las rutas de pruebas y manual en `preparar` e `iniciar`. En devoluciones usá solo el número de vuelta y después `ampliar`. Una reserva activa bloquea la misma clave, archivos comunes, dependencias entre tickets y cambios compartidos de contratos, migraciones o compilación. El coordinador compara y reserva en una sola operación. Solo excluye cambios nuevos de vecinos activos o de entregas intactas, además de las rutas independientes de `alcance.mjs`. `rojo` y `verificar` ejecutan los comandos en copias temporales de ambos repos con los commits del inicio de la corrida y solo los cambios reservados. El coordinador pide un [turno](#turnos-de-pruebas) por ticket. Usa la fila pesada cuando la reserva incluye código .NET y la de pruebas dirigidas para el resto. Si otra sesión modifica una ruta reservada, coordiná con su dueño antes de continuar.

En una devolución, `rojo` ejecuta solo los archivos de prueba nuevos o modificados en esta vuelta sobre la implementación devuelta completa. Si hubo rojo en la entrega anterior, hace falta otro en esta vuelta. El rojo conserva el commit donde falló la prueba. Un cambio posterior de C# o TypeScript en otra carpeta fuera de las rutas reservadas, contratos y migraciones permite verificar la corrección en la base nueva sin repetir el rojo. La entrega exige la misma prueba y el verde vigente. La verificación nueva incluye todo el cambio. Nunca reapliques el parche encima del trabajo local ni restaures un comprobante anterior. Si el contenido ya cambió desde la revisión, coordiná antes de editar.

`entregar` y `validar-pr` aceptan avances de la base que solo afectan rutas independientes según [alcance.mjs](coordinador/alcance.mjs), como un plan de otra etapa durante un arreglo de C#. Conservan el commit probado y exigen el contenido exacto de la entrega. Una historia divergente, un cambio en contratos compartidos o en el código o configuración del mismo repo requiere revisión. Si la verificación ya pasó, probá primero `entregar` y revisá las rutas que indique antes de repetir las pruebas.

Para importar consumo, pasá por entrada estándar la salida JSON de Claude o el JSONL de Codex a `node scripts/arneses/coordinador/ticket.mjs consumo KAN-90001 codex sesion1` (o `claude`). Usá solo una sesión atribuible al ticket. Para otras herramientas, `manual` lee un objeto con `tokensEntrada`, `tokensSalida` y `costoUsd` opcional. La misma sesión reemplaza el total anterior. Solo quedan contadores en `metricas.jsonl`. No se estiman tarifas ni horas de programación.

El coordinador no escribe en Jira ni GitHub. La comprobación previa a publicar es local. La revisión independiente y CI siguen siendo necesarias. Pruebas del flujo incluidas en CI

```bash
node --test "scripts/arneses/coordinador/*.test.mjs"
```

### Retomar un par ya integrado

`preparar` solo informa. Al iniciar con las dos referencias, si hay una entrega anterior, el coordinador guarda y compara sus bytes en `.local/arneses/coordinador/historial/<clave>.<sha256>.entrega.json` antes de abrir la reserva. Si se interrumpe antes de reservar, repetí con el mismo par comprobado. Solo se reutiliza una copia idéntica. Una diferencia detiene el inicio. Si ya hay reserva, consultá su estado y continuá con el dueño. El historial no habilita publicaciones. Cada complemento requiere sus propias pruebas y su entrega.

### Renovar las bases de una reserva

Solo el dueño de la reserva, antes de trasladar, con los dos índices respaldados y sin rojo, verificación, entrega ni devolución registrados. Si cambió una ruta reservada después de `iniciar` o `ampliar`, mantené la reserva y acordá con quien integra los dos commits completos de `main`. Compará los identificadores de los árboles con los respaldos. Usá el mismo nombre de rama del ticket en ambos repositorios de la copia. Desde el back principal, ejecutá el cotejo con los valores acordados.

```text
node scripts/arneses/coordinador/ticket.mjs renovar-bases KAN-90001 mi-copia codex/kan-90001-filtros <main-back> <main-front> <árbol-back> <árbol-front>
```

1. Sin huella solo informa. Revisá las bases de origen y destino, los dos árboles, el total de rutas, cada cruce y cada baja. La rama debe partir de la base original y el trabajo debe estar preparado en el índice, sin cambios sueltos. El principal debe estar alineado con `origin/main` y libre en las rutas afectadas.
2. Solo pueden cruzarse `docs/contracts/openapi.json`, `src/shared/api/generated/schema.d.ts` y `validation.ts` intactos en el borrador, y bajas disjuntas de `FileSummaryBaseline.txt` respaldadas por los archivos propios. Otro cruce requiere resolverlo con quien integra. No edites el expediente.
3. Confirmado el cotejo, repetí el comando agregando la huella como último argumento. Si cambió el corte, volvé a cotejar. Si se interrumpe, repetí la misma confirmación. Una sola sustitución conserva las rutas, las referencias anteriores y los índices. Ninguna prueba queda acreditada por renovar.
4. Reservá cualquier ruta adicional con `ampliar` antes de editarla. Trasladá las fuentes intactas, conservá las bajas de ambos lados y regenerá desde las bases aprobadas con el build del back y `npm run contracts` en la copia web. Ejecutá el circuito habitual de revisión, prueba y entrega. Al verificar, la compilación aislada debe reproducir OpenAPI y el control web compara ambos lectores. Si falla una comprobación, coordiná el desvío antes de seguir.

La regresión [renovar-bases.test.mjs](coordinador/renovar-bases.test.mjs) reproduce el cambio de reserva, los cruces, la interrupción y la verificación con repositorios ficticios.

### Tarjetas de Formularios con una traducción previa

Cuando los dos `src/modules/assistant/locales/{es,en}/assistant.json` de la web principal ya tenían un cambio sin preparar únicamente en `operations.firstSave`, conservá esos archivos tal como están. El dueño del ticket de Formularios acuerda con PR la copia, rama, bases y huellas SHA-256 de los archivos completos de la principal, primero español y después inglés. Compará las huellas con las del respaldo previo. No las recalcules para aceptar un cambio.

1. Completá primero la renovación que corresponda y el traslado a la copia de trabajo. Si el ticket exige un rojo, registralo antes de sumar las tarjetas. Con los dos recursos todavía intactos en la copia, sin verificación ni entrega previa, ejecutá desde el back principal lo siguiente.

   ```text
   node scripts/arneses/coordinador/ticket.mjs ampliar KAN-<n> --tarjetas <copia> <rama> <base-back> <base-front> <sha256-es> <sha256-en>
   ```

2. Solo en esa copia web, en cada idioma agregá `icon` como primera propiedad de `actionCard.actions.forms` y de `actionCard.actions.formcatalogs`, con dos espacios por nivel. Cada `icon.edit` exige los siete textos `name`, `open`, `applied`, `appliedLink`, `target`, `noPermission` y `noTarget`, además de `fields` con solo `icon` y `remove`. Ambas acciones usan `appliedLink` para mostrar el enlace después de guardar. Prepará ambos archivos en el índice de esa rama. Al trasladar las demás rutas a las principales, **excluí estos dos archivos**.
3. Seguí con `revisar`, `verificar` y `entregar`. El control incluye `AssistantActionCard.test.tsx` y mantiene las pruebas de Formularios, el manual y la captura de Asistente. El PR debe tener la base exacta y los archivos verificados. Conservá la revisión independiente y `validar-pr`. Si cambia una huella, la rama, el índice de los dos recursos o una base, detené el traslado y consultá con PR antes de seguir. Para alinear la principal después de integrar, acordá primero con su dueño cómo preservar el cambio pendiente.

La [prueba con repositorios ficticios](coordinador/ticket.test.mjs) cubre las dos altas en ambos idiomas y el rechazo de cambios ajenos incluso al validar el commit.

## Turnos de pruebas

**Optativa desde el 02/01/2027, por decisión del dueño.** Las pruebas corren directo. Donde otra guía pida turno, manda esta línea. Sirve si la PC está muy cargada o si dos corridas necesitan los mismos puertos. Una prueba que falla por tiempo se repite sola antes de tocar el código.

Ejecutá desde el back principal con Node 24 del proyecto. Pasá un paso por llamada. El carril reconoce el comando y comparte los turnos entre chats mediante SQLite local de Node en `.local/copias/`. No guarda los argumentos del comando.

```powershell
node scripts/arneses/carril.mjs estado-fila
node scripts/arneses/carril.mjs fila --dir <copia> "node scripts/tocado.mjs"
node scripts/arneses/carril.mjs fila --dir <copia> "dotnet build ArquitecturaBaseMultitenant.slnx"
node scripts/arneses/carril.mjs fila --dir <copia-front> "node scripts/recorrido-usuario.mjs --no-build --width=390"
node scripts/arneses/carril.mjs fila --dir <otra-copia-front> "npm test -- PhotoViewer.test.tsx"
```

| Turno | Simultáneos | Uso |
|---|---:|---|
| Pesada | 1 general o 2 acotadas | Build, integración con `--filter-class`, pruebas de tickets con .NET y `node scripts/tocado.mjs`. **La suite entera del back no entra:** toma la PC una hora y frena a los demás. Corre en GitHub, de noche o con `gh workflow run ci.yml --ref <rama>`. Si la pidió el usuario o es el cierre de una etapa, sumá `--entera "<quién la pidió>"`. |
| Recorrido | 1 | `recorrido-usuario.mjs --no-build` con su propio entorno. Pedí un turno por ancho para conservar la sesión y liberar el entorno entre pasadas. |
| Visual | 2 | Galerías aisladas (`capturar-etapa.mjs`, `visor.mjs` y `capturas-manual-funciones.mjs`, que abre un puerto fijo y no coincide con otra igual). Usá un puerto distinto de Aspire. |
| Rápida | 4 | Archivos de prueba explícitos de Node o Vitest, la carpeta de un módulo o de una página con `npx vitest run src/modules/forms`, `npx tsc -b`, `npx oxlint`, `npm run lint`, unitarias .NET filtradas sin build y controles de tickets de front en copias aisladas. |
| Exclusiva | 1 | E2E real y comandos sin clasificar, con redirección o tubería. Ocupan pesada y recorrido juntos. Una cadena con `&&` toma el turno de su paso más pesado, así que un script propio dentro de la cadena la vuelve exclusiva. |

**Cuándo se pueden solapar dos pesadas.** Usá las mismas órdenes desde la carpeta principal del back con `fila --dir <copia>`. La fila reconoce estos tres perfiles por la orden completa y la carpeta real del repositorio.

| Perfil | Orden dentro de las comillas | Condición |
|---|---|---|
| compilar | `dotnet build ArquitecturaBaseMultitenant.slnx --no-restore -m:2` | Back ya restaurado. Admite también `-m:1`. |
| integracion | `dotnet test --project tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/ArquitecturaBaseMultitenant.Api.IntegrationTests.csproj --no-build -- --filter-class ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting.SpaHostingTests` | Back ya compilado para el cambio. Una clase o método exacto (`--filter-method`), sin comodines. |
| web | `node scripts/tocado.mjs --trabajadores 2` | Front. Vitest admite uno o dos trabajadores. El reintento usa dos incluso si se pidió uno. Tipos y lint se ejecutan aparte. |

Se necesitan perfiles distintos y copias independientes, incluidos los repos hermanos. Antes de admitir la segunda se exigen 16 procesadores lógicos, CPU ocupada como máximo al 70 % en una muestra de 400 ms, 16 GiB de RAM disponible y 15 GiB libres en el disco de la copia. Solo mide quien podría entrar segundo, en un proceso separado de la transacción. Si la muestra falla o tarda más de 1,5 s, se mantiene el turno único. Tras una negativa se dejan pasar tres segundos entre muestras, sin dejar de comprobar si se liberó el primer lugar. Los procesos de esas órdenes reciben `DOTNET_PROCESSOR_COUNT=2` y `VITEST_MAX_WORKERS=2`. Son límites de paralelismo para las herramientas, sin reservar CPU en el sistema operativo. Las cadenas con `&&`, los comandos generales y las pesadas de versiones previas conservan el turno único. No omitas la restauración ni la compilación si hacen falta.

`node scripts/arneses/reglas/indice.mjs` solo comprueba formato. Toma una pesada normal y permite un recorrido en otro entorno. Para registrar la salida, redirigila por fuera de las comillas de la orden y conservá su código de salida. Mientras esperás, avanzá con otra tarea independiente sin editar los archivos en prueba.

Los turnos que usan la misma copia se excluyen aunque sean de categorías distintas, salvo los pasos rápidos entre sí o junto a una captura. Los rápidos se reparten los núcleos con `VITEST_MAX_WORKERS`. Para una captura propia con datos simulados y un puerto libre usá `--tipo visual "node mi-captura.mjs"`. La fila rechaza esa opción en compilaciones, pruebas, recorridos y capturas de puerto fijo. Quien prepara el script debe comprobar que solo capture. El back y el front hermanos de una copia solo se excluyen con un recorrido o una corrida exclusiva, que pueden usar los dos. Quien espera a su propia copia no les quita el lugar a las demás. Mantené las reservas de archivos y no uses los puertos de otra sesión. El análisis de código y la edición de documentos no piden turno. `ticket.mjs` ya lo solicita para verificar.

El orden es el de llegada para cada recurso. Usá `fila --prioridad alta` para un bloqueo puntual. A los dos minutos, un turno normal obtiene la misma prioridad y conserva su orden original. `--espera-ms 600000` permite limitar la espera a diez minutos. Por defecto son tres horas para la consola y diez minutos para un ticket. El vencimiento solo retira al que espera. Si un proceso termina, el próximo solicitante recupera su lugar una vez que también terminó el hijo registrado.

`estado-fila` informa PID, tipo, segundos de espera o ejecución y copia. Las pesadas acotadas muestran su perfil. La consola informa número, solicitud, inicio y fin en UTC aun si se entró de inmediato. Si hubo espera, incluye el último impedimento observado. Los lanzadores con SQLite de la versión anterior las ven como pesadas normales. El tipo, la copia y el orden se conservan, el perfil va en una tabla auxiliar asociada al turno. Si quedan lanzadores anteriores a SQLite, esperá a que terminen antes de adoptar esta versión. Los lanzadores que ya estaban esperando con la versión anterior conservan su lógica hasta terminar. No borres candados ni dupliques una corrida activa.

## Cómo reproducir el piloto de Excel

```bash
node scripts/arneses/arnes.mjs regresiones --detectar --binarios
node scripts/arneses/arnes.mjs regresiones --detectar --solucion
```

Elegí una modalidad. Con `--binarios` compila solo la prueba contra las bibliotecas Debug ya generadas en el proyecto de integración, que pueden estar atrasadas. Sin ese indicador usa una copia de HEAD en la fila pesada y compila el proyecto de prueba. `--solucion` incluye el build completo. Ninguna modalidad toma los cambios sin compilar del checkout.

El control usa dos cobros normales. KAN-773 agrega un total con fórmula y prueba el límite de 50. KAN-774 reparte datos en dos hojas y prueba la primera vacía. KAN-758 comprueba si se intenta la tercera fila tras un rechazo local en la segunda. Quedan por verificar el transporte, la persistencia y la reclasificación de KAN-775. Al arreglar cada ticket, llevá el caso a los tests del área para que corra en CI.

Ambos arneses son de solo detección. Salen con 0 sin hallazgos, 2 si hay casos para revisar y 1 si la corrida es inválida. Una falla de compilación, de control o de preparación nunca cuenta como defecto reproducido.

## Cómo se corre

```bash
node scripts/arneses/arnes.mjs                                  # lista los arneses
node scripts/arneses/arnes.mjs realinear-docs --detectar        # 0 tokens: una línea por hallazgo, la cuenta y el informe (sale 0 si no hay nada, 2 si hay, 1 si falló)
node scripts/arneses/arnes.mjs conformidad --detectar --plan docs/plans/notificaciones/etapas/n01-bandeja/plan.md
node scripts/arneses/arnes.mjs realinear-docs                   # corrida completa con el motor del manifiesto
node scripts/arneses/arnes.mjs realinear-docs --motor codex     # con Codex
node scripts/arneses/arnes.mjs realinear-docs --repo front --sin-modelo
node scripts/arneses/arnes.mjs --instalar                       # copia las skills de .agents/skills/ a .claude/skills/
```

| Opción | Qué hace |
|---|---|
| `--detectar` | solo detecta; sin copia, sin modelo |
| `--sin-modelo` | arregla lo mecánico y no llama al modelo |
| `--motor claude\|codex` · `--modelo <nombre>` · `--presupuesto <USD>` | pisan lo que dice `arnes.json` |
| `--repo back\|front` | un solo repo |
| `--plan <ruta>` | el plan de la etapa, para `conformidad`: su clave sale del nombre, sin la fecha ni `etapa-` |
| `--fusionar` | si todo verificó, trae el commit de la copia a la rama actual con `git fetch` y `git merge --ff-only FETCH_HEAD`, sin crear una rama; si la rama avanzó desde el corte, no fusiona y lo dice. Nunca desde una carpeta principal: el commit quedaría en `main` |
| `--sin-aislar` | no evita la config del usuario (para medir cuántos tokens cuesta cargarla) |

Los tests (`node --test "scripts/arneses/**/*.test.mjs"`) usan solo `realinear-docs/fixtures/`, repos de git temporales y ejecutables falsos de `claude` y `codex`: no leen el repo real ni llaman a un modelo. Ahí corre también `conductor.test.mjs`, que prueba el [conductor de etapas](../../docs/guides/conducir-una-etapa.md) con agentes falsos. Al lado del conductor viven dos herramientas suyas ([ADR 0071](../../docs/decisions/0071-conductor-en-carriles.md)): `carril.mjs` crea las copias de los carriles del back, entrega sus commits encima de main y asigna turnos a los procesos, y `verificar.mjs` corre el build y los tests del back mostrando solo lo que falla.

### Una corrida

1. Arma una copia de `HEAD` en `.local/arneses/copias/<arnés>-<fecha>`, como `/puerta`: `git clone --local` y `checkout --detach`. No suma ramas ni worktrees al repo, y el repo no la ve (`.local/` va a su `info/exclude`).
2. Detecta **dentro** de la copia (lo commiteado, no lo que tenés a medio hacer).
3. Aplica los hallazgos `auto` (parches con verificación del texto y de los permisos).
4. Si quedan hallazgos `modelo` (hasta `maxHallazgos`), llama al motor con la tarea en `.local/arneses/<arnés>/<fecha>.modelo.json`.
5. **Guardia:** todo archivo tocado fuera de `permisos` se revierte y la corrida falla.
6. Vuelve a detectar: no puede quedar ningún `auto`.
7. Corre `verificacion` del repo. Si algo falla, no commitea y deja la copia para mirar.
8. Commitea **en la copia** con el mensaje del manifiesto y escribe el informe en `.local/arneses/<arnés>/<fecha>-<repo>.md`, con el commit y cómo traerlo: `git fetch "<copia>" HEAD` y `git merge --ff-only FETCH_HEAD`. Con `--fusionar` lo trae solo y borra la copia; sin cambios, también la borra.

## Motores

| | Claude Code | Codex |
|---|---|---|
| Llamada | `claude -p` con `--append-system-prompt-file`, solo `Read Edit Write Glob Grep`, `--max-budget-usd` | `codex exec` con las instrucciones por stdin, `--output-schema`, `-o` |
| Config del usuario | `--setting-sources project --strict-mcp-config` | `--ignore-user-config` y, en Windows, `-c windows.sandbox="elevated"` |
| Tope | presupuesto en USD | `minutosMaximos` |
| Consumo | tokens y costo | tokens (costo n/d) |

Para apuntar a otro ejecutable: `ARNES_CLAUDE_BIN` o `ARNES_CODEX_BIN` (una ruta). El `codex` de npm puede ser más viejo que el de la app de Codex y no conocer el modelo del manifiesto.

## Cuándo corre

| Momento | Cómo |
|---|---|
| cuando quieras | `node scripts/arneses/arnes.mjs <arnés>`, o `/arnes <arnés>` en Claude Code o en Codex |
| al cerrar cada etapa | paso de la puerta ([arnes.md §6](../../docs/architecture/arnes.md#6-mantenimiento)) |
| programado | `pwsh scripts/arneses/programar.ps1 -Arnes realinear-docs -Motor claude -Hora 03:00 -Dias Lun,Jue` (con `-Consulta` o `-Baja` para ver o quitar la tarea) |
| en cada push | CI: `node --test` y `--detectar` informativo |

## Un arnés nuevo

Copiá `_plantilla/` y seguí [docs/guides/agregar-un-arnes.md](../../docs/guides/agregar-un-arnes.md).

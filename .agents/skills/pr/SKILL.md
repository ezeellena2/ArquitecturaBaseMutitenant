---
name: pr
description: Entrega un trabajo terminado, una tanda o un ticket de Jira por pull request, desde tu copia y tu rama. Revisa el cambio a fondo, lo prueba, abre el PR, explica en lenguaje llano en qué está el CI y por qué falló, lo integra cuando el usuario lo aprueba y alinea el main de la PC sin pisar el trabajo de otras sesiones. Usala cuando pidan sacar, revisar, integrar o explicar un PR, o entender por qué falló su CI.
---

# /pr <tanda o tickets> · /pr estado <n> · /pr cerrar <n>

Lleva a `main` un trabajo terminado y le explica a una persona en qué está cada PR. La [regla](../../../AGENTS.md#forma-de-trabajo) dice dónde se trabaja y quién aprueba. Acá está la mecánica.

Para un ticket individual rige además [la guía de tickets](../ticket/SKILL.md), que define los estados, la reserva y la entrega.

**[Ciclo de vida](../../../docs/rules/ciclo-de-vida.md).** En cada desarrollo revisá la fila de crecimiento del paso 3, la clasificación de las tablas y el cierre contra código y resultados. Contrastá consultas operativas, históricas y analíticas con el volumen y la concentración a diez años, también en el cliente.

## 1. Antes de empezar

1. **Traé `main` a tu rama:** `git fetch -q origin` y `git merge origin/main`. Resolvé lo que choque y volvé a probar eso. El CI compila tu rama unida con `main`, y una prueba nueva de otro chat puede no compilar con tu cambio.
2. **Mirá quién toca lo mismo:** `gh pr list` en los dos repos y los chats abiertos. Si dos PR cambian los mismos archivos, acordá cuál entra primero.
3. **Si el trabajo quedó sin guardar en una carpeta principal,** pasalo a tu copia y seguí ahí: `git -C <principal> diff HEAD -- <rutas>` y `git -C <copia> apply`, más los archivos nuevos. Confirmá antes que ninguna ruta sea de otro chat.
4. **El cupo de la semana** (`get_usage`): con 85 % se termina lo empezado, y con 95 % no se empieza.

## 2. La revisión a fondo, antes de abrir el PR

1. **Los tickets:** leé en Jira la descripción y los comentarios de cada uno. Los comentarios pueden cambiar el pedido, como la opción B de KAN-142. Compará línea por línea del diff contra «Qué pasa», «Arreglo sugerido» y «Cómo se comprueba»: cada punto, o está, o tiene un motivo escrito.
2. **Las reglas:** `AGENTS.md`, las fichas de `docs/rules/` que tocan los archivos y el chequeo 2.5 de [`ticket`](../ticket/SKILL.md). Eso incluye reutilizar las piezas existentes, la capa correcta, el tope de 8 dependencias de negocio (ADR 0039), una UoW por método público, `OperationLog` y `[LoggerMessage]`, y que convivan dos versiones (ADR 0060: un dato nuevo en el estado o en una cookie se lee aunque falte).
3. **Los tres cazadores de bugs:** las listas de `CAZADORES` en [`etapa.js`](../../workflows/etapa.js), es decir, lo que se rompe al usarlo, las entradas hostiles y el ingreso, y el volumen y la escala. Cada hallazgo, con los pasos de una persona.
4. **Regresión.** Revisá que el test falle por la causa correcta y después pase. Para un ticket individual usá la comprobación del coordinador sobre los mismos archivos. Si falta o cambió, recuperá la prueba en la copia aislada antes de validar el arreglo. Las tandas sin esa comprobación demuestran el fallo en su copia.
5. **La documentación que quedó vieja:** si cambió una regla, un contrato, un encabezado, una cuota o una clave de configuración, se toca la ficha (`docs/rules/`, `docs/features/`, `docs/despliegue/`). También sale del backlog la línea que el PR resuelve. En un ticket individual incluí la documentación pertinente en el mismo alcance verificado. Para una tanda va en un commit aparte del mismo PR.
6. **Lo que encuentres lo arreglás vos, en tu copia,** y volvés a probar solo eso.

## 3. Armar los commits

1. **Uno por tema,** con lo que cambia junto: código, prueba, contrato generado, ficha y manual.
2. **El manual se controla commit por commit,** no en el PR entero. Un commit que toca código del producto lleva, en ese mismo commit, su página de `docs/manual/` con «Para probar», o la línea `QA-interno: <motivo>`. En el front lleva `Manual-QA: <SHA>` del commit del back ([detalle](../../../scripts/arneses/README.md#flujo-de-un-ticket)). Si falta, no se arregla con otro commit. Comprobalo antes de subir: `node scripts/docs-site/impacto.mjs back --ci <sha de la base> <sha final>`.
3. **Dos tickets en un PR** van en dos commits hermanos, los dos sobre `origin/main`, y un commit de unión como punta de la rama. `validar-pr` rechaza dos encadenados.
4. **Un archivo generado,** como `docs/contracts/openapi.json`, se suma tal como lo deja la compilación. Si `git diff --ignore-cr-at-eol` no muestra nada, solo cambiaron los finales de línea: no lo sumes.

## 4. Probar

1. **Lo que tocaste, por la [fila de pruebas](../../../scripts/arneses/README.md#turnos-de-pruebas):** desde el back principal, `node scripts/arneses/carril.mjs fila --dir <tu copia> "node scripts/tocado.mjs"`, y lo mismo con el front. Dice qué queda para GitHub.
2. **Si algo falla,** mirá primero si la PC está cargada. Un test que se pasó de tiempo se corre una vez más, solo.
3. **Una copia rota** no se arregla con `reset --hard` ni `clean`: se arma otra.

## 5. Abrir el PR

Para un ticket individual, antes del push ejecutá desde el back principal `node scripts/arneses/coordinador/ticket.mjs validar-pr KAN-<n> <back|front> <sha>`. Si el commit difiere, frená y volvé a verificar. No alcanza con que coincidan los nombres de archivo.

Si el CI de una [ficha web ya publicada](../ticket/SKILL.md#ficha-web-ya-publicada) exige quitar líneas vacías, conservá la validación del original. Para el único hijo documental exigí reserva, `validar-ficha` y revisión del incremento. Publicá el SHA comprobado sobre la misma punta, sin forzar.

Para retirar la clave interna de un [título de una ficha del servidor](../ticket/SKILL.md#título-de-una-ficha-del-servidor), exigí `validar-titulo` sobre el hijo, con el padre verificado, el árbol y la página convertida. Conservá la clave en el PR y en el plan interno.

Para [aclarar un requisito en un manual ya publicado](../ticket/SKILL.md#aclaración-del-manual-publicado), cotejá antes de editar los dos párrafos y la huella del archivo completo. Exigí `reservar-manual`, `validar-manual` y revisión del hijo directo. Conservá la entrega original y publicá únicamente el árbol comprobado sobre la misma punta.

1. `git push -u origin <rama>` y después `gh pr create --base main --title "<tipo>(<área>): <qué> (KAN-…)" --body-file <cuerpo>`. Usá el mismo nombre de rama en los dos repos: el CI del front busca esa rama en el back.
2. **El cuerpo:** qué cambia, con una fila por ticket si hay varios; «Revisión», con las reglas y los cazadores; «Cómo se probó», con números; `Jira: KAN-…` si corresponde y el pie de Claude Code.
3. Vinculá el PR a la sesión con `ccd_pr get_status` o `bind_pr`. Para tickets individuales, los estados de Jira se actualizan según la guía de tickets una vez abiertos todos los PR necesarios.
4. **Dos PR sin archivos en común** avanzan en paralelo, cada uno desde `origin/main`, y se integran en el orden que pida la persona. El del manual entra antes que el del front.

## 6. El CI, paso por paso, y qué hacer si falla

Ambos repos ejecutan CI en cada PR y al subir a main. Un nuevo commit cancela solo la corrida anterior de ese PR. El control obligatorio sigue siendo `build-and-test`.

- **Back.** El PR corre lo más cercano al cambio, en unos diez minutos, y su resumen dice qué eligió, por qué y qué espera la pasada completa. Al integrar no se repite nada si `main` queda con el mismo contenido que pasó en el PR, así que conviene integrar cuando el PR está al día con `main`. Todo entero corre de noche y a mano ([qué corre el CI](../../../docs/architecture/backend-hosting.md#22-qué-corre-el-ci)). Manual y QA y secretos corren siempre.
- **Front.** Igual que el back: corre las pruebas que toca el cambio, y todo entero de noche y a mano. Contratos, tipos, lint, dependencias, tamaño, secretos y Manual y QA corren siempre.
- **Etapas.** Agrupá las pantallas relacionadas con sus pruebas y manual en una entrega coherente por repo. En local corré las dirigidas y el build de cada cambio. La suite completa local y la verificación de la etapa siguen los hitos de AGENTS.md. Reutilizá las comprobaciones que siguen vigentes y repetí lo afectado. Antes de integrar comprobá la base, los cruces, los resultados del commit final y el manual correspondiente. Los tickets individuales conservan su circuito.

| Paso | Qué mira | Si falla |
|---|---|---|
| Probar generador de datos de referencia | los scripts de `scripts/datos-de-referencia` | un cambio en los datos de referencia: correr `npm test` en esa carpeta |
| Probar arneses ejecutables y la selección de pruebas | `node --test` de `scripts/arneses` y de `scripts/tocado`, por ejemplo que cada skill tenga `name` y `description`, o que una carpeta nueva de `src/` tenga sus pruebas asignadas | correr ese mismo comando; casi siempre es una skill mal formada o una carpeta sin destino en `scripts/tocado/destinos.mjs` |
| Detectar desvíos de documentación | `realinear-docs --detectar` | es informativo y no frena |
| Verificar formato | `dotnet format --verify-no-changes` de los `.cs` del PR | correr `dotnet format` sobre los archivos del PR y commitear |
| Compilar | build Release con `TreatWarningsAsErrors` | una advertencia ya es un error: arreglarla, nunca silenciarla |
| Verificar contrato OpenAPI versionado | que el build no cambie `docs/contracts/openapi.json` | el PR cambió el contrato y no trae el archivo regenerado: sumarlo desde la copia |
| Probar Domain y Application · Probar la arquitectura | las unitarias, en «Compilar y tests rápidos», y las reglas de la solución, en «Reglas de arquitectura» | leer el test que falló con `gh run view <id> --log-failed`; si no es del PR, comprobarlo contra `main` antes de tocar nada |
| Probar la parte N | las clases de integración elegidas, repartidas en trabajos de unos 3 minutos | el resumen del trabajo trae el caso que falló y su comando; el informe de xUnit queda en el artefacto `informes-integracion-<n>` |
| Mostrar los tests colgados | solo si falló: si ningún test avanzó en 10 minutos, `--hangdump` cortó la corrida y deja la lista de los que seguían corriendo (y el volcado, en el artefacto `volcado-del-cuelgue-<trabajo>`) | arreglar ese test; nunca subir el tope |

- **Los comentarios de bots no son revisiones.** Codex sin cupo o CodeRabbit con «fewer than 10 stars» no piden ningún cambio: se avisa en una línea y no se toca nada.
- **Un evento de Auto-fix** con una falla real se arregla en tu copia y se sube como commit nuevo a la rama. Nunca force-push.

## 7. Cerrar: integrar, alinear el `main` de la PC y cerrar los tickets

1. **Integrar, con el CI del PR en verde, la revisión hecha y el visto bueno del usuario para ese PR:** `gh pr merge <n> --merge --match-head-commit <sha> --subject "Merge: <qué> (#n)" --body "Jira: KAN-…"`, más el `Co-Authored-By`. Seguí el CI con `gh pr checks <n> --watch --interval 40 --fail-fast` y, después de integrar, el de `main` con `gh run watch <id> --interval 40 --exit-status`.
2. **Jira.** Para tickets individuales aplicá primero el cierre de la guía de tickets. Para las tandas, un comentario por ticket con qué se resolvió, el enlace al PR, el commit de la integración y los tests. Después, la transición `41` («Listo»), que lo deja en «Finalizada». Lo que quedó para otro ticket se anota, por ejemplo «`AllowedHosts` sigue en KAN-36».
3. **Alinear el `main` de la PC,** en los dos repos y enseguida. Con la app levantada, esperá: Vite recarga la página y le borra a la persona lo que no guardó.
   - **Solo si está instalada**, la tarea [«sincronizar main»](../../../scripts/hooks/README.md#sincronización-opcional) corre cada 15 minutos. A mano usá `bash scripts/hooks/sincronizar-main.sh`. El resultado queda en `.local/hooks/estado-main.txt`.
   - **Si dice que pisaría archivos sin commitear,** hay trabajo ajeno en esas rutas. Respaldalo en `.local/`, uní cada archivo a tres partes (`git merge-file`), probá el resultado en una copia y recién entonces avanzá: `git update-ref refs/heads/main <origin/main> <main de antes>`, que falla si otro lo movió, y actualizá el índice y el disco solo en las rutas que trajo GitHub.
   - **Nunca** con `reset`, `stash` ni un commit de todo lo que hay en la carpeta: el 2026-11-28 uno así deshizo el formato de otro PR.
4. **Limpiar:** la rama y tu copia, unos 6 GB. Si `node_modules` es un enlace a otra carpeta, sacá primero el enlace.

## 8. Explicarle a la persona

En cada aviso, cuatro cosas en lenguaje llano:

- **qué cambió,** por ticket y en una línea, como lo notaría alguien que usa la app;
- **en qué está:** «abierto, con el CI en Probar desde las 10:39», «mergeado como `fc8c7ed9`»;
- **qué falta,** y cuándo se espera;
- **qué tiene que decidir o hacer,** como mucho una cosa, con la opción recomendada primero.

Si algo falla, decí qué paso del CI cayó (con la tabla del punto 6), qué significa y qué vas a hacer. Si encontraste algo que el pedido no previó, como el contrato que sí cambiaba o un detector que iba a romper `main`, decilo primero y explicá por qué lo hiciste distinto.

## Errores pagados

- Un commit con código y sin su línea de manual obligó a cerrar el PR y abrir otro (PR 198): el control mira cada commit, y la rama no se reescribe.
- El `openapi.json` «solo finales de línea» de una carpeta escondía un cambio real del contrato, que solo mostró la compilación de la copia.
- Un push con el SHA vacío borra la rama y cierra el PR. Si armás commits con `commit-tree`, comprobá que el SHA exista antes de subirlo.
- No repitas pruebas aprobadas por cambios ajenos. Si falla la infraestructura, revisá la causa y reintentá solo el trabajo afectado.

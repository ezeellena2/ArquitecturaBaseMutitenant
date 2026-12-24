---
name: pr
description: Entrega una tanda o un ticket de Jira por pull request desde el checkout compartido, sin cambiar de rama. Arma la rama con un índice temporal, la prueba en una copia, la revisa a fondo y abre el PR. Explica en lenguaje llano en qué está el CI y por qué falló, mergea, pone main local al día sin pisar el trabajo de otras sesiones y cierra los tickets. Usala cuando pidan sacar, revisar, mergear o explicar un PR, o entender por qué falló su CI.
---

# /pr <tanda o tickets> · /pr estado <n> · /pr cerrar <n>

Sirve para llevar a `main` un trabajo terminado que espera en el working tree, como una tanda de tickets o un ticket suelto ([`ticket`](../ticket/SKILL.md), paso 5), y para explicarle a una persona en qué está cada PR. Sale de la entrega de las Tandas 8A y 9A (PR #10 y #11, 2026-11-29).

Para un ticket individual rige [la guía de tickets](../ticket/SKILL.md). Las opciones de varias tandas no habilitan a tomar varios tickets de To Do. Esta guía describe la mecánica de Git y CI, y la de tickets define los estados, la reserva y la entrega.

## Por qué se hace así

- **El checkout es compartido.** Varias sesiones trabajan a la vez en la misma carpeta, en `main` y sin commitear (`AGENTS.md`, «Forma de trabajo»). Por eso nunca se hace `git checkout` a otra rama, `stash`, `reset`, `clean` ni `checkout -- .`. Si cambiás de rama, el `git commit -- <rutas>` de otra sesión cae en tu PR, y un reset le borra el trabajo a esa sesión.
- **La rama se arma por fuera:** un índice temporal, `commit-tree` y `push <sha>:refs/heads/<rama>`. En GitHub queda igual que una rama hecha con checkout.
- **Se prueba en una copia** de ese commit dentro de `.local/copias/`, porque el checkout tiene trabajo de otros y no prueba lo que de verdad va en el PR.
- **`/ship` no sirve acá.** Solo arranca si lo tipea la persona, y trabaja sobre la rama del checkout, que es `main`, con trabajo ajeno a medio commitear. Esta skill hace su parte: revisa, arregla, mira el CI y mergea cuando la persona lo pidió.
- Con integración autorizada, seguí el CI con `gh pr checks <n> --watch --interval 40 --fail-fast` y confirmá el resultado final del SHA antes del merge. Para main, usá `gh run watch <id> --interval 40 --exit-status` sobre la corrida del merge. Mientras corre, avanzá con tareas independientes y conservá el orden de las dependencias.

## 1. Antes de empezar

1. **Mirá quién más está trabajando:** `ListAgents`, `git log -5`, `git status --short` y `git log origin/main..main`. Los commits locales sin subir de otra sesión importan. Por ejemplo, `DuplicateCodeTests` estuvo un rato en `main` local y no en `origin/main`: el CI del PR no lo corría, pero iba a romper `main` apenas se juntaran.
2. **La lista exacta de rutas** de la tanda va en un archivo del scratchpad, una por línea. Confirmá que ninguna sea de otra sesión y que ninguna de ellas la haya tocado un commit local sin subir. Si alguna la tocó, ver el paso 3.4.
3. **El cupo de la semana** (`get_usage`): la revisión y las corridas cuestan. Con 85 % se termina lo empezado, y con 95 % no se empieza.

## 2. La revisión a fondo, antes de abrir el PR

1. **Los tickets:** leé en Jira la descripción y los comentarios de cada uno. Los comentarios pueden cambiar el pedido, como la opción B de KAN-142. Compará línea por línea del diff contra «Qué pasa», «Arreglo sugerido» y «Cómo se comprueba»: cada punto, o está, o tiene un motivo escrito.
2. **Las reglas:** `AGENTS.md`, las fichas de `docs/rules/` que tocan los archivos y el chequeo 2.5 de [`ticket`](../ticket/SKILL.md). Eso incluye reutilizar las piezas existentes, la capa correcta, el tope de 8 dependencias de negocio (ADR 0039), una UoW por método público, `OperationLog` y `[LoggerMessage]`, y que convivan dos versiones (ADR 0060: un dato nuevo en el estado o en una cookie se lee aunque falte).
3. **Los tres cazadores de bugs:** las listas de `CAZADORES` en [`etapa.js`](../../workflows/etapa.js), es decir, lo que se rompe al usarlo, las entradas hostiles y el ingreso, y el volumen y la escala. Cada hallazgo, con los pasos de una persona.
4. **Regresión.** Revisá que el test falle por la causa correcta y después pase. Para un ticket individual usá la comprobación del coordinador sobre los mismos archivos. Si falta o cambió, recuperá la prueba en la copia aislada antes de validar el arreglo. Las tandas sin esa comprobación demuestran el fallo en su copia.
5. **La documentación que quedó vieja:** si cambió una regla, un contrato, un encabezado, una cuota o una clave de configuración, se toca la ficha (`docs/rules/`, `docs/features/`, `docs/despliegue/`). También sale del backlog la línea que el PR resuelve. En un ticket individual incluí la documentación pertinente en el mismo alcance verificado. Para una tanda va en un commit aparte del mismo PR.
6. **Lo que encuentres lo arreglás vos, en el checkout,** sobre las rutas de la tanda, y lo copiás a la copia de prueba. Antes de editar, confirmá que el archivo siga como lo revisaste con un índice temporal según el paso 3. Si cambió, consultá a la otra sesión.

## 3. Armar la rama sin cambiar de rama

1. **El índice temporal va siempre en un subshell:** `( export GIT_INDEX_FILE=<scratchpad>/index-x; ... )`. Si lo exportás en el mismo comando que un `git clone`, la copia arranca con ese índice y queda rota (pasó con la 9A).
   ```bash
   ( export GIT_INDEX_FILE=$SCR/index-x; rm -f $GIT_INDEX_FILE
     git read-tree origin/main && git add -- $(cat $SCR/rutas.txt)
     git diff --cached --stat origin/main | tail -1
     T=$(git write-tree) && C=$(git commit-tree $T -p origin/main -F $SCR/mensaje.txt)
     git branch <rama> $C )
   ```
2. **La base es `origin/main` después de un `git fetch`,** no `main` local, que puede tener commits ajenos sin subir.
3. **Un archivo generado en la copia,** como el `openapi.json` que se regenera al compilar, entra sin tocar el checkout: `git hash-object -w --path docs/contracts/openapi.json <archivo>` y `git update-index --cacheinfo 100644,<blob>,docs/contracts/openapi.json`.
4. **Si un commit local sin subir tocó una de tus rutas,** como el `backend.md` de la 9A, el archivo del disco trae también lo de ese commit. Aplicá solo tu parte: `git diff HEAD -- <ruta> > parche` y, con el índice temporal, `git apply --cached parche`.
5. **Antes de subir,** compará los blobs del árbol del PR con los de la copia probada. En la copia usá otro índice temporal, cargá la misma base con `git read-tree <base>`, agregá las mismas rutas con `git add -A -- <rutas>` y compará el resultado de `git write-tree` con el árbol del PR. Tienen que ser iguales. `git hash-object` por sí solo puede convertir a LF un archivo que Git conserva con CRLF. No normalices a mano ni cambies la configuración del repo.
6. `git rev-parse --short a b` falla («Needed a single revision»): `--short` admite una sola revisión.

## 4. Probar en una copia

1. Hacé `git clone -q -c core.autocrlf=true . .local/copias/<nombre>` y después `git -C <copia> checkout -q --detach <sha>`. Si otro commit local sin subir trae un detector (un test de arquitectura), sumalo a la copia con `git cherry-pick --no-commit <sha>`.
2. Los pasos van en un script de bash, que corre con `node scripts/arneses/carril.mjs fila "<bash.exe> <script> <copia> <salidas> ..."` (la fila pesada corre en cmd: un paso por renglón y su `<paso>-exit=$?`). Son los mismos pasos que el CI:
   - `dotnet restore`;
   - `dotnet format whitespace --folder --verify-no-changes --include <rutas>` y `dotnet format <slnx> --verify-no-changes --no-restore --include <rutas>`;
   - `dotnet build -c Release --no-restore`, con 0 advertencias;
   - `git diff --exit-code --ignore-cr-at-eol -- docs/contracts/openapi.json`. Si cambia, el contrato cambió de verdad y el archivo regenerado va en el PR. El checkout puede mostrar «solo CRLF» porque se compiló antes del cambio: lo que cuenta es la copia;
   - Application.UnitTests de lo tocado, ArchitectureTests entera e Integration de las clases tocadas y sus vecinas (`--filter-class "*.Clase"`, con Docker).
3. Una copia rota no se arregla con `reset --hard` ni `clean`, que no se permiten ni ahí: se arma otra en una carpeta nueva.
4. Al terminar el PR, borrá las copias (unos 6 GB cada una).

## 5. Abrir el PR

Para un ticket individual, antes del push ejecutá desde el back `node scripts/arneses/coordinador/ticket.mjs validar-pr KAN-<n> <back|front> <sha>`. Si el commit difiere, frená y volvé a verificar. No alcanza con que coincidan los nombres de archivo.

1. `git push -q origin <sha>:refs/heads/<rama>` y después `gh pr create --base main --head <rama> --title "<tipo>(<área>): Tanda X · <qué> (KAN-…)" --body-file <cuerpo>`.
2. **El cuerpo:** una tabla con una fila por ticket y qué cambia; «Agregado en la revisión»; «Revisión» con las reglas y los cazadores; «Cómo se probó», con números; `Jira: KAN-…` y el pie de Claude Code. Copiá el estilo del #10 y el #11.
3. Vinculá el PR a la sesión con `ccd_pr get_status` o `bind_pr`. Para tickets individuales, los estados de Jira se actualizan según la guía de tickets una vez abiertos todos los PR necesarios.
4. **Dos tandas sin archivos en común** pueden ir en paralelo, cada una desde `origin/main`, y se mergean en el orden que pida la persona.

## 6. El CI, paso por paso, y qué hacer si falla

Ambos repos ejecutan CI en cada PR y al subir a main. Un nuevo commit cancela solo la corrida anterior de ese PR. El control obligatorio sigue siendo `build-and-test`.

- **Antes de abrirlo,** corré `node scripts/tocado.mjs` en cada repo: prueba lo que cambió y dice qué queda para GitHub.
- **Back.** El PR corre lo que toca el cambio, y su resumen dice qué eligió y por qué. Al integrar no se repite nada si `main` queda con el mismo contenido que pasó en el PR, así que conviene integrar cuando el PR está al día con `main`. Todo entero corre de noche y a mano ([qué corre el CI](../../../docs/architecture/backend-hosting.md#22-qué-corre-el-ci)). Manual y QA y secretos corren siempre.
- **Front.** El PR reparte Vitest en tres grupos sobre una misma revisión del back. Deben pasar los tres. En main queda el resultado consolidado para auditoría y la cobertura separada. Se conservan contratos, compilación, lint, dependencias, tamaño, secretos y Manual y QA.
- **Etapas.** Agrupá las pantallas relacionadas con sus pruebas y manual en una entrega coherente por repo. En local corré las dirigidas y el build de cada cambio. La suite completa local y la verificación de la etapa siguen los hitos de AGENTS.md. Reutilizá las comprobaciones que siguen vigentes y repetí lo afectado. Antes de integrar comprobá la base, los cruces, los resultados del commit final y el manual correspondiente. Los tickets individuales conservan su circuito.

| Paso | Qué mira | Si falla |
|---|---|---|
| Probar generador de datos de referencia | los scripts de `scripts/datos-de-referencia` | un cambio en los datos de referencia: correr `npm test` en esa carpeta |
| Probar arneses ejecutables y la selección de pruebas | `node --test` de `scripts/arneses` y de `scripts/tocado`, por ejemplo que cada skill tenga `name` y `description`, o que una carpeta nueva de `src/` tenga sus pruebas asignadas | correr ese mismo comando; casi siempre es una skill mal formada o una carpeta sin destino en `scripts/tocado/destinos.mjs` |
| Detectar desvíos de documentación | `realinear-docs --detectar` | es informativo y no frena |
| Verificar formato | `dotnet format --verify-no-changes` de los `.cs` del PR | correr `dotnet format` sobre los archivos del PR y commitear |
| Compilar | build Release con `TreatWarningsAsErrors` | una advertencia ya es un error: arreglarla, nunca silenciarla |
| Verificar contrato OpenAPI versionado | que el build no cambie `docs/contracts/openapi.json` | el PR cambió el contrato y no trae el archivo regenerado: sumarlo desde la copia |
| Probar Domain, Application y Architecture | los tests rápidos, en «Compilar y tests rápidos» | leer el test que falló con `gh run view <id> --log-failed`; si no es del PR, comprobarlo contra `main` antes de tocar nada |
| Probar la parte N | las clases de integración elegidas, repartidas en trabajos de unos 4 minutos | el resumen del trabajo trae el caso que falló y su comando; el informe de xUnit queda en el artefacto `informes-integracion-<n>` |
| Mostrar los tests colgados | solo si falló: si ningún test avanzó en 10 minutos, `--hangdump` cortó la corrida y deja la lista de los que seguían corriendo (y el volcado, en el artefacto `volcado-del-cuelgue-<trabajo>`) | arreglar ese test; nunca subir el tope |

- **Los comentarios de bots no son revisiones.** Codex sin cupo o CodeRabbit con «fewer than 10 stars» no piden ningún cambio: se avisa en una línea y no se toca nada.
- **Un evento de Auto-fix** con una falla real se arregla en el checkout sobre las rutas del PR, se prueba en la copia y se sube como commit nuevo a la rama, otra vez con el índice temporal y con la cabeza de la rama como padre. Nunca force-push.

## 7. Cerrar: mergear, poner main al día y cerrar los tickets

1. **Mergear, con el CI del PR en verde** (las dos corridas): `gh pr merge <n> --merge --match-head-commit <sha> --subject "Merge: KAN-…, <qué> (#n)" --body "Jira: KAN-…"`, más el `Co-Authored-By`.
2. **Jira.** Para tickets individuales aplicá primero el cierre de la guía de tickets. Para las tandas, un comentario por ticket con qué se resolvió, el enlace al PR, el commit del merge y los tests. Después, la transición `41` («Listo»), que lo deja en «Finalizada». Lo que quedó para otro ticket se anota, por ejemplo «`AllowedHosts` sigue en KAN-36».
3. **Poner `main` local al día sin tocar el working tree** (el 2026-11-28, un «commit de todo» armado desde el checkout pisó el formato del PR #6):
   ```bash
   git fetch -q origin; OLD=$(git rev-parse main); THEIRS=$(git rev-parse origin/main)
   T=$(git merge-tree --write-tree $OLD $THEIRS)      # sale 0 si no hay conflictos
   git diff --name-only $OLD $T                        # tienen que ser solo las rutas del PR
   # con otro índice temporal sobre $OLD, agregá solo esas rutas y exigí que git write-tree sea igual a $T
   C=$(git commit-tree $T -p $OLD -p $THEIRS -m "merge: integrar origin/main en main local (PR #n)")
   git update-ref refs/heads/main $C $OLD             # falla si otro commiteó en el medio
   git add -- <las rutas del PR>                       # el índice alcanza al disco; quedan limpias
   ```
   Si `main` local no tiene commits propios (`origin/main` lo contiene), es un avance: `git update-ref refs/heads/main $THEIRS $OLD` y el mismo `git add`. Un archivo generado que en el disco solo tenía CRLF se iguala al de `HEAD` con `git show HEAD:<ruta> > <ruta>`, después de confirmar `git diff --ignore-cr-at-eol --quiet -- <ruta>`.
4. **Antes de subir `main`** con commits de otra sesión, corré ArchitectureTests sobre ese commit en una copia. Después, `git push origin main`, siempre de corrido (`git merge-base --is-ancestor origin/main main`).
5. **Limpiar:** la rama local (`git branch -d <rama>`), las copias y los índices temporales del scratchpad.

## 8. Explicarle a la persona

En cada aviso, cuatro cosas en lenguaje llano:

- **qué cambió,** por ticket y en una línea, como lo notaría alguien que usa la app;
- **en qué está:** «abierto, con el CI en Probar desde las 10:39», «mergeado como `fc8c7ed9`»;
- **qué falta,** y cuándo se espera;
- **qué tiene que decidir o hacer,** como mucho una cosa, con la opción recomendada primero.

Si algo falla, decí qué paso del CI cayó (con la tabla del punto 6), qué significa y qué vas a hacer. Si encontraste algo que el pedido no previó, como el contrato que sí cambiaba o un detector que iba a romper `main`, decilo primero y explicá por qué lo hiciste distinto.

## Errores pagados

- `GIT_INDEX_FILE` exportado en el mismo comando que un `clone` dejó la copia con otro índice (9A).
- El `openapi.json` «solo CRLF» del checkout escondía un cambio real del contrato, que solo mostró el build de la copia (9A).
- Un detector commiteado en `main` local y no en `origin/main` no corrió en el CI del PR. Habría roto `main` con la 8A si no se corría en la copia.
- `git reset --hard` no se permite ni en una copia: se arma otra.
- No repitas pruebas aprobadas por cambios ajenos. Si falla la infraestructura, revisá la causa y reintentá solo el trabajo afectado.

---
name: ticket
description: Toma un ticket de Jira del proyecto KAN (un error, una mejora o una decisión) y lo trabaja en su propio chat. Primero lo vuelve a analizar contra el código de hoy, lo muestra fallando en vivo en la app cuando se puede (en un entorno aislado, fuera de main) y explica en lenguaje llano qué pasa, si es real, qué tan probable es y con qué otros tickets se cruza. Plantea las premisas del proyecto que toca y decide si además del arreglo hace falta un freno (test de arquitectura, guardarraíl o arnés). Después recomienda arreglarlo, dejarlo para más adelante o descartarlo, y con el visto bueno del usuario lo programa con su test y lo deja en In Review. También hace un repaso rápido de varios tickets, para encontrar los que casi nunca pasan o están mal analizados. Usala cuando pidan tomar, analizar, arreglar o repasar un ticket KAN-….
---

# /ticket KAN-<n> · /ticket repaso <filtro>

Esta es la guía única para Codex, Claude, Antigravity y cualquier otro agente. Si otra copia difiere, manda este archivo versionado del back. Leé los [comandos y límites](../../../scripts/arneses/README.md#flujo-de-un-ticket). Trabajá desde el back aunque el ticket sea solo de front.

## Control común de un ticket individual

1. **Antes de tomarlo**, actualizá el corte de Jira y los PR de ambos repos. Ejecutá `node scripts/arneses/coordinador/ticket.mjs preparar KAN-<n>`. Leé el ticket, comentarios, planes, reglas y referencias de la ficha. Confirmá el estado vigente y los cruces en ambas plataformas. El repaso termina sin reservar ni mover nada.
2. **Antes de editar o pasar a En curso**, ejecutá `node scripts/arneses/coordinador/ticket.mjs iniciar KAN-<n> <rutas>` con los archivos y las pruebas dirigidas, incluidos los nuevos. Una reserva local por checkout. Si algo bloquea, resolvé el motivo antes de seguir. La reserva no concede permiso para escribir en Jira ni reemplaza la comprobación del dueño.
3. Seguí el análisis, las premisas, la elección del freno y la decisión del usuario de los pasos siguientes. Para lógica, demostrá el fallo con la prueba dirigida y corregí solo con autorización. Si el alcance crece, agregá las rutas antes de editarlas con `ampliar`.
4. **Antes de entregar**, ejecutá `node scripts/arneses/coordinador/ticket.mjs revisar KAN-<n>`. Revisá las nuevas reglas y riesgos detectados en el diff. Después corré `node scripts/arneses/coordinador/ticket.mjs verificar KAN-<n>` una vez. Cuenta como el build y las pruebas que efectivamente ejecutó. Completá las comprobaciones manuales y cualquier control faltante. Una ejecución fallida, incompleta o sobre otro código queda pendiente. Informá las rutas, las pruebas y sus límites. Sin commit directo en main para estos tickets.
5. Al entregar o dejar el trabajo, ejecutá `node scripts/arneses/coordinador/ticket.mjs liberar KAN-<n>`. No liberes una reserva ajena. Para retomar el mismo trabajo, comprobá primero quién lo tiene. El PR y los estados siguen el flujo de esta guía.

- **Jira:** el sitio es `ezequielellena0003.atlassian.net` y el proyecto, `KAN`.
  - Claude entra con el conector de Atlassian.
  - Antigravity entra con `twg`, de Atlassian Teamwork Graph CLI. Si no está, se instala con `/twg-setup`.
- **Cómo se escribe y se carga un ticket:** [estandar.md](estandar.md), en esta carpeta.
- **Reglas del código:** el `AGENTS.md` de los dos repos y las fichas de `docs/rules/`.
- **Si sos Antigravity,** además: `.local/antigravity/desarrollo.md`, que tiene la convivencia en `main` con las sesiones de Claude.

**Un chat por ticket.** El chat empieza con la clave y el título del ticket, por ejemplo «KAN-12 · Un correo corporativo revocado…», así se llama como el ticket. Si una misma tarea de un plan cubre otros tickets, este chat los trabaja juntos y lo avisa al empezar.

## 1. Tomar el ticket

1. **Leé el ticket entero,** con sus comentarios.
2. **Movelo** solo tras reservarlo y con autorización para escribir en Jira. Si está en «To Do», pasalo a «In Progress» y comentá «En análisis» con el nombre real del agente. Si ya está en «In Progress» con otro, frená y avisale al usuario.
3. **Buscá con qué se cruza,** en tres lugares:
   - **En Jira:** los tickets que nombran los mismos archivos, con JQL `project = KAN AND text ~ "<Archivo>"`, los de su mismo épico y los que su comentario marca como «se cruza con…».
   - **En los planes:** `grep -n "<T0N-MM>\|KAN-<n>" docs/plans/*.md`, con los números de sus etiquetas `antigravity-T0N-MM`. Si una tarea de un plan lo cubre, esa tarea manda: sus archivos, su test, su línea `Tarea:` y lo que el plan espera antes de arrancar. Por ejemplo, `docs/plans/2026-11-08-etapa-18-fotos-y-documentos.md` espera el código listo de la E17. Los otros tickets de esa tarea van en este mismo chat.
   - **En `git log`:** si alguien ya tocó esos archivos después de la fecha del ticket.

## 2. Volver a analizarlo, sin cambiar el código

No te fíes del ticket: el código cambia cada hora, y la revisión que generó estos tickets exageró la gravedad y se equivocó en varios. Comprobalo de nuevo:

1. **Seguí el recorrido real en el código de hoy** y anotá cada `archivo:línea`:
   - en el back: controller → servicio → regla o error → repositorio o puerto;
   - en el front: pantalla → hook → llamada.
2. **Buscá la barrera que lo frena:** un validador, un permiso, RLS, una cuota, un lock, un tope o un test que ya lo cubre. Muchas veces existe.
3. **Si no queda claro,** escribí el test que lo reproduce y corrélo con el test dirigido de `AGENTS.md`. En rojo, prueba que es real. No lo commitees todavía.
4. **Medí qué tan probable es en la vida real:** quién tiene que hacer qué, cada cuánto pasa, y si hace falta alguien con mala intención, datos raros o un proveedor que falle.
5. **Buscá piezas existentes y la capa correcta para el arreglo:** antes de redactar «Arreglo sugerido», revisá con `rg` qué helpers, value objects, validadores, builders/readers o utilidades ya existen en `Domain/ValueObjects/`, `Domain/Common/`, `Application/Common/`, `Infrastructure/` o `src/shared/`, para que la recomendación reutilice o centralice en lugar de proponer un parche `private` duplicado o lógica de negocio en controllers, `Api/Contracts`, infraestructura o UI.
6. **Planteá las premisas del proyecto que toca** (pedido del usuario del 2026-12-12). Antes de proponer un arreglo, escribí cuáles aplican y qué exige cada una, con su ficha o ADR:
   - aislamiento entre organizaciones (RLS, `ITenantScope`, 404 para lo ajeno) y accesos B2C, B2B y Plataforma;
   - varias copias de la Api y dos versiones a la vez (ADR 0060): qué pasa si el arreglo convive con la versión anterior;
   - escala: las cinco preguntas de [rendimiento](../../../docs/rules/rendimiento.md#las-preguntas-de-escala);
   - concurrencia, idempotencia, guardado en una sola transacción y efectos después del commit;
   - las decisiones de producto ya tomadas: un arreglo técnico nunca cambia lo que una persona ve o puede hacer sin preguntar.

   Un arreglo que rompe una premisa no sirve, aunque cierre el ticket.
7. **Decidí si necesita un freno, además del arreglo** (pedido del usuario del 2026-12-12). La pregunta es si el mismo error puede volver a programarse en otro lado:
   - **Es una clase de error** (una cola, un patrón de consulta, una forma de guardar): va un test de arquitectura o de convención que lo frene en todo el código, con una línea base que solo baja para lo que ya existe. Copiá de `ExternalWaitQueueTests` o `ConstantQueryRouteInventoryTests`.
   - **Hace falta un tope en la app** (un tiempo máximo, una cuota, un tamaño, un cupo): va un guardarraíl en el código, con su test de conducta.
   - **Se repite como tarea de mantenimiento** (realinear, detectar, medir): va un arnés en `scripts/arneses/` ([agregar-un-arnes](../../../docs/guides/agregar-un-arnes.md)).
   - **Es un caso único:** alcanza con el test dirigido del arreglo. Decilo con el motivo.

   El freno se suma a la ficha de `docs/rules/` que corresponda, en «Lo verifica».

## 3. Mostrarlo en vivo, cuando se pueda

Si el problema se ve en la app (una pantalla, un ingreso, un chat, una importación), mostralo fallando de verdad antes de recomendar. Se hace con el mismo mecanismo que la verificación de las etapas (`.agents/workflows/verificar-etapa.js`). Antes de arrancar, avisale al usuario que vas a levantar la app y que tarda unos minutos.

1. **Fijate que se pueda.** Si algo de esto falla, salteá la prueba en vivo y explicá por qué:
   - Docker responde (`docker info`);
   - quedan más de 15 GB libres en el disco C:;
   - no hay otro AppHost ni otro Vite levantado: mirá `aspire ps` y los procesos `dcp` y `node` con `vite`. La verificación y el recorrido usan los mismos puertos;
   - nadie está corriendo otra cosa pesada: mirá los procesos y el `git log` de los últimos minutos.
2. **Nunca sobre el checkout de `main`:** mientras la app está levantada, nadie puede editar el `src` del front. Armá copias del `HEAD` de hoy fuera del repo:
   - `git clone --local <back> C:/e2e-KAN-<n>/back` y `git clone --local <front> C:/e2e-KAN-<n>/front`, las dos en detached HEAD, sin ramas ni worktrees;
   - en la copia del front, `npm ci`.
3. **Levantá el entorno aislado del recorrido** desde la copia del front, con `createEnvironment()` de `scripts/recorrido-usuario-entorno.mjs`. Trae una base propia que se borra al terminar, los correos a archivos (con `pickupCode` se leen los códigos) y la app en `https://localtest.me:5174/`.
   - En `scripts/recorrido-usuario.mjs` está cómo entra una persona y cómo se arma una organización.
   - El build del back va por la fila pesada: `node scripts/arneses/carril.mjs fila --dir <copia del back> "<comando>"`, desde el back de `main`.
4. **Hacé en el navegador los pasos de «Cómo reproducirlo»,** tal cual los haría una persona, hasta ver la falla:
   - Claude usa Claude en Chrome en una pestaña nueva, o Playwright si la extensión no está conectada; Antigravity usa su navegador.
   - Solo con personas de prueba que creás en esa base, con correos `@acme.example`. Nunca el correo, el teléfono ni las cuentas reales del usuario.
   - Sin proveedores reales: WhatsApp y la IA van con sus falsos, que el entorno aislado ya usa. Si el problema necesita a Meta o a la IA de verdad, no va en vivo.
5. **Guardá la evidencia del «antes» en una carpeta persistente (fuera de `C:/e2e-KAN-<n>/`, nunca commiteada al repo):**
   - Antigravity guarda en `.local/antigravity/evidencia-kan-<n>/antes/` y Claude en `.local/evidencia-kan-<n>/antes/`: una captura numerada por paso (`01-…png`, `02-…png`), la captura del momento de la falla y el video `.webm` de la corrida cuando se grabe.
   - Mostrale las capturas/video al usuario en el chat (con rutas clickeables).
   - Si se puede, subí la captura de la falla al ticket como adjunto y nombrá la carpeta de evidencia en el comentario de Jira.
6. **Apagá y borrá las copias pesadas (conservando la evidencia):**
   - `aspire stop --apphost <la copia del back>/src/ArquitecturaBaseMultitenant.AppHost/ArquitecturaBaseMultitenant.AppHost.csproj`;
   - cerrá el navegador de la prueba;
   - borrá `C:/e2e-KAN-<n>/` entera, porque las copias ocupan unos 6 GB (la evidencia ya quedó a salvo en `.local/…/evidencia-kan-<n>/`).

   Nunca dejes un AppHost levantado.

Si el problema no se ve en una pantalla (concurrencia, escala, despliegue, configuración o un proveedor real), mostralo con el test que lo reproduce: en rojo, con su salida guardada en `.local/…/evidencia-kan-<n>/antes/test-rojo.txt` (o `.log`). Decí que esa es la forma en que se ve.

## 4. Explicarlo y recomendar

Mostrale al usuario en el chat, en lenguaje llano, sin jerga y con un ejemplo de personas y pantallas:

- **Qué pasa:** dos o tres oraciones, como se lo contarías a alguien que no programa.
- **Cómo se ve:** el paso a paso para verlo, con lo esperado y lo que pasa de verdad, y lo que mostraste en vivo (las capturas o el video) o el test en rojo.
- **¿Es real?** Sí, en parte o no, con la prueba: el `archivo:línea` o el test en rojo.
- **¿Qué tan probable es?** Frecuente, posible, rara o casi imposible, y por qué.
- **Con qué se cruza:** los tickets y las tareas que tocan lo mismo, y si conviene arreglarlos juntos.
- **Premisas:** las que toca y cómo las respeta el arreglo (paso 2.6).
- **Freno:** test de arquitectura, guardarraíl, arnés o ninguno, y por qué (paso 2.7).
- **Qué hacer,** con la opción recomendada primero: arreglar ahora, dejarlo para más adelante o descartarlo. Si es arreglar, el cambio en dos o tres líneas y el test que lo prueba.

Dejá lo mismo como comentario en el ticket, con el título «Análisis del <fecha>». Después frená y esperá la respuesta del usuario.

## 5. Lo que decida el usuario

- **Descartar:**
  - comentá el motivo; si la revisión se equivocó, decilo así: «La revisión se equivocó: …»;
  - sumá la etiqueta `descartado`;
  - movelo a «Done».
- **Más adelante:** comentá el motivo, bajale la prioridad si corresponde y devolvelo a «To Do».
- **Arreglar (flujo ticket por ticket + Claude Ship, pedido del usuario del 2026-11-28):**
  1. **Un ticket por vez (sin tandas en paralelo sobre «To Do»):** se toma y se resuelve únicamente este ticket (salvo si el plan de una etapa explícitamente agrupa otros bajo la misma tarea y el usuario pide correrlo por el conductor de etapas).
  2. **Lo que espera el plan:** si el plan de la tarea espera algo antes de arrancar, confirmá que ya se cumplió o que el usuario dijo que arranques igual.
  3. **Programalo** con `AGENTS.md` y la tarea del plan, si hay una:
     - **chequeo obligatorio de reutilización y ubicación (antes de escribir código):** buscá con `rg` si ya existe un helper, value object, validador, reader/builder o componente compartido en `Domain/ValueObjects/`, `Domain/Common/`, `Application/Common/`, `Infrastructure/` o `src/shared/`. No dupliques lógica en métodos `private` si corresponde a una pieza compartida (ni invoques helpers estáticos de otro `*Service`), ni metas lógica de negocio o armado ad-hoc de errores en controllers, `Api/Contracts`, infraestructura o componentes/hooks de UI;
     - el test dirigido en rojo, el código y el test en verde;
     - el freno que se decidió en el paso 2.7, con su línea en la ficha;
     - el build de la solución; en el front, `npx tsc -b` y el lint de lo que tocaste;
     - sin suites enteras: corren en el PR / revisión.
  4. **Guardá y mostrá la evidencia del «después» (obligatorio en cada ticket):**
     - Si se puede ver en la app, repetí la misma prueba en vivo sobre una copia nueva con el arreglo, guardá capturas numeradas + video `.webm` en `.local/antigravity/evidencia-kan-<n>/despues/` (o `.local/evidencia-kan-<n>/despues/` en Claude), mostráselo al usuario en el chat, y apagá y borrá `C:/e2e-KAN-<n>/` igual que en el paso 3.
     - Si no se ve en la app (o la prueba en vivo está bloqueada por otro AppHost/puertos, explicando el motivo), guardá la salida del test dirigido en verde y del build/lint en `.local/…/evidencia-kan-<n>/despues/` (junto con el `antes/test-rojo.txt` del paso 3).
     - La evidencia **nunca se commitea al repo** (vive en `.local/`, ignorada por git), pero su ruta exacta y un resumen de lo comprobado quedan en el comentario de Jira y en el mensaje al usuario.
  5. **No commitees directo a `main` ni abras el siguiente ticket:** dejá los cambios verificados en el working tree (o, si el usuario pidió explícitamente commit en `main`, solo con `git commit -m "<tipo>(<área>): <qué hace>" -m "Jira: KAN-<n>" -- <tus rutas>`), comentá en Jira qué cambió, qué tests pasaron y la evidencia guardada (antes/después), y **avisale al usuario** con:
     - la **lista exacta de archivos tocados** por este ticket;
     - una línea indicando qué pieza existente se reutilizó o centralizó (o el motivo si quedó local en la feature/servicio);
     - el enlace a la **carpeta de evidencia** (`.local/…/evidencia-kan-<n>/`, antes y después) y las capturas/video en el chat;
     - aviso explícito si en ese momento hay cambios sin commitear de otra sesión en el mismo repo (para que no se mezclen al armar la rama);
     - confirmación de que está listo para que el usuario le pida a **Claude Code** crear la rama, abrir el PR y revisarlo con **Claude Ship**.
  6. **No lo pasás a «Done»:** eso lo hace Claude tras revisar y aprobar el PR.

## Repaso rápido: /ticket repaso <filtro>

Sirve para limpiar el tablero de tickets que casi nunca pasan o que están mal analizados. No arregla nada.

1. **Traé los tickets del filtro con JQL,** por ejemplo `project = KAN AND priority = Low AND statusCategory != Done`, o los de un épico.
2. **Pasá cada uno por lo mínimo del paso 2:** si sigue en el código, si hay una barrera que lo frena y qué tan probable es.
3. **Devolvé una tabla** con una fila por ticket:
   - la clave y, en una línea, qué dice;
   - el veredicto: real, en parte, no es real o ya arreglado;
   - la probabilidad;
   - la recomendación (arreglar, más adelante o descartar) y su motivo.
4. **No cambies los tickets.** El usuario elige cuáles descartar, y recién ahí se comentan y se cierran con la etiqueta `descartado`.

## Revisión y entrega por PR (Claude Ship)

Cómo se arma la rama sin cambiar de rama, se prueba en una copia, se abre, se explica el CI, se mergea y se pone `main` al día está en [`/pr`](../pr/SKILL.md). El flujo estándar para tickets individuales tomados de «To Do» (decisión del usuario del 2026-11-28) es:
1. El agente que resuelve el ticket trabaja **únicamente ese ticket**, deja el código + test dirigido + build/lint en verde sin commitear en `main`, y avisa al usuario con la lista exacta de rutas tocadas.
2. Con el aviso del usuario, **Claude Code** crea la rama con solo esas rutas (cuidando que no haya otra sesión editando `main` en ese mismo directorio, o usando su propia copia/worktree), arma el PR con **Claude Ship**, analiza/revisa el PR con los cambios realizados y pasa el ticket a «In Review». Como parte obligatoria de esa revisión de PR, debe comprobar explícitamente:
   - que no se duplicó lógica ya existente en otro módulo/área ni se dejó en métodos `private`/locales lo que corresponde centralizar en `Domain/ValueObjects/`, `Domain/Common/`, `Application/Common/`, `Infrastructure/` o `src/shared/`;
   - que no hay acoplamiento entre servicios hermanos (`*Service` llamando helpers estáticos de otro `*Service`) ni lógica de negocio o validaciones filtradas a controllers, `Api/Contracts`, infraestructura o componentes/hooks de UI.
   - que el arreglo respeta las premisas que el análisis nombró y que el freno decidido existe y falla sin el arreglo.
3. **Revisión cruzada** (pedido del usuario del 2026-12-12): con el ticket en «In Review», lo revisa otro chat, nunca el que lo programó. Cuando se trabajan varios tickets a la vez, cada chat de ticket revisa el de otro. El revisor lee el ticket, el análisis y el diff, no la conclusión de quien programó, y deja sus hallazgos como comentario en Jira, con el título «Revisión cruzada (<chat o ticket que revisa>)».
4. Si la revisión del PR está bien (incluido el chequeo de reutilización y ubicación entre capas), se aprueba/mergea y el revisor lo pasa a «Done» con su comentario. Si encuentra un hallazgo o un parche duplicado/mal ubicado, comenta exactamente qué pieza reutilizar o dónde centralizarlo y devuelve el ticket a «In Progress».

**Las columnas mandan:** «To Do» hasta que un chat lo toma; «In Progress» mientras se analiza y se programa; «In Review» con el PR abierto y la revisión cruzada en curso; «Done» solo con el PR aprobado y mergeado, o descartado con su etiqueta. Ningún chat saltea una columna ni mueve un ticket que tiene otro chat.

Las tareas de un plan de etapa con conductor se revisan juntas con `etapa.js` en modo `cerrar`.

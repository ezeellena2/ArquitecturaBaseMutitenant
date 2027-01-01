---
name: ticket
description: Analiza o programa un ticket individual de Jira KAN con el coordinador común. Incluye premisas, prueba de regresión, verificación, entrega para revisión y métricas. El repaso de varios tickets es de solo lectura.
---

# /ticket KAN-<n> · /ticket repaso <filtro>

Esta es la guía única para Codex, Claude, Antigravity y cualquier otro agente. Si otra copia difiere, manda este archivo versionado del back. Leé los [comandos y límites](../../../scripts/arneses/README.md#flujo-de-un-ticket). Trabajá desde el back aunque el ticket sea solo de front.

**Alcance.** Un ticket individual de To Do por chat. Si una etapa agrupa tickets, se usa su conductor solo a pedido del usuario. El bot de GitHub tiene [su propio flujo](../../../docs/guides/bot-de-desarrollo.md). Para un repaso o una consulta no reserves, edites ni muevas nada.

- **Jira** en `ezequielellena0003.atlassian.net`, proyecto `KAN`. Usá el conector disponible o `twg` en Antigravity. Confirmá autorización antes de publicar comentarios, evidencia o transiciones.
- **Cómo se escribe y se carga un ticket:** [estandar.md](estandar.md), en esta carpeta.
- **Al delimitar el cambio,** [consultá la documentación de la tarea](../../../docs/rules/documentacion.md#entregables-de-un-desarrollo) para incluir la página y sus pruebas en la reserva.
- **Reglas del código:** el `AGENTS.md` de los dos repos y las fichas de `docs/rules/`.
- **Si sos Antigravity,** además: `.local/antigravity/desarrollo.md`.

Empezá el chat con la clave y el título. Las acciones de abajo se ejecutan desde el back con `node scripts/arneses/coordinador/ticket.mjs`.

**Dónde se trabaja.** Se programa [en tu copia y tu rama](../../../AGENTS.md#forma-de-trabajo), como cualquier cambio. El coordinador se ejecuta siempre desde la carpeta principal del back, porque ahí están las reservas de todos los chats, y mira los cambios de las dos carpetas principales. Por eso, para `rojo`, `revisar`, `verificar` y `entregar`:

1. comprobá que `git status --porcelain -- <rutas>` no muestre nada: si otro chat tocó uno de esos archivos, frená y hablalo con su dueño;
2. con `main` al día y la aplicación apagada, copiá ahí solo los archivos que reservaste;
3. ejecutá el comando;
4. dejala como estaba enseguida: `git restore --worktree -- <rutas>`, y borrá los archivos que hayas agregado.

Es la única excepción a no tocar las carpetas principales. No commitees ahí.

## 1. Tomar el ticket

**Sesiones en paralelo.** Antes de repartir, consultá `node scripts/arneses/coordinador/ticket.mjs paralelos` o agregá las claves separadas por espacios. Los grupos son candidatos por archivos mencionados, carpetas y áreas de QA. Comprobá dependencias funcionales, pruebas, contratos, manual y otros desarrollos con los dueños. Un chat por ticket. Ejecutá `preparar` con las rutas exactas y esperá el éxito de `iniciar` antes de editar. Otra reserva compatible puede seguir activa. El coordinador prueba en copias temporales con los cambios reservados. Si otra sesión avanza en tareas independientes después de tu verificación, usá `entregar` sin repetirla. Si informa un cruce, revisá las rutas con su dueño. Nunca borres cambios ajenos ni liberes y vuelvas a reservar para saltar un bloqueo.

**Correcciones de una entrega local devuelta.** En la primera vuelta usá `preparar KAN-<n> --devolucion=1` e `iniciar KAN-<n> --devolucion=1` sin agregar rutas. Para otra vuelta usá su número. El coordinador recupera el alcance y comprueba que el contenido siga idéntico al revisado. Si hay diferencias, frená y coordiná con el dueño. Usá `ampliar` antes de editar rutas nuevas. Para reproducir un defecto, cambiá solo las pruebas de la devolución y ejecutá `rojo` sobre la implementación devuelta. Después corregí, revisá, verificá, entregá y liberá como en el paso 5. La entrega anterior no habilita el PR.

1. Leé el ticket y los comentarios. Actualizá el corte de Jira y los PR de ambos repos. Ejecutá `node scripts/arneses/coordinador/ticket.mjs preparar KAN-<n>` y confirmá el dueño. La consulta no toma el ticket.
2. Buscá cruces antes de reservar.
   - **En Jira:** los tickets que nombran los mismos archivos, con JQL `project = KAN AND text ~ "<Archivo>"`, los de su mismo épico y los que su comentario marca como «se cruza con…».
   - **Planes.** Revisá las referencias de la ficha y las etiquetas de tarea. Respetá dependencias, pruebas y rutas del plan.
   - **En `git log`:** si alguien ya tocó esos archivos después de la fecha del ticket.
3. Ejecutá `node scripts/arneses/coordinador/ticket.mjs iniciar KAN-<n> <rutas>` con las rutas exactas de código y pruebas. Resolvé los bloqueos antes de editar. Si el alcance crece usá `ampliar` antes de tocar los nuevos archivos. La reserva es local. Volvé a comprobar Jira antes de pasar de To Do a En curso y comentar quién lo analiza. Nunca tomes trabajo ajeno.

**Arreglo parcial ya integrado.** Si el coordinador detecta una mención, revisá el commit, el PR y el código actual. Solo si probaste qué parte sigue pendiente, indicá en `preparar` y en `iniciar`, inmediatamente después de la clave y antes de las rutas, `--retomar=back/0123456789 --motivo="Caso pendiente que se reprodujo"`. Usá el repo y los diez dígitos hexadecimales que muestra la mención. La reserva y la entrega conservan la justificación. La autorización vale solo para las referencias revisadas de ese ticket. Si aparece otra en cualquiera de los dos repos, frená y revisá el alcance. Siguen vigentes las reservas por ticket y ruta, las dependencias, los PR abiertos y todos los controles del cambio.

Cuando ambos repos mencionan el ticket, comprobá la última mención integrada de cada uno, incluido un hijo documental si corresponde. En ambos comandos usá un único argumento `--retomar=back/0123456789,front/abcdef0123` en ese orden, sin espacios, seguido de `--motivo="Qué parte del par revisaste y qué falta comprobar"`. La referencia del back solo cubre sus propios antecedentes y la del front los suyos. Una nueva mención en cualquier rama integrada exige revisar de nuevo. Si el par es rechazado, no liberes ni alteres el expediente para continuar. Al iniciar, el coordinador [preserva la entrega anterior](../../../scripts/arneses/README.md#retomar-un-par-ya-integrado) y exige una verificación nueva.

## 2. Analizar antes de modificar la implementación

No te fíes del ticket: el código cambia cada hora, y la revisión que generó estos tickets exageró la gravedad y se equivocó en varios. Comprobalo de nuevo:

1. **Seguí el recorrido real en el código de hoy** y anotá cada `archivo:línea`:
   - en el back: controller → servicio → regla o error → repositorio o puerto;
   - en el front: pantalla → hook → llamada.
2. **Buscá la barrera que lo frena:** un validador, un permiso, RLS, una cuota, un lock, un tope o un test que ya lo cubre. Muchas veces existe.
3. Si hace falta una prueba para confirmar la conducta, agregala al proyecto de tests que corre en CI. En un error de lógica ejecutá `node scripts/arneses/coordinador/ticket.mjs rojo KAN-<n>` con solo las pruebas modificadas y comprobá que fallen por el motivo del ticket. Si la hiciste en este paso, aprovechá el resultado en el paso 5.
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
   - Usá `.local/evidencia-kan-<n>/antes/` para capturas numeradas, el momento del fallo y el video cuando se grabe. Conservá las evidencias anteriores en su ubicación original.
   - Mostrale las capturas/video al usuario en el chat (con rutas clickeables).
   - Si se puede, subí la captura de la falla al ticket como adjunto y nombrá la carpeta de evidencia en el comentario de Jira.
6. **Apagá y borrá las copias pesadas (conservando la evidencia):**
   - `aspire stop --apphost <la copia del back>/src/ArquitecturaBaseMultitenant.AppHost/ArquitecturaBaseMultitenant.AppHost.csproj`;
   - cerrá el navegador de la prueba;
   - borrá `C:/e2e-KAN-<n>/` entera, porque las copias ocupan unos 6 GB (la evidencia ya quedó a salvo en `.local/…/evidencia-kan-<n>/`).

   Nunca dejes un AppHost levantado.

Si el problema no se ve en pantalla, mostrá el resultado de la prueba dirigida. Guardá la salida local en `antes/` y evitá repetir una corrida válida.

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

Con autorización, publicá el análisis en Jira. Esperá la decisión del usuario si todavía no indicó qué hacer.

## 5. Lo que decida el usuario

- **Descartar:**
  - comentá el motivo; si la revisión se equivocó, decilo así: «La revisión se equivocó: …»;
  - sumá la etiqueta `descartado`;
  - movelo a «Done».
- **Más adelante:** comentá el motivo, bajale la prioridad si corresponde y devolvelo a «To Do».
- **Arreglar.** Respetá los prerrequisitos del plan y reutilizá las piezas del paso 2.5.
  1. Para lógica escribí la prueba permanente antes de implementar. En un error obtené el `rojo` del paso 2.3. Conservá el mismo caso al corregir y sumá el freno transversal si corresponde. No dejes el caso solo en una copia, en el piloto de Excel o en `.local/`.
  2. Ejecutá `node scripts/arneses/coordinador/ticket.mjs revisar KAN-<n>` y revisá las reglas y riesgos del diff. Después ejecutá `node scripts/arneses/coordinador/ticket.mjs verificar KAN-<n>`. Cuenta como las pruebas, build y lint que efectivamente ejecutó. Las suites completas corren de noche en CI. Si cambia el código, verificá de nuevo lo afectado.
  3. Si se ve en pantalla, repetí la reproducción del paso 3 sobre una copia que incluya el cambio. Guardá el después junto al antes en `despues/`. Mostrá al usuario las pruebas y sus límites. La evidencia queda fuera del repo. Con autorización dejá en Jira un resumen y las rutas.
  4. Corré `node scripts/arneses/coordinador/ticket.mjs entregar KAN-<n>`. Si entró código ajeno después de las pruebas, revisá el cambio con coordinación. Para revisar solo el corte original usá `entregar KAN-<n> --base-verificada` y comunicá los commits probados. El PR sigue sujeto a `validar-pr` y CI. Si falla la entrega, el trabajo sigue pendiente. Commiteá en tu rama exactamente lo que entregaste, un commit por repo, y dejá la carpeta principal como estaba. Pasá al usuario la evidencia, la pieza reutilizada o el motivo de una decisión local y cualquier cambio ajeno.

Al terminar o desistir, registrá el consumo disponible y ejecutá `node scripts/arneses/coordinador/ticket.mjs liberar KAN-<n>`. Liberar no equivale a entregar. No liberes reservas ajenas.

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

## Ficha web ya publicada

Solo si el CI del PR abierto falla por superar las 60 líneas de una ficha de reglas web, acordá el incremento con PR y conservá el fallo real. Mantené la entrega original con su rojo y su verde. No uses una devolución local para este ajuste.

1. Antes de editar, ejecutá `ticket.mjs reservar-ficha KAN-<n> <número-PR> <SHA-publicado> front/docs/rules/<ficha>.md`. Usá SHA completos. Requiere GitHub CLI con lectura del PR, la base verificada y la ficha libre.
2. En tu copia, sobre esa punta, quitá únicamente el excedente de líneas vacías junto a títulos hasta quedar en 60. Conservá párrafos, ejemplos, contenido y finales de línea. Si hay bloques de código o HTML, o cambia otra cosa, frená y coordiná la verificación ordinaria.
3. Prepará un único commit hijo. Traelo al repo principal con `git fetch <tu copia> <rama>` y ejecutá `ticket.mjs validar-ficha KAN-<n> <SHA-hijo>`. El control revalida el padre con `validar-pr` y ejecuta en el árbol del hijo el caso de fichas que falló. El hijo no reemplaza la entrega.
4. Pasá el resultado a revisión. PR comprueba que la punta siga siendo el padre y publica solo ese hijo y árbol, por avance directo sin forzar. Si cambió la base o la punta, frená. Al concluir o abandonar, ejecutá `ticket.mjs liberar KAN-<n>`.

## Título de una ficha del servidor

Si Mintlify expone la clave del ticket en un título en negrita de una ficha funcional ya entregada, acordá el ajuste con PR. Conservá el plan interno, la entrega y sus comprobaciones. Solo se puede retirar el prefijo de ese ticket, por ejemplo pasar de `**KAN-90001 · Escribiendo.**` a `**Escribiendo.**`.

1. Reservá con `ticket.mjs reservar-titulo KAN-<n> <número-PR> <SHA-publicado> back/docs/features/<ficha>.md`. Requiere el padre original comprobado por `validar-pr`, la misma base y punta publicadas y la ficha libre.
2. En tu copia prepará un único hijo directo. Traelo al principal con `git fetch <tu copia> <rama>` y usá `ticket.mjs validar-titulo KAN-<n> <SHA-hijo>`. El control compara la fuente y la conversión de Mintlify, verifica las reglas del incremento y rechaza cualquier otro cambio. Una reserva de blancos web no sirve para este caso.
3. Pasá padre, hijo y árbol a revisión. PR publica solo ese hijo sobre la punta comprobada, sin forzar. Al terminar o abandonar, usá `ticket.mjs liberar KAN-<n>`. Si hay otros cambios, frená y coordiná otra verificación.

## Aclaración del manual publicado

Si la revisión del PR abierto pide aclarar un requisito tanto en un ejemplo de **Paso a paso** como en el primer párrafo de **Para probar**, conservá la entrega validada y sus pruebas. Acordá con quien integra la ruta, las dos líneas completas y la huella del resultado antes de editar. Fuera de ese alcance corresponde el circuito ordinario.

1. En memoria, leé la fuente con `git show <padre>:docs/manual/<área>/<página>.mdx`. Sustituí los dos párrafos de una sola línea conservando sangría y salto final. Calculá el SHA-256 en hexadecimal minúsculo de **todo** el MDX esperado, en UTF-8 con LF. Contrastá la huella con quien integra.
2. Ejecutá `ticket.mjs reservar-manual KAN-<n> <pr> <SHA-publicado> back/docs/manual/<área>/<página>.mdx <línea-ejemplo> <línea-prueba> <sha256>`. Los números de línea empiezan en uno. Requiere la página entregada, libre, y la base y punta originales del PR abierto.
3. En tu copia prepará un único hijo directo con el texto acordado. Se permiten palabras en negrita dentro de las frases. Conservá títulos, enlaces, componentes, capturas y el resto del archivo. Traé el hijo al principal con `git fetch <tu copia> <rama>` y ejecutá `ticket.mjs validar-manual KAN-<n> <SHA-hijo>`. Revalida el padre, la reserva y el expediente, compara la conversión de Mintlify y controla las reglas y el conjunto con Manual y QA.
4. Pasá padre, hijo, árbol y huella al mismo dictamen. Tras el visto bueno, PR publica solo ese hijo por avance directo. Al terminar o abandonar, liberá la reserva con `ticket.mjs liberar KAN-<n>`. No reemplaces el comprobante original.

## Revisión y entrega por PR

1. Abrí el PR desde tu copia con [la guía de PR](../pr/SKILL.md). Antes del push, `node scripts/arneses/coordinador/ticket.mjs validar-pr KAN-<n> <repo> <sha>` debe confirmar cada commit individual. Para que el coordinador lo encuentre, traelo antes al repo principal con `git fetch <tu copia> <rama>`, que no cambia la carpeta. Si cambió el contenido, renová la verificación antes de publicar.
2. Pasá el ticket a En revisión solo con los PR necesarios abiertos. Comprobá
   - que no se duplicó lógica ya existente en otro módulo/área ni se dejó en métodos `private`/locales lo que corresponde centralizar en `Domain/ValueObjects/`, `Domain/Common/`, `Application/Common/`, `Infrastructure/` o `src/shared/`;
   - que no hay acoplamiento entre servicios hermanos (`*Service` llamando helpers estáticos de otro `*Service`) ni lógica de negocio o validaciones filtradas a controllers, `Api/Contracts`, infraestructura o componentes/hooks de UI.
   - que el arreglo respeta las premisas que el análisis nombró y que el freno decidido existe y falla sin el arreglo.
3. La revisión cruzada la hace otro chat con el ticket, análisis y diff, sin la conclusión del autor. Con autorización, dejá los hallazgos en Jira. Registrá una vuelta con `revision KAN-<n> <vuelta> <hallazgos>`, incluido cero si aprobó. Si hay correcciones, volvé a En curso y verificá el cambio antes de actualizar el PR.
4. El usuario aprueba la integración. Solo con revisión aprobada, CI verde y todos los PR del ticket integrados, registrá el cierre en Jira según la guía de PR.

Las etapas se revisan juntas con `etapa.js` en modo `cerrar`. Los descartes siguen el paso 5.

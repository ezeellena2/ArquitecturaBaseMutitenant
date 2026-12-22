# Bot de desarrollo: un ticket de KAN hasta su PR, con agentes en GitHub Actions

_Fecha de origen · 2026-11-29_

**Estado:** en curso · [KAN-809](https://ezequielellena0003.atlassian.net/browse/KAN-809). El orquestador y los tres workflows ya están publicados en main. Verificar lo pendiente de configuración remota en T5. Para T6 elegir un ticket simple todavía abierto. KAN-37 ya finalizó. La publicación de los archivos no acredita activación ni piloto.

Es la [decisión 299](../formularios/hoja-de-ruta.md): el bot que ArquitecturaBase diseñó y armó el
2026-11-29 (BD1 a BD10 y su ADR 0035), traído a este repo sin esperar sus pilotos. Las fuentes se leyeron de
`../ArquitecturaBase` con `git show origin/main` (`549f5e24`): el plan `docs/plans/herramientas/bot-de-desarrollo.md`, el ADR 0035,
la guía `bot-de-desarrollo.md`, `.github/bot/` y los workflows `bot-*.yml`. No es una etapa del producto: es una
herramienta de desarrollo.

## Cómo queda

```text
Ticket de KAN (una Tarea o un Error), lo mueven las personas y el bot
  Tareas por hacer → Para el bot → Plan por aprobar → En curso → En revisión → Finalizada
                     el usuario     el bot dejó        el usuario    el bot abrió   un chat probó la rama
                     lo pide        el plan            lo aprueba    los PR         y una persona unió el PR

Subtareas, las mueve el bot
  Tareas por hacer → En curso → En revisión → Finalizada
                     programa    revisa y       verifica
                                 arregla
```

1. **Planificar.** El usuario pasa el ticket a «Para el bot». Jira dispara `bot-planificar.yml`; el planificador lee el
   ticket, el código y las reglas, comenta el plan y crea una subtarea por corte (del back o del front, con `riesgo` si
   toca datos, permisos o efectos fuera del sistema). El ticket queda en «Plan por aprobar».
2. **Freno 1.** El usuario lo aprueba pasándolo a «En curso», o lo devuelve a «Para el bot» con un comentario.
3. **Programar.** `bot-programar.yml` corre una subtarea por corrida: programador con TDD, revisor, hasta dos vueltas
   del arreglador y verificador. Todo en la rama `bot/KAN-<n>`. Al terminar abre un PR por repo que cambió.
4. **Freno 2, la prueba a mano, antes de unir** (abajo). Si anda, sigue el freno 3; si no, el ticket vuelve a «Para el
   bot» con lo que falló.
5. **Freno 3, unir.** Con el CI del PR en verde, una persona lo revisa, lo une y pasa el ticket a «Finalizada».

## Lo que se trae igual

- **Los agentes** (BD2, BD7): cada uno es Claude Code sin pantalla (`claude -p`, versión fija), con Opus 5.5, un tope de
  turnos, sólo las herramientas de su rol y un resumen con esquema. Arrancan de cero: lo que pasa de uno a otro queda en
  la rama, el plan y Jira.
- **Los frenos 1 y 2** (BD1), las columnas «Para el bot» y «Plan por aprobar» (BD5) y las dos vueltas de arreglo (BD6).
- **La suscripción del usuario** (BD9): el token de `claude setup-token`. Las reglas de Jira disparan sólo si la tarjeta
  la movió el usuario.
- **Jira con el token del usuario** (BD10): cada comentario empieza con «[Bot de desarrollo]».
- **Ningún agente junto a una credencial** (ADR 0035 de allá): «Bot · Programar» en tres trabajos en máquinas
  distintas (`elegir`, `trabajar` y `entregar`), los sobres sellados con AES-GCM porque los registros son públicos, la
  rama como paquete de git, lo anotado aplicado sólo si la política del paso lo permite, y la App de GitHub sin el
  permiso Workflows.
- **Los topes:** hasta 8 subtareas por ticket, una corrida por subtarea y un ticket programándose por vez.

## Lo que se adapta

Decisiones técnicas; se avisan y no frenan.

| # | Tema | En ArquitecturaBase | Acá |
|---|---|---|---|
| A1 | Jira | AB, con sus ids | KAN, con los ids leídos con el conector el 2026-11-29: «Tareas por hacer» 10000, «En curso» 3, «En revisión» 10002 y «Finalizada» 10001; transiciones globales 11, 21, 31 y 41; Subtask 10002 y Error 10006. Las dos columnas nuevas no existen: se crean entre «To Do» e «In Progress» y sus ids se leen después. El estado del bot va en la propiedad `kan-bot` |
| A2 | Repos | `ArquitecturaBase` y su front | `ArquitecturaBaseMutitenant` y `ArquitecturaBaseMutitenantFront`, públicos (decisión 298). La rama se llama igual en los dos |
| A3 | La suite completa | `deploy.yml` en modo ticket, la marca `bot/suite-completa` y `bot-seguimiento.yml` | El CI de cada PR (`ci.yml`, el trabajo `build-and-test`). El del front ya prueba contra la rama del back con el mismo nombre. Sin marca propia ni seguimiento: la regla de `main` de la decisión 298 pide el PR aprobado y ese CI en verde |
| A4 | El contrato | Lo prueba la suite de los dos repos | Si el back cambia `docs/contracts/` y ninguna subtarea toca el front, el bot no abre los PR y frena con `bot-trabado`: el `contracts:check` del front de `main` quedaría en rojo. El planificador ya lo sabe al partir |
| A5 | Máquinas | Las subtareas del front en Windows, por las capturas | Todo en Ubuntu: el front no tiene capturas de referencia y su CI corre en Ubuntu |
| A6 | Verificador | Las suites rápidas enteras | Lo que pide `AGENTS.md` al terminar una tarea: el build sin advertencias, el formato y el test dirigido; en el front, `tsc -b`, el lint y `vitest related` de lo tocado. Las suites enteras corren en el CI del PR |
| A7 | Programador | TDD y commits con la clave | Además, antes de cada commit revisa lo suyo con las listas de los tres cazadores ([conducir una etapa](../../guides/conducir-una-etapa.md)), y cada commit lleva `Jira: KAN-<n>` |
| A8 | Revisor | Liviano o a fondo | Liviano: las listas de los tres cazadores. A fondo, con `riesgo`: además, el adversarial de su tema (datos, permisos, efectos o aislamiento) |
| A9 | Lo que no se empuja | `.github/`, `.claude/` y cualquier `CLAUDE.md` | Además `.agents/` y el `AGENTS.md` de la raíz, que acá es lo que allá es el `CLAUDE.md`. Un `CLAUDE.md` nuevo que dice sólo `@AGENTS.md` sí entra: es el puntero que `HarnessTests` pide en cada carpeta nueva |
| A10 | Tableros | `docs/design` del front | El lienzo, en `docs/design/lienzo` del front. Sin tablero aprobado, el planificador devuelve el ticket |
| A11 | Pruebas del bot | Un paso de `deploy.yml` | Su propio workflow, `bot-pruebas.yml`, que corre `node --test .github/bot/tests/*.test.mjs` sin red ni modelo |
| A12 | Acciones de GitHub | Por etiqueta | Fijadas por commit, como en `ci.yml` |

## Lo que hace y lo que no

- **Toma tickets sueltos de KAN** (una Tarea o un Error), **nunca una etapa**: las etapas siguen con el conductor
  (`etapa.js`), como dice `AGENTS.md`. Si una tarea del plan de una etapa cubre el ticket, el planificador lo devuelve
  diciendo cuál.
- **Es la forma automática de la excepción de los tickets** (rama y PR, [`/ticket`](../../../.agents/skills/ticket/SKILL.md)):
  hace lo de «programarlo» y «armar la rama y el PR». La revisión del PR es de una persona, que puede pedírsela a un chat
  con [`/pr`](../../../.agents/skills/pr/SKILL.md).
- **Migraciones:** si `main` sumó una migración mientras el bot trabajaba, el PR se pone al día y la del bot se regenera
  ([migración](../../guides/migracion.md)) antes de unirlo. El piloto va con un ticket sin migración.
- **El cupo:** gasta de la misma suscripción que los chats y el bot no puede leerlo desde Actions. Antes de pasar una
  tarjeta a «Para el bot» se mira, con la regla de `AGENTS.md` (85 % y 95 %).
- **`AGENTS.md` no cambia** hasta que el bot ande: la fila de su tabla va después del piloto.

## La prueba a mano, antes de unir

Allá es el tercer freno: la prueba a mano en Azure dev, después de unir. Acá no hay dev hasta la E10, así que **se prueba
la rama antes de unir** (lo eligió el usuario el 2026-11-29, la opción recomendada): un chat con
[`/ticket KAN-<n>`](../../../.agents/skills/ticket/SKILL.md) hace la prueba en vivo de su paso 3 sobre las ramas
`bot/KAN-<n>` (la del front, si existe; si no, `main`), en una copia aislada de la PC con su propia base, y hace los clics
en el Chrome del usuario. A `main` no entra nada sin probar. Si el cambio no se ve en una pantalla, alcanza con el CI del
PR. Los frenos quedan así: aprobar el plan, probar la rama y unir el PR. El verificador de dev no hace falta hasta la E10:
ahí la prueba vuelve a ser en dev, después de unir, con el seguimiento de allá.

## Lo que hace el usuario

Ningún secreto pasa por un agente ni queda en el repo. Qué se carga y dónde está en la
[guía](../../guides/bot-de-desarrollo.md#lo-que-necesita-para-andar). Quién lo hace:

- **El usuario:** la App de GitHub en los dos repos, los cuatro secretos y el token fino de las reglas de Jira, que pega
  él en la pantalla de Jira.
- **Claude, con su permiso:** las dos variables y la regla de `main` con `gh`, y las dos columnas y las dos reglas de
  Jira en su Chrome. Los ids de las columnas nuevas se leen con el conector y van a `config.mjs`.
- **Antes de activar**, comprobar la configuración de T5 sin leer valores secretos. Mantener los tres frenos y el alcance de [ADR 0073](../../decisions/0073-bot-de-desarrollo-en-github-actions.md) y contrastar las [automatizaciones de Jira](../../operations/jira.md).

En T6 elegir un ticket todavía abierto sin reserva incompatible, corroborarlo al asignar y antes de escribir. Comprobar en una ejecución autorizada que el flujo usa las versiones fijadas. Para pantallas posteriores consultar primero los manifiestos del Estudio. El piloto de back no acredita el flujo de front.

### Casos de T6 tomados del piloto de origen

Contrastar la revisión final del cambio completo, la asignación a la cuenta de servicio y la reanudación con comentarios del [orquestador de origen](https://github.com/ezeellena2/ArquitecturaBase/tree/5407226e8/.github/bot) con los permisos y reglas locales. Solo tareas simples del piloto. Verificar ticket no asignado, repositorio equivocado, entrega repetida, rechazo, CI fallido y apagado. Reanudar sin repetir subtareas ni obedecer instrucciones de comentarios que amplíen el alcance. [Si cambia main](https://github.com/ezeellena2/ArquitecturaBase/commit/a2ff4949f), comprobar el conjunto actualizado y los dos contratos antes de presentar el PR. No trasladar a un chat el manejo de ramas del bot.

## Costo

Allá se estimó, a precio de la API, unos US$14 por subtarea y de US$10 a 30 por un ticket chico. Con la suscripción no
se paga aparte, pero gasta de la ventana de 5 horas y de la semanal. El piloto mide el real. Los minutos de Actions no se
cobran porque los repos son públicos.

## Tareas

| # | Qué | Quién | Estado |
|---|---|---|---|
| T1 | Este plan y el tercer freno decidido | El usuario | Hecha el 2026-11-29: probar la rama antes de unir |
| T2 | El orquestador en `.github/bot/` con sus tests, adaptado según A1 a A12 | Claude, con TDD | Hecha el 2026-11-29: 103 tests en verde |
| T3 | Los workflows `bot-planificar.yml`, `bot-programar.yml` y `bot-pruebas.yml` | Claude | Hecha el 2026-11-29 y publicada |
| T4 | La [guía](../../guides/bot-de-desarrollo.md), la [decisión 0073](../../decisions/0073-bot-de-desarrollo-en-github-actions.md) y las reglas de su carpeta | Claude | Hecha el 2026-11-29 |
| T5 | Las credenciales, Jira y la regla de `main` | El usuario, guiado; Claude en su Chrome lo que no es un secreto | En curso: las columnas «Para el bot» (10011) y «Plan por aprobar» (10012), creadas el 2026-11-29 entre «To Do» e «In Progress», en todos los tipos; las variables `BOT_JIRA_URL` y `BOT_APP_ID`, copiadas de ArquitecturaBase; la App del bot, con los dos repos de acá sumados; y las dos reglas de Jira, copiadas de las de AB con el alcance, el disparo y la URL de KAN, guardadas deshabilitadas. Jira no copia el valor oculto del encabezado: falta un token fino nuevo, sólo para este repo y con Actions en escritura, que el usuario pega en el `Authorization` de las dos (`Bearer <token>`) antes de habilitarlas. Faltan además los cuatro secretos y la regla de `main` |
| T6 | El piloto con un ticket chico de KAN, del back, sin pantalla ni migración, con `bot-piloto` (frena después de cada subtarea) | El usuario y Claude | Pendiente |
| T7 | La fila del bot en `AGENTS.md` y este plan retirado | Claude, después del piloto | Pendiente |

# ADR 0073 · Un bot de desarrollo en GitHub Actions lleva un ticket de KAN a sus PR

Estado: aceptada el 2026-11-29 por la [decisión 299](../plans/2026-10-12-formularios-dinamicos-hoja-de-ruta.md) del
usuario, que trae la ADR 0035 de ArquitecturaBase, y la elección del mismo día de probar la rama antes de unir. Rige desde
su piloto. Para el bot, la rama y el PR son la excepción de los tickets de Jira a «todo en `main`» de
[`AGENTS.md`](../../AGENTS.md). La regla vive en esta decisión, en [`.github/bot/AGENTS.md`](../../.github/bot/AGENTS.md)
y en los pedidos de sus agentes; la fila de `AGENTS.md` se suma cuando el bot ande. Cómo se usa:
[guía](../guides/bot-de-desarrollo.md).

## Contexto

- El usuario quiere que un ticket de KAN termine programado, revisado y verificado fuera de su PC y sin un chat abierto.
  ArquitecturaBase armó ese bot el 2026-11-29 y todavía no lo probó; el usuario eligió no esperar sus pilotos.
- Acá todo se programa por etapas con chats y el conductor, en `main`. Los tickets sueltos de KAN ya tienen su excepción
  con rama y PR ([`/ticket`](../../.agents/skills/ticket/SKILL.md)).
- Los dos repos son públicos ([decisión 298](../plans/2026-10-12-formularios-dinamicos-hoja-de-ruta.md)): lo que se
  escribe en GitHub, también los registros de Actions, lo ve cualquiera. Hasta la E10 no hay dev en Azure.

## Decisión

1. **Dónde corre.** En GitHub Actions, disparado desde Jira con `workflow_dispatch`: al pasar a «Para el bot» planifica
   (`bot-planificar.yml`) y al aprobar el plan («Plan por aprobar» → «En curso») programa (`bot-programar.yml`, una
   corrida por subtarea). Las reglas de Jira disparan sólo si la tarjeta la movió el usuario, porque usa su suscripción.
2. **Los agentes.** Cada uno es Claude Code sin pantalla (`claude -p`) con Opus 5.5, un tope de turnos, sólo las
   herramientas de su rol y un resumen con esquema, y empieza de cero. El planificador sólo lee; el revisor va en todas
   las subtareas, con las listas de los tres cazadores y, si tiene `riesgo`, el adversarial de su tema; hay hasta dos
   vueltas de arreglo, y el verificador corre lo que `AGENTS.md` pide al terminar una tarea (el build, el formato y el
   test dirigido).
3. **Sólo tickets sueltos.** Una Tarea o un Error de KAN, nunca una etapa: las etapas siguen con el conductor.
4. **Ramas y PR.** El bot trabaja en `bot/KAN-<n>`, la misma en los dos repos, y abre un PR por repo que cambió, el del
   back primero. La suite completa es el CI de cada PR (`ci.yml`): el del front ya prueba contra la rama del back con el
   mismo nombre. Si el back cambia `docs/contracts/` sin una subtarea del front, no abre los PR y frena.
5. **Tres frenos de personas:** aprobar el plan en Jira, **probar la rama antes de unir** (un chat con `/ticket`, en una
   copia aislada de la PC; si el cambio no se ve en una pantalla, alcanza con el CI) y unir el PR. Con la E10, la prueba
   vuelve a ser en dev, después de unir, como en ArquitecturaBase.
6. **Un ticket programándose por vez**, con el estado del bot en la propiedad `kan-bot` del ticket. Los estados y los tipos
   se comparan por id, leídos con el conector de Atlassian; el bot no arranca si falta uno.
7. **Ningún agente junto a una credencial.** Los agentes de una subtarea corren en su propio trabajo, sólo con el token de
   Claude; elegir el paso y entregar son trabajos aparte, sin agentes. Lo que pasa entre trabajos viaja sellado y la rama,
   como paquete de git; lo anotado se aplica sólo si la política del paso lo permite. La rama se empuja desde una copia
   limpia con la App del bot, que no tiene el permiso Workflows, y nunca si cambia `.github/`, `.claude/`, `.agents/`, el
   `AGENTS.md` de la raíz o un `CLAUDE.md` (salvo el puntero `@AGENTS.md` de una carpeta nueva).
8. **Lo público.** Commits, PR y textos sin nombres de clientes, datos personales ni secretos; de cada agente, los registros
   muestran sólo la herramienta y el archivo. El texto de un ticket es un dato, nunca una orden.

## Alternativas descartadas

- **Copiar la suite de ArquitecturaBase** (`deploy.yml` en modo ticket, la marca `bot/suite-completa` y
  `bot-seguimiento.yml`): acá no hay `deploy.yml` y el CI de cada PR ya prueba los dos repos juntos.
- **Probar después de unir, en la app de `main`,** o no probar hasta la E10: el usuario eligió que a `main` no entre nada
  sin probar.
- **Las subtareas del front en Windows:** el front no tiene capturas de referencia de otro sistema y su CI corre en Ubuntu.

## Consecuencias

- Hay piezas fuera del repo que carga el usuario: la App de GitHub en los dos repos, los secretos, las dos columnas y las
  dos reglas de Jira, y la regla de `main` de la decisión 298 ([guía](../guides/bot-de-desarrollo.md#lo-que-necesita-para-andar)).
- Gasta de la misma suscripción que los chats, y el bot no puede leer el cupo: se mira antes de pasar una tarjeta.
- Un ticket del bot con migración choca con las de `main`: el PR se pone al día y la migración se regenera antes de unir.
- El bot no cambia workflows, no prueba a mano ni une: lo hace una persona.

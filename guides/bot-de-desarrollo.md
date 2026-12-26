---
title: "El bot de desarrollo"
icon: "bot"
description: "Pedirle un ticket, seguirlo e intervenir."
---

El bot lleva un ticket de KAN hasta sus PR con agentes de Claude que corren en GitHub Actions, fuera de cualquier PC.
Planifica, programa cada subtarea con TDD, la revisa, la arregla y la verifica. Las personas deciden en tres frenos:
aprobar el plan, probar la rama y unir el PR. Por qué es así: [ADR 0073](/decisions/0073-bot-de-desarrollo-en-github-actions).

## Pedirle algo

1. Elegí un ticket suelto de KAN, una Tarea o un Error, con el [estándar](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/ticket/estandar.md): qué
   pasa, cómo verlo, dónde está y cómo se comprueba. Una etapa no va al bot: va con el conductor. Si cambia una
   pantalla, su tablero tiene que estar aprobado en el lienzo: si no, el bot lo devuelve pidiéndolo.
2. Mirá el cupo de la semana: el bot gasta de tu misma suscripción, con la regla de `AGENTS.md` (85 % y 95 %).
3. Pasalo a «Para el bot». Para un piloto, sumale antes la etiqueta `bot-piloto`: el bot frena después de cada subtarea.

## Qué hace y dónde se ve

**Cómo va un ticket hasta sus PR:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Ticket en «Para el bot»"] -->|"Falta algo o es muy grande"| B["Vuelve a «Tareas por hacer»"]
  A -->|"El bot planifica"| C["«Plan por aprobar»"]
  C -->|"La persona: «En curso»"| D["Programa, revisa y verifica cada subtarea"]
  D -->|"Se traba"| E["Deja escrito por qué, para una persona"]
  D -->|"Termina"| F["Abre los PR: «En revisión»"]
  F -->|"La persona prueba y los une"| G["«Finalizada»"]
  F -->|"Algo falla"| A
```

| Paso | Qué pasa | Dónde se ve |
|---|---|---|
| Planificar | El planificador lee el ticket, el código y las reglas, comenta el plan y crea una subtarea por corte (`back` o `front`, y `riesgo` si toca datos, permisos, el aislamiento o efectos fuera del sistema). Deja el ticket en «Plan por aprobar» | El comentario en Jira; en Actions, «Bot · Planificar KAN-n» |
| **Freno 1** | Para aprobar el plan, pasá el ticket a «En curso». Para cambiarlo, comentá qué cambiar y devolvelo a «Para el bot» | Jira |
| Programar | Por cada subtarea, en orden: el programador, el revisor (a fondo si tiene `riesgo`), hasta dos vueltas del arreglador y el verificador. Al terminar se empuja la rama y aparecen los comentarios de cada agente | Mientras trabaja, en Actions, «Bot · Programar KAN-n», con una línea por herramienta; al terminar, en la subtarea |
| Cerrar | Abre un PR por repo que cambió, el del back primero. El CI de cada PR prueba [lo que toca el cambio](/architecture/backend-hosting#22-qué-corre-el-ci). Deja el ticket en «En revisión» | GitHub, Pull requests |
| **Freno 2** | La prueba a mano de la rama, antes de unir (abajo). Si el cambio no se ve en una pantalla, alcanza con el CI | Tu Chrome |
| **Freno 3** | Con el CI en verde y la prueba bien, revisá el PR (podés pedírselo a un chat con `/pr`), aprobalo y unilo, primero el del back. Después pasá el ticket a «Finalizada». Si algo falla, comentá qué y devolvelo a «Para el bot» | GitHub y Jira |

## Probar la rama (freno 2)

Pedile a un chat «/ticket KAN-n: probá en vivo la rama bot/KAN-n». Hace la prueba en vivo del paso 3 de
[`/ticket`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/ticket/SKILL.md) con una diferencia: las copias salen de las ramas del bot y no de
`main`.

1. `git clone --branch bot/KAN-n https://github.com/ezeellena2/ArquitecturaBaseMutitenant.git C:/e2e-KAN-n/back`.
2. Lo mismo con el front si tiene la rama; si no, su `main`, en `C:/e2e-KAN-n/front`.
3. El entorno aislado, los pasos de «Cómo verlo» en tu Chrome, la evidencia en `.local/evidencia-kan-n/` y el borrado de
   las copias, como dice `/ticket`.

## Cuando frena

El bot no adivina ni insiste: deja escrito por qué frenó, y Jira le avisa a quien sigue el ticket.

| Señal | Qué pasó | Qué hacer |
|---|---|---|
| El ticket vuelve a «Tareas por hacer» | Faltaba información o el tablero, hacían falta más de 8 subtareas, era una etapa o ya lo cubre una tarea de un plan | Completar lo que dice el comentario y pasarlo otra vez a «Para el bot» |
| `bot-trabado` en una subtarea | Agotó las dos vueltas, un agente no terminó, no se pudo preparar la rama o una prueba falla también en `main` (con su ticket de Error) | Arreglarlo en un chat, cambiar el plan o partir la subtarea. Después, sacar la etiqueta y, en Actions, abrir «Bot · Programar», elegir **Run workflow** y poner el ticket |
| `bot-pregunta` en una subtarea | El revisor encontró algo que choca con una decisión, o la subtarea cambió lo que gobierna al bot y a los agentes | Contestar en la subtarea o hacer ese cambio a mano, sacar la etiqueta y correr «Bot · Programar» como arriba |
| `bot-trabado` en el ticket, sin PR | El back cambió el contrato y ninguna subtarea del front lo regeneró | Comentar que falta la subtarea del front y devolverlo a «Para el bot» |
| «Piloto: frené después de…» | Tiene `bot-piloto` | Mirar lo que dejó y correr «Bot · Programar» para seguir |
| «El bot se cortó en…» | Falló algo de afuera (Claude, Jira, GitHub), se acabó el tiempo o no se pudo empujar la rama | Cuando esté resuelto, sacar la etiqueta y correr «Bot · Programar» desde Actions |
| «En cola: el bot termina primero…» | Se programa un ticket por vez | Nada: sigue solo |

## Lo que necesita para andar

Se arma una vez. Ningún secreto pasa por un agente ni queda en el repo.

| Dónde | Qué |
|---|---|
| Secretos del back (**Settings › Secrets and variables › Actions**) | `BOT_CLAUDE_TOKEN` (el token de `claude setup-token`, en una sola línea), `BOT_JIRA_EMAIL` y `BOT_JIRA_TOKEN` (tu cuenta de Atlassian y un token común) y `BOT_APP_PRIVATE_KEY` |
| Variables del back | `BOT_JIRA_URL` (la dirección del sitio, `https://<sitio>.atlassian.net`) y `BOT_APP_ID` |
| La App de GitHub del bot | La de ArquitecturaBase, instalada también en los dos repos de acá, con Contents, Pull requests y Actions en escritura y Metadata en lectura, sin Workflows. Es la única identidad con la que el bot escribe en GitHub |
| Jira, el tablero de KAN | Las columnas «Para el bot» y «Plan por aprobar», entre «Tareas por hacer» y «En curso». El bot nombra los estados como `STATUS` de `.github/bot/config.mjs` y los busca por su id en `STATUS_IDS`, que no depende del idioma de la cuenta: sin esos ids, el bot no arranca |
| Jira, la automatización de KAN | Dos reglas que sólo corren si la tarjeta la movió el usuario: «Bot · Planificar» (al pasar a «Para el bot») y «Bot · Programar» (de «Plan por aprobar» a «En curso»). Las dos usan «Enviar una solicitud web» (POST) a `https://api.github.com/repos/ezeellena2/ArquitecturaBaseMutitenant/actions/workflows/<workflow>/dispatches` con el cuerpo `{"ref":"main","inputs":{"ticket":"{{issue.key}}"}}`, los encabezados `Accept: application/vnd.github+json`, `X-GitHub-Api-Version: 2022-11-28`, `Content-Type: application/json`, `User-Agent: kan-bot-jira` y `Authorization: Bearer <token>`, marcado «Oculto». El token es uno fino tuyo, sólo para este repo y sólo con Actions en escritura |
| GitHub, `main` de cada repo | La protección de la rama ([ADR 0073](/decisions/0073-bot-de-desarrollo-en-github-actions)): se entra por PR, con la aprobación de una persona y `build-and-test` en verde; tu push directo es la excepción y la App del bot no está en ella. **Falta ponerla:** al 26/12/2026 ninguno de los dos repos la tiene |

## Al cambiar el orquestador

El orquestador vive en `.github/bot/` y lo corren los workflows `bot-*.yml`; los pedidos de cada agente, en
`.github/bot/prompts/`.

- Ningún agente con Bash comparte trabajo de GitHub con una credencial: los de una subtarea corren en `trabajar`, sólo con
  el token de Claude y contra un Jira que anota (`lib/journal.mjs`). Lo que pasa entre trabajos viaja sellado
  (`lib/handoff.mjs`) y la rama, como paquete de git. Lo controla `.github/bot/tests/workflows.test.mjs`.
- Lo anotado se aplica sólo si la política del paso lo permite (`planPolicy`, `subtaskPolicy`): una política más amplia
  es una decisión, no un arreglo.
- Nunca empuja a `main` ni lo que cambie `PROTECTED_PATHS` (`guardedFiles`, sin renombres ni distinguir mayúsculas).
- Todo lo que sale a GitHub o a Jira pasa por `redact`, y de cada agente los registros muestran sólo la herramienta y el
  archivo (`progressLine`).
- Los estados y los tipos de Jira van por id en `config.mjs`, leídos con el conector de Atlassian: nunca se suponen.
- TDD sin red ni modelo: `node --test .github/bot/tests/*.test.mjs`, que corre también en «Bot · Pruebas». El camino real
  se prueba en el piloto.

## Límites

- Un ticket programándose por vez, con hasta 8 subtareas y dos vueltas de arreglo por subtarea.
- Un ticket frenado lo retoma una persona: una corrida que disparó el mismo bot no lo hace.
- El bot no le une `main` a su rama, porque no puede empujar cambios de workflows: si `main` cambió, el PR se pone al día
  antes de unirlo, y si `main` sumó una migración, la del bot se regenera ([migración](/guides/migracion)).
- El bot no prueba a mano, no une y no cambia `.github/`, `.claude/`, `.agents/`, el `AGENTS.md` de la raíz ni un
  `CLAUDE.md` (salvo el puntero de una carpeta nueva): eso lo decide una persona.
- Un agente engañado podría llevarse el token de Claude y usar tu suscripción hasta que lo revoques: se genera otro con
  `claude setup-token` y se cambia el secreto.

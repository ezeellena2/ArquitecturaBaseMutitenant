---
title: "Cómo quedó configurado Jira"
---

Las tareas, los bugs y las decisiones pendientes se siguen en Jira desde el 27/11/2026. Es una foto relevada el 14/12/2026 en solo lectura. Cómo se trabaja cada ticket lo manda la [guía de tickets](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/ticket/SKILL.md), y su formato, el estándar de la misma carpeta. Esta página no tiene tokens ni claves: dice cuáles existen y dónde viven.

## El proyecto

| Pieza | Valor |
|---|---|
| Sitio | `ezequielellena0003.atlassian.net` |
| Proyecto | **KAN**, «Arquitectura Base Multitenant» (id 10000), administrado por el equipo |
| Tablero | «KAN board» (id 1), Kanban |
| Tickets | 857: 292 por hacer, 1 en curso, 9 en revisión y 555 finalizados. 31 de los cerrados se descartaron (etiqueta `descartado`) |

## Columnas, estados y transiciones

En la API los estados tienen nombre en español. Las transiciones son globales y se piden **por id**, porque `transitionName` espera el nombre de la transición y no el del estado: «Finalizada» falla.

| Columna | Estado en la API | Id del estado | Transición que lleva ahí |
|---|---|---|---|
| To Do | Tareas por hacer | 10000 | `11` «Por hacer» |
| Para el bot | Para el bot | 10011 | `2` |
| Plan por aprobar | Plan por aprobar | 10012 | `3` |
| In Progress | En curso | 3 | `21` «En curso» |
| In Review | En revisión | 10002 | `31` «In Review» |
| Done | Finalizada | 10001 | `41` «Listo» |

«Para el bot» y «Plan por aprobar» son del [bot de desarrollo](/guides/bot-de-desarrollo). Hoy están vacías.

## Épicos fijos

Cada ticket cuelga de uno de estos épicos, que son temas permanentes y nunca se cierran. No se crea un épico por bug, y uno nuevo solo con el visto bueno del dueño.

| Épico | Tema | Abiertos | Cerrados |
|---|---|---|---|
| KAN-1 | Seguridad, identidad y datos personales | 14 | 28 |
| KAN-2 | WhatsApp y Meta: canal, webhook, plantillas, conexión y difusiones | 20 | 32 |
| KAN-3 | Chat de atención: bandeja, asignación, operadores, bot e hilos | 5 | 12 |
| KAN-4 | Asistente de IA | 22 | 33 |
| KAN-5 | Escala y rendimiento: viajes a PostgreSQL, colas, trabajos de fondo y tablas que crecen | 20 | 81 |
| KAN-6 | Multitenancy y aislamiento | 4 | 14 |
| KAN-7 | Arquitectura y código: capas, módulos, duplicaciones, tests y arnés | 68 | 57 |
| KAN-8 | Despliegue y operación (E10) | 20 | 15 |
| KAN-9 | Front | 58 | 71 |
| KAN-10 | Documentación desactualizada | 8 | 11 |
| KAN-11 | Decisiones de producto pendientes | 20 | 5 |
| KAN-673 | Concurrencia, transacciones e idempotencia (desde el 12/12) | 17 | 5 |
| KAN-842 | Costo en producción: puerta obligatoria antes de cada despliegue de la E10 (desde el 13/12) | 12 | 0 |

Las features de cada etapa, de la E12 a la E25 (KAN-190 a KAN-203), no tienen épico y están cerradas. KAN-398 (Wolverine y Hangfire) y KAN-486 (saneamiento del backlog) también se cerraron.

## Tipos, prioridades y etiquetas

- **Tipos:** Tarea (449), Error (212), Subtarea (167), Épico (15) e Historia o Feature (14).
- **Prioridades:** High, Medium y Low son la escala del estándar. Hay además 4 Highest y 28 Lowest, de antes.
- **Etiquetas:**
  - el repo que se toca: `back` y `front`;
  - un cambio en el contrato de la API: `contrato`;
  - la etapa: `e10`, de `e12` a `e25` y `post-e25`;
  - un ticket descartado: `descartado`.

## Cómo es un ticket

El título es una frase llana que dice qué pasa. La descripción lleva siete secciones, en este orden:
1. Qué pasa.
2. Cómo reproducirlo, o **Cómo verlo** en una tarea: la preparación y cada paso con lo esperado y lo que pasa.
3. Dónde está, con `Archivo:línea`.
4. Impacto, con su gravedad.
5. Arreglo sugerido.
6. Cómo se comprueba.
7. Origen, con la fecha y el commit contra el que se comprobó.

**Una decisión de producto** lleva otras secciones: qué hay que decidir, un ejemplo, la opción recomendada y la alternativa.

**Antes de crear un ticket** se busca con JQL si ya existe. Cada ticket cubre un solo problema. No lleva secretos ni correos o teléfonos reales: los de ejemplo usan `@acme.example`. El modelo es KAN-12.

## Quién entra y con qué

| Quién | Cómo | Credencial |
|---|---|---|
| Claude (Claude Code o la app) | Conector oficial de Atlassian (MCP) | La sesión OAuth del conector; nada pasa por el repo |
| Antigravity | Atlassian Teamwork Graph CLI (`twg`, se instala con `/twg-setup`) | La de su propia sesión |
| Coordinador (`scripts/arneses/coordinador/`) | Solo lee, por REST: los tickets abiertos de KAN y los PR abiertos de los dos repos | Variables de entorno `JIRA_EMAIL`, `JIRA_TOKEN` y `GITHUB_TOKEN`. Sin ellas, se le pasa un JSON con `actualizar.mjs --stdin` |
| Bot de desarrollo (GitHub Actions) | Lee, comenta, crea subtareas y mueve tickets | Secretos de GitHub `BOT_JIRA_EMAIL`, `BOT_JIRA_TOKEN`, `BOT_CLAUDE_TOKEN` y `BOT_APP_PRIVATE_KEY`, y variables `BOT_JIRA_URL` y `BOT_APP_ID` |

El coordinador nunca escribe en Jira ni en GitHub, y `ticket.mjs` borra esas tres variables del entorno de los procesos que lanza.

## El recorrido de un ticket

Los tickets que se toman de To Do van **de a uno por vez y por pull request**: es la excepción a «todo en `main`» de [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md).

1. **Preparar.**
   - `node scripts/arneses/coordinador/actualizar.mjs` trae los tickets y los PR abiertos.
   - `node scripts/arneses/coordinador/ticket.mjs preparar KAN-<n>` arma la ficha: estado, bloqueos, tickets ocupados, pruebas candidatas, fichas y decisiones. No reserva nada.
2. **Tomarlo.** `ticket.mjs iniciar KAN-<n> <rutas>` reserva esas rutas en el checkout, y el ticket pasa a **En curso** (transición 21) con un comentario.
3. **Analizar.**
   - Se recorre el código real, con `archivo:línea`.
   - `ticket.mjs rojo` exige un test que falle por el motivo del ticket.
   - Se escriben las premisas (aislamiento, dos versiones, escala, concurrencia y producto) y el freno que lo evita la próxima vez.
4. **Decidir con el dueño.**
   - **Descartar:** un comentario, la etiqueta `descartado` y el ticket a Finalizada.
   - **Dejar para más adelante:** el ticket vuelve a To Do.
   - **Arreglar:** con su test, `revisar`, `verificar` y `entregar`.
5. **Pull request.**
   - Claude Code lo arma con [`/pr`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/pr/SKILL.md), sin cambiar de rama en el checkout compartido.
   - Antes de subir, `ticket.mjs validar-pr` compara cada commit con lo entregado.
6. **In Review** (transición 31), cuando están abiertos todos los PR que hacen falta.
7. **Revisión cruzada.**
   - La hace otro chat, que recibe el diff sin la conclusión del autor.
   - `ticket.mjs revision` la registra.
   - Si pide correcciones, el ticket vuelve a En curso.
8. **Cerrar.**
   - Con la revisión aprobada y el CI en verde, se mergea con `gh pr merge --match-head-commit`.
   - Va un comentario con lo resuelto y el ticket pasa a **Listo** (transición 41), que lleva a Finalizada.
   - `ticket.mjs liberar` quita la reserva.

Cada commit que arregla un ticket lleva la línea `Jira: KAN-<n>`; hoy hay 427 en el back.

## Automatizaciones

| Integración | Qué hace |
|---|---|
| Automatización «Bot · Planificar» | Cuando una persona pasa un ticket a «Para el bot», dispara el workflow `bot-planificar.yml`. El bot comenta un plan, crea subtareas y deja el ticket en «Plan por aprobar» |
| Automatización «Bot · Programar» | De «Plan por aprobar» a «En curso», dispara `bot-programar.yml`. El bot programa en la rama `bot/KAN-<n>`, abre los PR y deja el ticket en revisión |
| `ci.yml` | No habla con Jira |

El detalle y los tres frenos humanos están en [El bot de desarrollo](/guides/bot-de-desarrollo).

## Lo que falta confirmar

1. **Si las dos automatizaciones están activas.** El conector no las lista y ningún ticket pasó todavía por el bot.
2. **Si los secretos `BOT_*` están cargados** en GitHub.
3. **Si está instalada la app «GitHub for Jira»,** que muestra los commits y PR en cada ticket.

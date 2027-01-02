---
title: "ADR 0067 · Un conductor programa cada etapa de punta a punta"
sidebarTitle: "Un conductor por etapa"
icon: "circle-check"
---

<Info>
**Estado:** enmendada · **Programada:** sí · **Aceptada:** 2026-11-19
</Info>

## Contexto

Cada etapa se programa con el back y el front en paralelo y el contrato primero ([etapa en paralelo](/guides/etapa-en-paralelo)). Hasta acá, la Guía abría a mano cada chat de la etapa, le pasaba su texto, esperaba su resultado y después corría la puerta. Ese trabajo se repetía igual en cada etapa, y una corrida cortada no tenía una forma fija de retomarse.

## Decisión

1. **Un workflow versionado** programa una etapa entera desde su plan ejecutable: `.agents/workflows/etapa.js`. Corre el contrato, el back y el front a la vez, la integración, la revisión del cierre y una sola puerta.
2. **Un agente nuevo por tarea** y **un solo escritor por repo:** los carriles del back se intercalan, porque comparten el build y el `ModelSnapshot`.
3. **Cada commit lleva `Tarea: <clave>/<id>`,** así una corrida cortada se retoma desde lo commiteado: lo que ya está hecho se saltea.
4. **Lo de producto, los secretos y Meta vuelven al usuario.** El conductor frena, la Guía le muestra al usuario lo que decide o hace, y lo relanza.

Cómo se usa: [conducir una etapa](/guides/conducir-una-etapa).

## Alternativas descartadas

- **Seguir abriendo cada chat a mano:** la Guía repite el mismo trabajo en cada etapa y depende de que alguien siga cada chat.
- **Varios agentes escribiendo en el mismo checkout del back:** se pisan el build y el `ModelSnapshot`.

## Consecuencias

- La Guía ya no conduce cada chat: lanza el conductor y lo relanza cuando el usuario termina lo suyo.
- Los tests del conductor lo corren con agentes falsos (`scripts/arneses/conductor.test.mjs`).
- La [0071](/decisions/0071-conductor-en-carriles) cambió después el reparto del back, el largo de los agentes y la revisión del cierre (ver Enmiendas).

## Enmiendas

**2026-11-23.** La revisión del cierre se parte por premisa: textos y errores; arquitectura; caché, cuotas y módulos; seguridad y aislamiento; lo que no está en la spec; y las pantallas contra el tablero, después de la galería. Solo lo que confirma un verificador nuevo llega al arreglo. Lo que no piden la spec, el contrato o el tablero no se agrega: va al backlog. Con varios planes, sigue con el siguiente solo si la puerta pasó en verde y no queda nada para el usuario.

**2026-11-24.** La [0071](/decisions/0071-conductor-en-carriles) pone el back en carriles, cada uno en su copia de `main`, y acorta los agentes.

**2026-11-27.** La revisión y el cierre pasan a las cinco fases de la [0071](/decisions/0071-conductor-en-carriles): se va la puerta, y la etapa queda en «Código listo». «Verificada» la da otro workflow, `verificar-etapa.js`.

**2026-12-24.** Los cambios entran a `main` por rama y PR ([0084](/decisions/tema-datos-y-persistencia)). El conductor y la verificación todavía commitean ahí: hay que adaptarlos antes de volver a usarlos.

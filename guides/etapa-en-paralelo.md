---
title: "Una etapa con back y front en paralelo"
sidebarTitle: "Back y front a la vez"
icon: "split"
description: "Primero el contrato, después los dos repos en paralelo."
---

Esta guía dice **cómo se reparte una etapa** entre los dos repos (el contrato primero, después back y front a la vez) y **qué trae su plan ejecutable**. Cómo corre todo eso el workflow, con sus fases, su revisión, su cierre y su verificación, está en [conducir una etapa](/guides/conducir-una-etapa); acá no se repite.

Los dos repos son separados, así que los dos agentes no se pisan. Lo único que comparten es **el contrato**.

## Las partes

**Cómo se reparte una etapa entre back y front:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Un agente escribe el contrato en el back"] --> B["Back: programa las rutas del contrato"]
  A --> C["Front: programa las pantallas contra el contrato"]
  B --> D["Revisión, cierre y verificación"]
  C --> D
```

| Parte | Quién | Qué hace | Termina cuando |
|---|---|---|---|
| **1. Contrato** | Un solo agente, en el back | Escribe las rutas nuevas de la etapa en `docs/contracts/openapi.json`: ruta, permiso, lo que recibe, lo que devuelve y cada código de error con su texto. Pueden ir sin implementación, devolviendo `501` con `General.Contract.NotImplemented`: el barrido de `RouteIsolationMatrixTests` no lo cuenta como caída, y sí cualquier otro 5xx. En el front, `npm run contracts`. | El contrato está commiteado en los dos repos y el plan de la etapa lo nombra. |
| **2a. Back** | Agente del back | Programa las rutas del contrato: dominio, servicios, persistencia, aislamiento y permisos, con sus tests. **No cambia el contrato.** | El build y el test dirigido de cada tarea en verde, y `openapi.json` igual al de la parte 1. Ningún `501` queda al cerrar: lo frena `ClosedStageNo501ContractTests`. |
| **2b. Front** | Agente del front | Programa las pantallas contra el contrato, copiando su tablero, con las respuestas de la API simuladas en los tests. **No cambia el contrato.** | `tsc -b`, el lint de los archivos cambiados, los tests focales del área y `contracts:check` en verde. La suite entera (`npm run test`) se reserva para la revisión. |
| **3. Revisión, cierre y verificación** | El conductor y `verificar-etapa.js` | Ver [conducir una etapa](/guides/conducir-una-etapa). | La etapa tiene el código listo y, después, queda verificada. |

Las partes 2a y 2b corren al mismo tiempo.

## Reglas

Antes de separar tareas acordá el [ciclo de vida](/rules/ciclo-de-vida) y el contrato de paginado, histórico y reportes a diez años. En la revisión reuní lector, cliente y resultado de volumen, o verificá la exclusión del paso 3.

- **El contrato manda.** Si en la parte 2 hace falta cambiarlo, lo decide quien programa y lo anota en «Cambios al contrato» del plan, y el cambio se hace en los dos repos. Al usuario se le pregunta solo si cambia lo que una persona ve o puede hacer.
- **Cada agente toca solo su repo.** El del front no edita el back, y al revés. Los commits van en la [rama de cada repo](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md#forma-de-trabajo), con el mismo nombre.
- **Las pantallas salen del tablero vigente.** Si a un tablero le falta un estado, se le pide a Diseño y se sigue con el resto. Una pantalla nueva entera necesita su tablero aprobado antes de programarse.
- **Los textos van en es y en,** en cada repo: los errores en los resources del back y las pantallas en los `locales` del front.
- **Nada se da por terminado** hasta que el conductor deja la etapa con el código listo.

## Cómo se arma el plan de una etapa

El plan parte de la spec de la etapa, con el formato de [`docs/plans/plantilla.md`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/plantilla.md): toma su contrato, sus datos y sus pasos, los contrasta con el código real y anota solo lo que cambió. Antes de planificar, `node scripts/arneses/arnes.mjs alinear-etapas --detectar` no puede dar hallazgos de esa etapa. Si la etapa anterior todavía no está programada, lo que deja va a la tarea K0 del contrato, que lo confirma al arrancar. Lo arma la skill [`/plan-etapa`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/plan-etapa/SKILL.md).

El plan ejecutable trae cuatro secciones:
- «Contrato», con la tabla de rutas;
- «Back» y «Front», con sus tareas, sus archivos, el archivo real que copian y sus tests, y las que llevan revisión adversarial marcadas con (R);
- «Revisión y cierre», con los riesgos que suma a la lista de control y la documentación que escribe el cierre;
- «Verificación de la etapa», con los casos del E2E, los pasos del recorrido y los tableros de la galería que va a recorrer su verificación.

Además trae el texto con que se abre cada chat y la sección «Cambios al contrato», vacía al empezar. Tiene unas 4.000 palabras como mucho y no lleva historial: el estado es una tabla de tareas.

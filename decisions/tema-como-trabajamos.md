---
title: "Cómo trabajamos"
sidebarTitle: "Todas las de este tema"
icon: "list"
description: "Controles, revisión, conductor y bot."
---

- **0017** (enmendada). Sin carpeta `tools/` para operar: el operador inicial sale del seed, y los roles de base, del bootstrap o del DBA. `tools/` admite solo el soporte del E2E real (`RealE2ESetup`).
- **[Arneses ejecutables](/decisions/0037-arneses-ejecutables)** (0037, enmendada). Arneses ejecutables (`scripts/arneses/`): detectan con un script, sin tokens, arreglan lo mecánico y le pasan a un modelo barato solo lo que pide criterio. Trabajan en una copia de `HEAD`, sin ramas, y nunca tocan código.
- **[Tope de dependencias](/decisions/0039-tope-de-dependencias-de-negocio)** (0039). El tope de 8 dependencias por clase cuenta solo las de negocio. Una clase que se pasa se parte por responsabilidad, nunca con una que solo reenvía, y los helpers no reciben `IUnitOfWork`.
- **[Revisar la arquitectura](/decisions/0059-revision-de-arquitectura)** (0059, programada: parcial (E10)). Cada desarrollo terminado pasa por una revisión de arquitectura de solo lectura: los 30 criterios de ArquitecturaBase más «Que no se mezclen las organizaciones», hoy y a gran escala. El registro va a `docs/reviews/`.
- **[Un conductor por etapa](/decisions/0067-un-conductor-por-etapa)** (0067, enmendada). Un conductor (`.agents/workflows/etapa.js`) programa cada etapa desde su plan, con un agente nuevo por tarea y un commit con `Tarea:` para retomar. Al usuario vuelven solo lo de producto, los secretos y Meta.
- **[El conductor en carriles](/decisions/0071-conductor-en-carriles)** (0071, enmendada). El conductor programa el back en carriles, cada uno en su copia de `main`, con agentes cortos. Cada etapa tiene dos hitos: «Código listo», tras revisar y arreglar todo a la vez, y «Verificada», sobre una copia del corte.
- **[Detector de copias](/decisions/0072-detector-de-copias)** (0072, enmendada). Una copia de 100 tokens o más rompe los tests, en el back (`DuplicateCodeTests`) y en el front. Las dos líneas base quedaron en 0 y solo pueden bajar.
- **[El bot de desarrollo](/decisions/0073-bot-de-desarrollo-en-github-actions)** (0073). Un bot en GitHub Actions lleva un ticket suelto de Jira a sus PR: agentes que empiezan de cero planifican, programan, revisan y verifican; una persona aprueba el plan, prueba la rama y une el PR.
- **0084**. Cada cambio se hace en una copia, en su rama, y entra a `main` por PR con la aprobación del usuario. Con varios chats commiteando directo en `main` se pisaban el trabajo y lo dejaban en rojo.

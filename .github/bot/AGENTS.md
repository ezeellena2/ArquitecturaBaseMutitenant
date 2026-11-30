el orquestador del bot de desarrollo: lee Jira, prepara la rama bot/KAN-n y llama a cada agente; ningún agente comparte máquina con una credencial.
Leé [la guía](../../docs/guides/bot-de-desarrollo.md#al-cambiar-el-orquestador) y la [ADR 0073](../../docs/decisions/0073-bot-de-desarrollo-en-github-actions.md).
Copiá de [steps.mjs](lib/steps.mjs); tests: `node --test .github/bot/tests/*.test.mjs`.

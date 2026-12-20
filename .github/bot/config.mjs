// Lo fijo del bot de desarrollo: el proyecto de Jira, los repos, los estados, las etiquetas y los topes.
// Las decisiones están en docs/plans/herramientas/bot-de-desarrollo.md (A1 a A12) y en el ADR 0073.

export const PROJECT = 'KAN';
export const OWNER = 'ezeellena2';
export const REPOS = { back: 'ArquitecturaBaseMutitenant', front: 'ArquitecturaBaseMutitenantFront' };
export const WORKFLOWS = { program: 'bot-programar.yml' };

// Los nombres de las columnas del tablero de KAN. El bot habla con nombres; el cliente de Jira los cambia por ids, que no
// dependen del idioma de la cuenta.
export const STATUS = {
  todo: 'Tareas por hacer',
  forBot: 'Para el bot',
  planReview: 'Plan por aprobar',
  inProgress: 'En curso',
  inReview: 'En revisión',
  done: 'Finalizada',
};

// Los ids de los estados de KAN, los mismos para todos los tipos de ticket, leídos con el conector de Atlassian el
// 2026-11-29. «Para el bot» y «Plan por aprobar» se crearon ese día entre «To Do» e «In Progress». Una columna nueva suma
// acá su id; mientras falte uno, el bot no arranca (`missingStatusIds`). Un id nunca se supone.
export const STATUS_IDS = {
  [STATUS.todo]: '10000',
  [STATUS.forBot]: '10011',
  [STATUS.planReview]: '10012',
  [STATUS.inProgress]: '3',
  [STATUS.inReview]: '10002',
  [STATUS.done]: '10001',
};

export const missingStatusIds = (ids = STATUS_IDS) => Object.entries(ids).filter(([, id]) => !/^\d+$/.test(id ?? '')).map(([name]) => name);

// Un estado sin su id no se puede leer ni mover: ningún paso arranca hasta que esté anotado.
export function assertConfigured(ids = STATUS_IDS) {
  const missing = missingStatusIds(ids);
  if (missing.length) throw new Error(`Faltan en config.mjs los ids de Jira de ${missing.map((name) => `«${name}»`).join(' y ')}: se leen con el conector de Atlassian al crear las columnas.`);
}

export const ISSUE_TYPES = { subtask: 'Subtask', bug: 'Error' };
export const ISSUE_TYPE_IDS = { [ISSUE_TYPES.subtask]: '10002', [ISSUE_TYPES.bug]: '10006' };

export const LABELS = {
  bot: 'bot',
  back: 'back',
  front: 'front',
  risk: 'riesgo',
  stuck: 'bot-trabado',
  question: 'bot-pregunta',
  pilot: 'bot-piloto',
  discarded: 'bot-descartada',
};

export const LIMITS = { fixRounds: 2, subtasks: 8 };
export const MODEL = 'claude-opus-5-5';
export const STATE_PROPERTY = 'kan-bot';
// Lo que lee el front del back (`contracts:check`): si cambia sin una subtarea del front, el front de main queda en rojo.
export const CONTRACTS = 'docs/contracts/';

// Lo que gobierna al bot y a los agentes: una subtarea que lo cambia frena y lo decide una persona. Sin distinguir
// mayúsculas, porque en Windows `.Claude` y `.claude` son la misma carpeta. El `AGENTS.md` de la raíz entra porque acá es
// el índice de reglas que carga cada agente (lo que en ArquitecturaBase es el `CLAUDE.md`); los de cada carpeta no, porque
// las reglas piden editarlos con cada área nueva, y su cambio lo ven el revisor y la persona del freno 3.
export const PROTECTED_PATHS = /^(\.github\/|\.claude\/|\.agents\/)|^agents\.md$|(^|\/)claude\.md$/i;
// El puntero que `HarnessTests` pide en cada carpeta nueva: un `CLAUDE.md` que dice sólo esto no cambia ninguna regla.
export const POINTER = { file: /(^|\/)CLAUDE\.md$/, content: '@AGENTS.md' };

const READ = ['Read', 'Grep', 'Glob'];
const WRITE = [...READ, 'Edit', 'Write', 'Bash'];

// El tope de turnos acota cada agente (unos 150 pasos para programar); el verificador sólo corre comandos (BD7).
export const ROLES = {
  planner: { maxTurns: 60, effort: 'high', tools: READ },
  programmer: { maxTurns: 150, effort: 'high', tools: WRITE },
  reviewer: { maxTurns: 60, effort: 'high', tools: [...READ, 'Bash'] },
  fixer: { maxTurns: 80, effort: 'high', tools: WRITE },
  verifier: { maxTurns: 40, effort: 'low', tools: [...READ, 'Bash'] },
};

export const branchFor = (ticket) => `bot/${ticket}`;
export const statusClause = (name) => `status = ${STATUS_IDS[name]}`;
export const commitTrailer = (ticket) => `Jira: ${ticket}`;

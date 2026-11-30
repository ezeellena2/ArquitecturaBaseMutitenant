import { test } from 'node:test';
import assert from 'node:assert/strict';
import { choose, close, keepActiveMoving, plan, releaseQueue, reportCrash, workSubtask } from '../lib/steps.mjs';
import { FakeGitHub, FakeJira, failed, fakeAgent, fakeGit, ok } from './fakes.mjs';

const BACK = 'ArquitecturaBaseMutitenant';
const FRONT = 'ArquitecturaBaseMutitenantFront';

function setup({ jira = new FakeJira(), agent = [], github = new FakeGitHub(), git = fakeGit(), byBot = false } = {}) {
  const logs = [];
  return {
    jira,
    github,
    dispatcher: new FakeGitHub(),
    git,
    agent: fakeAgent(agent),
    dirs: { back: `/w/${BACK}`, front: `/w/${FRONT}` },
    log: (line) => logs.push(line),
    logs,
    byBot,
  };
}

const front = { titulo: 'Regenerar el contrato', repo: 'front', riesgo: false, descripcion: 'd', criterios: ['contracts:check en verde'] };
const back = { titulo: 'Tope del cuerpo del catálogo', repo: 'back', riesgo: true, descripcion: 'd', criterios: ['responde 413'] };
const planned = (overrides = {}) => ({ estado: 'plan', explicacion: '', plan: 'Poner el tope.', titulo_publico: 'Tope del catálogo', resumen_publico: 'Rechaza cuerpos grandes.', subtareas: [back, front], ...overrides });
const programmed = ok({ hecho: true, resumen: 'Listo.', tests: ['responde 413'], motivo: '' });
const clean = ok({ errores: [], sugerencias: [], choques: [] });
const green = ok({ ok: true, corrido: ['dotnet build ArquitecturaBaseMultitenant.slnx'], fallas: [], ajenas: [] });
const red = ok({ ok: false, corrido: ['dotnet test'], fallas: [{ prueba: 'FormCatalogTests.Rechaza_un_cuerpo_grande', salida: 'expected 413' }], ajenas: [] });
const fixedResult = ok({ hecho: true, resumen: 'Corregido.', corregidos: ['el tope'], motivo: '' });
const program = (ticket) => ({ repo: BACK, workflow: 'bot-programar.yml', ref: 'main', inputs: { ticket } });

// Un ticket aprobado con dos subtareas: la primera del back, con riesgo, y la segunda del front.
function approved(jira, { labels = ['bot'], state = {} } = {}) {
  jira.add('KAN-1', { status: 'En curso', labels, subtasks: ['KAN-2', 'KAN-3'], state: { subtasks: ['KAN-2', 'KAN-3'], summary: 'Rechaza cuerpos grandes.', title: 'Tope del catálogo', ...state } });
  jira.add('KAN-2', { parent: 'KAN-1', status: 'Tareas por hacer', labels: ['bot', 'back', 'riesgo'], summary: 'Tope del cuerpo del catálogo' });
  jira.add('KAN-3', { parent: 'KAN-1', status: 'Tareas por hacer', labels: ['bot', 'front'], summary: 'Regenerar el contrato' });
}

test('plan creates the subtasks in order, saves the state and waits for approval', async () => {
  const jira = new FakeJira();
  jira.add('KAN-1', { status: 'Para el bot', summary: 'Tope', labels: ['bot-trabado'] });
  const deps = setup({ jira, agent: [{ role: 'planner', result: ok(planned(), 0.75) }] });

  const result = await plan('KAN-1', deps);

  assert.deepEqual(result.planned, ['KAN-900', 'KAN-901']);
  assert.equal(jira.issues['KAN-1'].status, 'Plan por aprobar');
  assert.deepEqual(jira.issues['KAN-1'].labels, ['bot']);
  assert.deepEqual(jira.issues['KAN-900'].labels, ['bot', 'back', 'riesgo']);
  assert.deepEqual(jira.issues['KAN-901'].labels, ['bot', 'front']);
  assert.match(jira.issues['KAN-900'].description, /responde 413/);
  assert.deepEqual(jira.issues['KAN-1'].state.subtasks, ['KAN-900', 'KAN-901']);
  assert.equal(jira.issues['KAN-1'].state.title, 'Tope del catálogo');
  assert.equal(jira.issues['KAN-1'].state.costs.planner, 0.75);
  assert.equal('suite' in jira.issues['KAN-1'].state, false);
  const [comment] = jira.commentsOn('KAN-1');
  assert.match(comment, /freno 1/);
  assert.match(comment, /KAN-900 \[back\] Tope del cuerpo del catálogo \(con riesgo\)/);
  assert.match(comment, /KAN-901 \[front\] Regenerar el contrato/);
  // Con la suscripción no hay un costo por ticket: el equivalente en dólares de la API sólo confunde.
  assert.doesNotMatch(comment, /US\$|[Cc]osto/);
  assert.equal(deps.agent.calls[0].cwd, `/w/${BACK}`);
  assert.equal(deps.agent.calls[0].extraDir, `/w/${FRONT}`);
});

test('plan does nothing unless a main ticket of KAN is waiting for the bot', async () => {
  const jira = new FakeJira();
  jira.add('KAN-1', { status: 'En curso' });
  jira.add('KAN-2', { status: 'Para el bot', parent: 'KAN-1' });
  jira.add('KAN-3', { status: 'Para el bot', project: 'OTRO' });
  const deps = setup({ jira });

  assert.equal((await plan('KAN-1', deps)).skipped, true);
  assert.equal((await plan('KAN-2', deps)).skipped, true);
  assert.equal((await plan('KAN-3', deps)).skipped, true);
  await assert.rejects(plan('AB-1', deps), /Invalid ticket key/);
  assert.equal(jira.comments.length, 0);
});

test('plan sends the ticket back when it lacks information or a board', async () => {
  const jira = new FakeJira();
  jira.add('KAN-1', { status: 'Para el bot' });
  const deps = setup({ jira, agent: [{ role: 'planner', result: ok(planned({ estado: 'falta-tablero', explicacion: 'Cambia el filtro y el lienzo no tiene su tablero.', subtareas: [] }), 0.25) }] });

  await plan('KAN-1', deps);

  assert.equal(jira.issues['KAN-1'].status, 'Tareas por hacer');
  assert.match(jira.commentsOn('KAN-1')[0], /no tiene su tablero[\s\S]*Para el bot/);
  assert.equal(jira.issues['KAN-1'].state.costs.planner, 0.25);
  assert.equal(Object.keys(jira.issues).length, 1);
});

test('plan sends the ticket back when the planner does not finish or plans too much', async () => {
  const jira = new FakeJira();
  jira.add('KAN-1', { status: 'Para el bot' });
  jira.add('KAN-5', { status: 'Para el bot' });
  const nine = planned({ subtareas: Array.from({ length: 9 }, () => back) });
  const deps = setup({ jira, agent: [{ role: 'planner', result: failed('Claude terminó con «error_max_turns».') }, { role: 'planner', result: ok(nine) }] });

  await plan('KAN-1', deps);
  await plan('KAN-5', deps);

  assert.equal(jira.issues['KAN-1'].status, 'Tareas por hacer');
  assert.match(jira.commentsOn('KAN-1')[0], /no terminó/);
  assert.match(jira.commentsOn('KAN-5')[0], /9 subtareas y el tope es 8/);
  assert.equal(Object.keys(jira.issues).length, 2);
});

test('a new plan discards the pending subtasks of the previous one and keeps the finished ones', async () => {
  const jira = new FakeJira();
  jira.add('KAN-1', { status: 'Para el bot', subtasks: ['KAN-2', 'KAN-3'], state: { costs: { total: 4 }, halted: true } });
  jira.add('KAN-2', { parent: 'KAN-1', status: 'Finalizada', labels: ['bot', 'back'] });
  jira.add('KAN-3', { parent: 'KAN-1', status: 'Tareas por hacer', labels: ['bot', 'front'] });
  const deps = setup({ jira, agent: [{ role: 'planner', result: ok(planned({ subtareas: [front] })) }] });

  await plan('KAN-1', deps);

  assert.equal(jira.issues['KAN-2'].status, 'Finalizada');
  assert.ok(!jira.issues['KAN-2'].labels.includes('bot-descartada'));
  assert.equal(jira.issues['KAN-3'].status, 'Finalizada');
  assert.ok(jira.issues['KAN-3'].labels.includes('bot-descartada'));
  assert.deepEqual(jira.issues['KAN-1'].state.subtasks, ['KAN-900']);
  assert.equal(jira.issues['KAN-1'].state.costs.total, 5);
  assert.equal(jira.issues['KAN-1'].state.halted, false);
});

test('choose takes the first unfinished subtask and its repo', async () => {
  const jira = new FakeJira();
  approved(jira);
  jira.issues['KAN-2'].status = 'Finalizada';

  const choice = await choose('KAN-1', setup({ jira }));

  assert.deepEqual(choice, { action: 'subtask', subtask: 'KAN-3', repo: 'front' });
  assert.equal(jira.issues['KAN-1'].state.programming, true);
});

test('choose closes the ticket when every subtask is finished or discarded', async () => {
  const jira = new FakeJira();
  approved(jira);
  jira.issues['KAN-2'].status = 'Finalizada';
  jira.issues['KAN-3'].labels.push('bot-descartada');

  assert.deepEqual(await choose('KAN-1', setup({ jira })), { action: 'close' });
});

test('choose stops while a subtask is stuck or waiting for an answer', async () => {
  const jira = new FakeJira();
  approved(jira, { state: { programming: true } });
  jira.issues['KAN-2'].labels.push('bot-pregunta');

  const choice = await choose('KAN-1', setup({ jira }));

  assert.equal(choice.action, 'none');
  assert.match(choice.reason, /KAN-2 está frenada \(bot-pregunta\)/);
  assert.equal(jira.issues['KAN-1'].state.halted, true);
});

test('a halted ticket is resumed by a person, never by a run the bot dispatched', async () => {
  const jira = new FakeJira();
  approved(jira, { labels: ['bot', 'bot-piloto'], state: { programming: true, halted: true } });

  const byBot = await choose('KAN-1', setup({ jira, byBot: true }));
  const byPerson = await choose('KAN-1', setup({ jira, byBot: false }));

  assert.equal(byBot.action, 'none');
  assert.match(byBot.reason, /frenado: lo retoma una persona/);
  assert.equal(byPerson.action, 'subtask');
  assert.equal(jira.issues['KAN-1'].state.halted, false);
});

test('a halted ticket that a person resumes waits for the active one and lets go of the lock', async () => {
  const jira = new FakeJira();
  approved(jira, { state: { programming: true, halted: true } });
  jira.add('KAN-8', { status: 'En curso', labels: ['bot'], state: { subtasks: ['KAN-80'], programming: true, halted: false } });
  jira.searchResults = [{ key: 'KAN-8', status: 'En curso', labels: ['bot'] }];
  const deps = setup({ jira, byBot: false });

  const choice = await choose('KAN-1', deps);

  assert.equal(choice.action, 'none');
  assert.deepEqual(deps.dispatcher.dispatches, [program('KAN-8')]);
  assert.deepEqual([jira.issues['KAN-1'].state.queued, jira.issues['KAN-1'].state.programming, jira.issues['KAN-1'].state.halted], [true, false, false]);
});

test('a halt lets the next approved ticket run, and an idle run keeps the active one moving', async () => {
  const jira = new FakeJira();
  approved(jira, { state: { programming: true, halted: true } });
  jira.add('KAN-6', { status: 'En curso', labels: ['bot'], state: { subtasks: ['KAN-60'], halted: true } });
  jira.add('KAN-7', { status: 'En curso', labels: ['bot'], state: { subtasks: ['KAN-70'], queued: true, programming: false } });
  jira.add('KAN-8', { status: 'En curso', labels: ['bot'], state: { subtasks: ['KAN-80'], programming: true, halted: false } });
  jira.searchResults = [{ key: 'KAN-6' }, { key: 'KAN-7' }, { key: 'KAN-8' }];
  const deps = setup({ jira });

  assert.equal(await releaseQueue('KAN-1', deps), 'KAN-7');
  assert.equal(await keepActiveMoving('KAN-1', deps), 'KAN-8');
  assert.deepEqual(deps.dispatcher.dispatches.map(({ inputs }) => inputs.ticket), ['KAN-7', 'KAN-8']);
});

test('choose does nothing for a ticket that is not in progress or has no plan', async () => {
  const jira = new FakeJira();
  jira.add('KAN-1', { status: 'Plan por aprobar' });
  jira.add('KAN-5', { status: 'En curso' });

  assert.equal((await choose('KAN-1', setup({ jira }))).action, 'none');
  assert.match((await choose('KAN-5', setup({ jira }))).reason, /no tiene un plan del bot/);
});

test('one ticket is programmed at a time: the next waits and keeps the active one moving', async () => {
  const jira = new FakeJira();
  approved(jira);
  jira.add('KAN-8', { status: 'En curso', labels: ['bot'], state: { programming: true, halted: false } });
  jira.searchResults = [{ key: 'KAN-8', status: 'En curso', labels: ['bot'] }];
  const deps = setup({ jira });

  const choice = await choose('KAN-1', deps);

  assert.equal(choice.action, 'none');
  assert.equal(choice.waiting, true);
  assert.deepEqual(deps.dispatcher.dispatches, [program('KAN-8')]);
  assert.match(jira.commentsOn('KAN-1')[0], /En cola: el bot termina primero KAN-8/);
  assert.match(jira.searches[0], /^project = KAN AND labels = "bot" AND issuetype not in subTaskIssueTypes\(\)/);
  assert.match(jira.searches[0], /status = 3 AND key != KAN-1/);
});

test('a halted ticket does not hold the queue', async () => {
  const jira = new FakeJira();
  approved(jira);
  jira.add('KAN-8', { status: 'En curso', labels: ['bot'], state: { programming: true, halted: true } });
  jira.searchResults = [{ key: 'KAN-8', status: 'En curso', labels: ['bot'] }];

  assert.equal((await choose('KAN-1', setup({ jira }))).action, 'subtask');
});

test('a clean subtask is programmed, reviewed, verified, finished and the next run is requested', async () => {
  const jira = new FakeJira();
  approved(jira);
  const deps = setup({ jira, agent: [{ role: 'programmer', result: programmed }, { role: 'reviewer', result: clean }, { role: 'verifier', result: green }] });

  await workSubtask('KAN-1', 'KAN-3', deps);

  assert.equal(jira.issues['KAN-3'].status, 'Finalizada');
  assert.deepEqual(deps.git.calls.find(([name]) => name === 'prepare'), ['prepare', `/w/${FRONT}`, FRONT, 'bot/KAN-1']);
  assert.deepEqual(deps.git.calls.find(([name]) => name === 'follow'), ['follow', `/w/${BACK}`, BACK, 'bot/KAN-1']);
  assert.deepEqual(deps.git.calls.filter(([name]) => name === 'discard'), [['discard', `/w/${FRONT}`, 'base123'], ['discard', `/w/${FRONT}`, 'base123']]);
  assert.ok(!deps.git.calls.some(([name]) => name === 'push'));
  assert.equal(deps.agent.calls[0].extraDir, `/w/${BACK}`);
  assert.match(deps.agent.calls[0].prompt, /`Jira: KAN-1`/);
  assert.match(deps.agent.calls[1].prompt, /Revisión: \*\*liviano\*\*/);
  assert.deepEqual(deps.dispatcher.dispatches, [program('KAN-1')]);
  const comments = jira.commentsOn('KAN-3');
  assert.match(comments[0], /Programador[\s\S]*abc1234/);
  assert.match(comments[1], /Revisor \(liviano\): sin errores/);
  assert.match(comments[2], /Verificador: todo en verde/);
  for (const text of comments) assert.doesNotMatch(text, /US\$|[Cc]osto/);
  assert.equal(jira.issues['KAN-1'].state.costs.total, 3);
});

test('the commits the bot makes for the agents carry the Jira line of the ticket', async () => {
  const jira = new FakeJira();
  approved(jira);
  const deps = setup({ jira, agent: [{ role: 'programmer', result: programmed }, { role: 'reviewer', result: clean }, { role: 'verifier', result: green }] });

  await workSubtask('KAN-1', 'KAN-2', deps);

  const messages = deps.git.calls.filter(([name]) => name === 'commit').map(([, , message]) => message);
  assert.ok(messages.length > 0);
  for (const message of messages) assert.match(message, /\(?KAN-2\)?[\s\S]*\n\nJira: KAN-1$/);
});

test('a subtask with risk gets the deep review', async () => {
  const jira = new FakeJira();
  approved(jira);
  const deps = setup({ jira, agent: [{ role: 'programmer', result: programmed }, { role: 'reviewer', result: clean }, { role: 'verifier', result: green }] });

  await workSubtask('KAN-1', 'KAN-2', deps);

  assert.match(deps.agent.calls[1].prompt, /Revisión: \*\*a fondo\*\*/);
  assert.equal(deps.agent.calls[0].cwd, `/w/${BACK}`);
});

test('the errors of the review go to a new fixer before verifying', async () => {
  const jira = new FakeJira();
  approved(jira);
  const review = ok({ errores: [{ archivo: 'src/Forms/Catalogs.cs', problema: 'sin tope en el POST', por_que: 'la subtarea lo pide' }], sugerencias: ['renombrar'], choques: [] });
  const deps = setup({ jira, agent: [{ role: 'programmer', result: programmed }, { role: 'reviewer', result: review }, { role: 'fixer', result: fixedResult }, { role: 'verifier', result: green }] });

  await workSubtask('KAN-1', 'KAN-2', deps);

  assert.equal(jira.issues['KAN-2'].status, 'Finalizada');
  assert.match(deps.agent.calls[2].prompt, /src\/Forms\/Catalogs\.cs: sin tope en el POST/);
  assert.match(deps.agent.calls[2].prompt, /vuelta 1 de 2/);
  assert.match(jira.commentsOn('KAN-2')[1], /1 error[\s\S]*renombrar/);
});

test('after two fixing rounds that still fail, the subtask stops as stuck', async () => {
  const jira = new FakeJira();
  approved(jira);
  const deps = setup({
    jira,
    agent: [
      { role: 'programmer', result: programmed },
      { role: 'reviewer', result: clean },
      { role: 'verifier', result: red },
      { role: 'fixer', result: fixedResult },
      { role: 'verifier', result: red },
      { role: 'fixer', result: fixedResult },
      { role: 'verifier', result: red },
    ],
  });

  await workSubtask('KAN-1', 'KAN-2', deps);

  assert.equal(deps.agent.remaining(), 0);
  assert.ok(jira.issues['KAN-2'].labels.includes('bot-trabado'));
  assert.notEqual(jira.issues['KAN-2'].status, 'Finalizada');
  assert.match(jira.commentsOn('KAN-2').at(-1), /Agoté las 2 vueltas[\s\S]*Rechaza_un_cuerpo_grande/);
  assert.match(jira.commentsOn('KAN-1').at(-1), /Frené en KAN-2/);
  assert.equal(jira.issues['KAN-1'].state.halted, true);
  assert.equal(jira.issues['KAN-1'].state.costs.total, 7);
  assert.equal(deps.dispatcher.dispatches.length, 0);
});

test('a finding that contradicts a decision stops for a person, without fixing', async () => {
  const jira = new FakeJira();
  approved(jira);
  const review = ok({ errores: [], sugerencias: [], choques: [{ decision: 'Decisión 298: main se protege', explicacion: 'el cambio empuja a main' }] });
  const deps = setup({ jira, agent: [{ role: 'programmer', result: programmed }, { role: 'reviewer', result: review }] });

  await workSubtask('KAN-1', 'KAN-2', deps);

  assert.ok(jira.issues['KAN-2'].labels.includes('bot-pregunta'));
  assert.match(jira.commentsOn('KAN-2').at(-1), /Decisión 298[\s\S]*lo decide una persona/);
  assert.equal(deps.dispatcher.dispatches.length, 0);
});

test('a subtask that changes what governs the bot stops before the review', async () => {
  const jira = new FakeJira();
  approved(jira);
  const deps = setup({ jira, git: fakeGit({ guarded: ['.github/workflows/ci.yml', 'AGENTS.md'] }), agent: [{ role: 'programmer', result: programmed }] });

  await workSubtask('KAN-1', 'KAN-2', deps);

  assert.equal(deps.agent.remaining(), 0);
  assert.ok(jira.issues['KAN-2'].labels.includes('bot-pregunta'));
  assert.match(jira.commentsOn('KAN-2').at(-1), /\.github\/workflows\/ci\.yml, AGENTS\.md[\s\S]*lo decide una persona/);
});

test('a test that also fails on main becomes an Error ticket and stops the subtask', async () => {
  const jira = new FakeJira();
  approved(jira);
  const foreign = ok({ ok: false, corrido: ['dotnet test'], fallas: [], ajenas: [{ prueba: 'FormsTests.Algo', evidencia: 'falla igual en main' }] });
  const deps = setup({ jira, agent: [{ role: 'programmer', result: programmed }, { role: 'reviewer', result: clean }, { role: 'verifier', result: foreign }] });

  await workSubtask('KAN-1', 'KAN-2', deps);

  const bug = Object.values(jira.issues).find((issue) => issue.type === 'Error');
  assert.match(bug.summary, /Falla también en main: FormsTests\.Algo/);
  assert.deepEqual(bug.labels, ['bot']);
  assert.ok(jira.issues['KAN-2'].labels.includes('bot-trabado'));
  assert.match(jira.commentsOn('KAN-2').at(-1), new RegExp(bug.key));
});

test('the programmer that cannot finish leaves its work committed for the delivery and stops', async () => {
  const jira = new FakeJira();
  approved(jira);
  const deps = setup({ jira, agent: [{ role: 'programmer', result: ok({ hecho: false, resumen: '', tests: [], motivo: 'Falta el tablero del filtro.' }) }] });

  await workSubtask('KAN-1', 'KAN-2', deps);

  assert.ok(deps.git.calls.some(([name, , message]) => name === 'commit' && /^wip/.test(message)));
  assert.ok(jira.issues['KAN-2'].labels.includes('bot-trabado'));
  assert.match(jira.commentsOn('KAN-2').at(-1), /Falta el tablero del filtro/);
});

test('a branch that cannot be prepared stops the subtask before any agent runs', async () => {
  const jira = new FakeJira();
  approved(jira);
  const git = { ...fakeGit(), followBranch: () => { throw new Error('git fetch failed: red'); } };
  const deps = setup({ jira, git });

  await workSubtask('KAN-1', 'KAN-2', deps);

  assert.equal(deps.agent.calls.length, 0);
  assert.ok(jira.issues['KAN-2'].labels.includes('bot-trabado'));
  assert.match(jira.commentsOn('KAN-2').at(-1), /No pude preparar la rama bot\/KAN-1: git fetch failed/);
});

test('a pilot ticket pauses after each subtask', async () => {
  const jira = new FakeJira();
  approved(jira, { labels: ['bot', 'bot-piloto'] });
  const deps = setup({ jira, agent: [{ role: 'programmer', result: programmed }, { role: 'reviewer', result: clean }, { role: 'verifier', result: green }] });

  await workSubtask('KAN-1', 'KAN-2', deps);

  assert.equal(jira.issues['KAN-2'].status, 'Finalizada');
  assert.equal(deps.dispatcher.dispatches.length, 0);
  assert.equal(jira.issues['KAN-1'].state.halted, true);
  assert.match(jira.commentsOn('KAN-1').at(-1), /Piloto: frené después de KAN-2/);
});

test('a subtask of another ticket is refused', async () => {
  const jira = new FakeJira();
  approved(jira);
  jira.add('KAN-9', { parent: 'KAN-4', labels: ['bot', 'back'] });

  await assert.rejects(workSubtask('KAN-1', 'KAN-9', setup({ jira })), /not a subtask of KAN-1/);
});

function branches({ back = null, front = null } = {}) {
  const github = new FakeGitHub();
  if (back) {
    github.branches[`${BACK}:bot/KAN-1`] = 'backsha';
    github.changes[`${BACK}:bot/KAN-1`] = back;
  }
  if (front) {
    github.branches[`${FRONT}:bot/KAN-1`] = 'frontsha';
    github.changes[`${FRONT}:bot/KAN-1`] = front;
  }
  return github;
}

test('close opens the back pull request first, then the front one, and frees the queue', async () => {
  const jira = new FakeJira();
  approved(jira, { state: { programming: true, costs: { total: 12.5 } } });
  jira.add('KAN-6', { status: 'En curso', labels: ['bot'], state: { subtasks: ['KAN-60'], halted: true } });
  jira.add('KAN-7', { status: 'En curso', labels: ['bot'], state: { subtasks: ['KAN-70'], queued: true } });
  jira.searchResults = [{ key: 'KAN-6' }, { key: 'KAN-7' }];
  const github = branches({ back: ['docs/contracts/openapi.json', 'src/a.cs'], front: ['src/shared/api/generated/schema.d.ts'] });
  const deps = setup({ jira, github });

  await close('KAN-1', deps);

  const state = jira.issues['KAN-1'].state;
  assert.deepEqual(state.prs, [
    { repo: 'back', number: 10, url: `https://github.com/ezeellena2/${BACK}/pull/10` },
    { repo: 'front', number: 11, url: `https://github.com/ezeellena2/${FRONT}/pull/11` },
  ]);
  assert.equal(state.programming, false);
  assert.equal(jira.issues['KAN-1'].status, 'En revisión');
  assert.match(github.pulls[`${BACK}#10`].title, /^KAN-1 · Tope del catálogo$/);
  assert.match(github.pulls[`${BACK}#10`].body, /uní primero este/);
  assert.match(github.pulls[`${FRONT}#11`].body, new RegExp(`Va junto con https://github.com/ezeellena2/${BACK}/pull/10: uní primero ese`));
  assert.deepEqual(deps.dispatcher.dispatches, [program('KAN-7')]);
  const comment = jira.commentsOn('KAN-1').at(-1);
  assert.match(comment, /El CI de cada PR es la suite completa/);
  assert.match(comment, /Freno 2[\s\S]*\/ticket KAN-1: probá en vivo la rama bot\/KAN-1/);
  assert.match(comment, /Freno 3[\s\S]*\(primero el del back\)[\s\S]*Finalizada/);
  assert.doesNotMatch(comment, /US\$|[Cc]osto/);
});

test('a front-only ticket opens only the front pull request', async () => {
  const jira = new FakeJira();
  approved(jira, { state: { programming: true } });
  const github = branches({ front: ['src/features/forms/Filter.tsx'] });
  const deps = setup({ jira, github });

  await close('KAN-1', deps);

  assert.deepEqual(jira.issues['KAN-1'].state.prs.map(({ repo }) => repo), ['front']);
  assert.doesNotMatch(github.pulls[`${FRONT}#10`].body, /Va junto con/);
  assert.doesNotMatch(jira.commentsOn('KAN-1').at(-1), /primero el del back/);
});

test('close does not open the pull requests when the back changed the contract and the front did not', async () => {
  const jira = new FakeJira();
  approved(jira, { state: { programming: true } });
  jira.add('KAN-7', { status: 'En curso', labels: ['bot'], state: { subtasks: ['KAN-70'], queued: true } });
  jira.searchResults = [{ key: 'KAN-7' }];
  const github = branches({ back: ['src/a.cs', 'docs/contracts/openapi.json'] });
  const deps = setup({ jira, github });

  const result = await close('KAN-1', deps);

  assert.deepEqual(result, { halted: 'KAN-1' });
  assert.deepEqual(github.pulls, {});
  assert.equal(jira.issues['KAN-1'].status, 'En curso');
  assert.ok(jira.issues['KAN-1'].labels.includes('bot-trabado'));
  assert.equal(jira.issues['KAN-1'].state.halted, true);
  assert.match(jira.commentsOn('KAN-1').at(-1), /No abrí los PR: el back cambió el contrato \(docs\/contracts\/openapi\.json\)[\s\S]*Para el bot/);
  assert.deepEqual(deps.dispatcher.dispatches, [program('KAN-7')]);
});

test('a back change outside the contract opens only the back pull request', async () => {
  const jira = new FakeJira();
  approved(jira, { state: { programming: true } });
  const github = branches({ back: ['src/ArquitecturaBaseMultitenant.Infrastructure/Identity/OpenIddict/CertificateLoader.cs'] });
  const deps = setup({ jira, github });

  await close('KAN-1', deps);

  assert.deepEqual(jira.issues['KAN-1'].state.prs.map(({ repo }) => repo), ['back']);
  assert.equal(jira.issues['KAN-1'].status, 'En revisión');
});

test('subtasks that changed nothing leave no pull request and say so', async () => {
  const jira = new FakeJira();
  approved(jira, { state: { programming: true } });
  const github = new FakeGitHub();
  github.branches[`${BACK}:bot/KAN-1`] = 'backsha';
  const deps = setup({ jira, github });

  await close('KAN-1', deps);

  assert.deepEqual(jira.issues['KAN-1'].state.prs, []);
  assert.match(jira.commentsOn('KAN-1').at(-1), /sin cambios en el código: no hay PR que unir/);
});

test('pull request texts never carry a secret', async () => {
  const jira = new FakeJira();
  approved(jira, { state: { programming: true, title: 'Tope sk-ant-api03-abcdefghijkl', summary: 'usa ghs_abcdefghijklmnopqrstuvwxyz0123' } });
  const github = branches({ back: ['src/a.cs'] });
  const deps = setup({ jira, github });

  await close('KAN-1', deps);

  assert.doesNotMatch(`${github.pulls[`${BACK}#10`].title} ${github.pulls[`${BACK}#10`].body}`, /sk-ant|ghs_/);
});

test('a crash marks the subtask and the ticket so the queue moves on', async () => {
  const jira = new FakeJira();
  approved(jira, { state: { programming: true } });

  await reportCrash('KAN-1', 'subtarea', 'se acabó el tiempo', { jira, subtask: 'KAN-2' });

  assert.ok(jira.issues['KAN-2'].labels.includes('bot-trabado'));
  assert.match(jira.commentsOn('KAN-1').at(-1), /se cortó en «subtarea»: se acabó el tiempo/);
  assert.equal(jira.issues['KAN-1'].state.halted, true);
});

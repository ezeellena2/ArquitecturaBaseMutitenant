import { test } from 'node:test';
import assert from 'node:assert/strict';
import { JournalDispatcher, JournalJira, planPolicy, replay, subtaskPolicy } from '../lib/journal.mjs';
import { plan, workSubtask } from '../lib/steps.mjs';
import { FakeGitHub, FakeJira, fakeAgent, fakeGit, ok } from './fakes.mjs';

const back = { titulo: 'Tope del cuerpo del catálogo', repo: 'back', riesgo: false, descripcion: 'd', criterios: ['responde 413'] };
const planned = { estado: 'plan', explicacion: '', plan: 'Poner el tope.', titulo_publico: 'Tope del catálogo', resumen_publico: 'Rechaza cuerpos grandes.', subtareas: [back, { ...back, titulo: 'Tope de opciones en el validador' }] };
const program = { repo: 'ArquitecturaBaseMutitenant', workflow: 'bot-programar.yml', ref: 'main', inputs: { ticket: 'KAN-1' } };
const next = { op: 'dispatch', ...program };

function snapshotOf(jira, keys) {
  return {
    issues: Object.fromEntries(keys.map((key) => {
      const { state, type, ...issue } = jira.issues[key];
      return [key, structuredClone(issue)];
    })),
    states: { [keys[0]]: structuredClone(jira.issues[keys[0]].state) },
  };
}

test('a plan run with agents is noted and then applied with the real keys', async () => {
  const jira = new FakeJira();
  jira.add('KAN-1', { status: 'Para el bot' });
  const journal = new JournalJira(snapshotOf(jira, ['KAN-1']));

  await plan('KAN-1', { jira: journal, agent: fakeAgent([{ role: 'planner', result: ok(planned) }]), dirs: { back: '/b', front: '/f' }, log: () => {} });
  assert.equal(jira.comments.length, 0);
  assert.equal(jira.issues['KAN-1'].status, 'Para el bot');

  const result = await replay(JSON.parse(JSON.stringify(journal.ops)), { jira, dispatcher: new FakeGitHub() }, planPolicy({ ticket: 'KAN-1', subtasks: [] }));

  assert.deepEqual(result.created, { 'KAN-NUEVA-1': 'KAN-900', 'KAN-NUEVA-2': 'KAN-901' });
  assert.equal(jira.issues['KAN-1'].status, 'Plan por aprobar');
  assert.deepEqual(jira.issues['KAN-1'].state.subtasks, ['KAN-900', 'KAN-901']);
  assert.match(jira.commentsOn('KAN-1')[0], /KAN-900 \[back\] Tope del cuerpo del catálogo[\s\S]*KAN-901 \[back\] Tope de opciones/);
  assert.doesNotMatch(jira.commentsOn('KAN-1')[0], /KAN-NUEVA/);
});

test('a subtask run with agents asks for the next run only through the journal', async () => {
  const jira = new FakeJira();
  jira.add('KAN-1', { status: 'En curso', labels: ['bot'], subtasks: ['KAN-2'], state: { subtasks: ['KAN-2'] } });
  jira.add('KAN-2', { parent: 'KAN-1', labels: ['bot', 'back'] });
  const journal = new JournalJira(snapshotOf(jira, ['KAN-1', 'KAN-2']));
  const agent = fakeAgent([
    { role: 'programmer', result: ok({ hecho: true, resumen: 'Listo.', tests: [], motivo: '' }) },
    { role: 'reviewer', result: ok({ errores: [], sugerencias: [], choques: [] }) },
    { role: 'verifier', result: ok({ ok: true, corrido: ['dotnet build'], fallas: [], ajenas: [] }) },
  ]);

  await workSubtask('KAN-1', 'KAN-2', { jira: journal, dispatcher: new JournalDispatcher(journal.ops), git: fakeGit(), agent, dirs: { back: '/b', front: '/f' }, log: () => {} });
  const dispatcher = new FakeGitHub();
  await replay(journal.ops, { jira, dispatcher }, subtaskPolicy({ ticket: 'KAN-1', subtask: 'KAN-2' }));

  assert.equal(jira.issues['KAN-2'].status, 'Finalizada');
  assert.equal(jira.issues['KAN-1'].state.costs.total, 3);
  assert.deepEqual(dispatcher.dispatches, [program]);
});

test('the step with agents cannot search Jira', async () => {
  await assert.rejects(new JournalJira({ issues: {} }).search('project = KAN'), /cannot search Jira/);
});

test('a subtask journal may not approve a plan, touch another ticket or ask for other runs', () => {
  const allowed = subtaskPolicy({ ticket: 'KAN-1', subtask: 'KAN-2' });

  assert.equal(allowed({ op: 'move', key: 'KAN-2', status: 'Finalizada' }), true);
  assert.equal(allowed({ op: 'move', key: 'KAN-1', status: 'En curso' }), false);
  assert.equal(allowed({ op: 'move', key: 'KAN-2', status: 'Plan por aprobar' }), false);
  assert.equal(allowed({ op: 'comment', key: 'KAN-7', text: 'x' }), false);
  assert.equal(allowed({ op: 'labels', key: 'KAN-2', add: ['bot-trabado'], remove: [] }), true);
  assert.equal(allowed({ op: 'labels', key: 'KAN-2', add: ['bot-piloto'], remove: [] }), false);
  assert.equal(allowed(next), true);
  assert.equal(subtaskPolicy({ ticket: 'KAN-1', subtask: 'KAN-2' })({ ...next, inputs: { ticket: 'KAN-9' } }), false);
  assert.equal(subtaskPolicy({ ticket: 'KAN-1', subtask: 'KAN-2' })({ ...next, workflow: 'ci.yml' }), false);
  assert.equal(subtaskPolicy({ ticket: 'KAN-1', subtask: 'KAN-2' })({ ...next, repo: 'ArquitecturaBaseMutitenantFront' }), false);
  assert.equal(allowed({ op: 'state', key: 'KAN-1', set: { programming: false }, addCosts: {} }), false);
  assert.equal(allowed({ op: 'state', key: 'KAN-1', set: { halted: true }, addCosts: { total: -5 } }), false);
  assert.equal(allowed({ op: 'create', parent: null, type: 'Error', summary: 's', description: 'd', labels: ['bot'] }), true);
  assert.equal(allowed({ op: 'create', parent: null, type: 'Error', summary: 's', description: 'd', labels: ['bot'] }), false);
});

test('a plan journal may not dispatch, start the work or create more than eight subtasks', () => {
  const allowed = planPolicy({ ticket: 'KAN-1', subtasks: ['KAN-2'] });
  const subtask = (n) => ({ op: 'create', placeholder: `KAN-NUEVA-${n}`, parent: 'KAN-1', type: 'Subtask', summary: 's', description: 'd', labels: ['bot', 'back'] });

  assert.equal(allowed({ op: 'move', key: 'KAN-1', status: 'Plan por aprobar' }), true);
  assert.equal(allowed({ op: 'move', key: 'KAN-1', status: 'En curso' }), false);
  assert.equal(allowed({ op: 'move', key: 'KAN-2', status: 'Finalizada' }), true);
  assert.equal(allowed({ op: 'labels', key: 'KAN-1', add: ['bot'], remove: ['bot-trabado'] }), true);
  assert.equal(allowed({ op: 'labels', key: 'KAN-1', add: ['bot-piloto'], remove: [] }), false);
  assert.equal(allowed(next), false);
  assert.equal(allowed({ ...subtask(1), parent: 'KAN-5' }), false);
  assert.equal(allowed({ ...subtask(1), placeholder: 'AB-NUEVA-1' }), false);
  for (let n = 1; n <= 8; n += 1) assert.equal(allowed(subtask(n)), true);
  assert.equal(allowed(subtask(9)), false);
});

test('a plan journal saves only a fresh plan with the subtasks it created', () => {
  const allowed = planPolicy({ ticket: 'KAN-1', subtasks: [] });
  allowed({ op: 'create', placeholder: 'KAN-NUEVA-1', parent: 'KAN-1', type: 'Subtask', summary: 's', description: 'd', labels: ['bot', 'back'] });
  const fresh = { title: 't', summary: 's', plan: 'p', subtasks: ['KAN-NUEVA-1'], programming: false, halted: false, queued: false, prs: [] };
  const state = (set) => ({ op: 'state', key: 'KAN-1', set, addCosts: { planner: 1, total: 1 } });

  assert.equal(allowed(state(fresh)), true);
  assert.equal(allowed(state({})), true);
  assert.equal(allowed(state({ ...fresh, subtasks: ['KAN-77'] })), false);
  assert.equal(allowed(state({ ...fresh, programming: true })), false);
  assert.equal(allowed(state({ ...fresh, prs: [{ repo: 'back', number: 1 }] })), false);
  assert.equal(allowed(state({ ...fresh, extra: 1 })), false);
});

test('a subtask journal asks for the next run only once', () => {
  const allowed = subtaskPolicy({ ticket: 'KAN-1', subtask: 'KAN-2' });

  assert.equal(allowed(next), true);
  assert.equal(allowed(next), false);
});

test('a journal with one refused operation applies nothing', async () => {
  const jira = new FakeJira();
  jira.add('KAN-1', { status: 'En curso' });
  jira.add('KAN-2', { parent: 'KAN-1' });
  const ops = [{ op: 'comment', key: 'KAN-2', text: 'hola' }, { op: 'move', key: 'KAN-1', status: 'Finalizada' }];

  await assert.rejects(replay(ops, { jira, dispatcher: new FakeGitHub() }, subtaskPolicy({ ticket: 'KAN-1', subtask: 'KAN-2' })), /1 operation\(s\) this step may not do: move/);
  assert.equal(jira.comments.length, 0);
  assert.equal(jira.issues['KAN-1'].status, 'En curso');
});

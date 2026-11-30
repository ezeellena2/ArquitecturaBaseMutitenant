import { test } from 'node:test';
import assert from 'node:assert/strict';
import { ISSUE_TYPE_IDS, STATUS, STATUS_IDS, assertConfigured, missingStatusIds } from '../config.mjs';
import { Jira } from '../lib/jira.mjs';
import { GitHub } from '../lib/github.mjs';

// Un fetch falso que responde por método y ruta, y guarda lo que se le pidió.
function fakeFetch(routes) {
  const calls = [];
  const fetch = async (url, options) => {
    const { pathname, search } = new URL(url);
    calls.push({ method: options.method, path: pathname + search, body: options.body ? JSON.parse(options.body) : undefined, headers: options.headers });
    const route = routes[`${options.method} ${pathname}`];
    if (!route) return new Response('not found', { status: 404 });
    const { status = 200, body = null } = typeof route === 'function' ? route(options) : route;
    return new Response(body === null ? null : JSON.stringify(body), { status });
  };
  return { fetch, calls };
}

const jira = (routes) => {
  const fake = fakeFetch(routes);
  return { client: new Jira({ baseUrl: 'https://sitio.atlassian.net/', email: 'bot@example.com', token: 'secreto', fetch: fake.fetch }), calls: fake.calls };
};
const at = (status) => ({ body: { fields: { status } } });

test('the ids of KAN are the ones read with the Atlassian connector, and a missing one is named', () => {
  assert.deepEqual(
    [STATUS.todo, STATUS.forBot, STATUS.planReview, STATUS.inProgress, STATUS.inReview, STATUS.done].map((name) => STATUS_IDS[name]),
    ['10000', '10011', '10012', '3', '10002', '10001'],
  );
  assert.deepEqual(ISSUE_TYPE_IDS, { Subtask: '10002', Error: '10006' });
  assert.deepEqual(missingStatusIds({ Uno: '10000', Dos: null, Tres: 'x', Cuatro: '3' }), ['Dos', 'Tres']);
  assert.deepEqual(missingStatusIds(), []);
  assert.doesNotThrow(() => assertConfigured());
});

test('no step starts while a status has no id, and the message says which ones', () => {
  assert.throws(() => assertConfigured({ 'Para el bot': null, 'Plan por aprobar': '', 'En curso': '3' }), /los ids de Jira de «Para el bot» y «Plan por aprobar»/);
  assert.doesNotThrow(() => assertConfigured({ 'En curso': '3' }));
});

test('Jira moves an issue through the transition that reaches the target status', async () => {
  const { client, calls } = jira({
    'GET /rest/api/2/issue/KAN-1': at({ id: '10000', name: 'Tareas por hacer' }),
    'GET /rest/api/2/issue/KAN-1/transitions': { body: { transitions: [{ id: '11', to: { id: '10000', name: 'Tareas por hacer' } }, { id: '21', to: { id: '3', name: 'En curso' } }] } },
    'POST /rest/api/2/issue/KAN-1/transitions': { status: 204 },
  });

  await client.moveTo('KAN-1', 'En curso');

  assert.deepEqual(calls[2].body, { transition: { id: '21' } });
  assert.equal(calls[2].headers.Authorization, `Basic ${Buffer.from('bot@example.com:secreto').toString('base64')}`);
});

test('Jira moves by id when the account sees the statuses in another language', async () => {
  const { client, calls } = jira({
    'GET /rest/api/2/issue/KAN-1': at({ id: '3', name: 'In Progress' }),
    'GET /rest/api/2/issue/KAN-1/transitions': { body: { transitions: [{ id: '31', to: { id: '10002', name: 'In Review' } }] } },
    'POST /rest/api/2/issue/KAN-1/transitions': { status: 204 },
  });

  await client.moveTo('KAN-1', 'En revisión');

  assert.deepEqual(calls[2].body, { transition: { id: '31' } });
});

test('Jira does nothing when the issue is already where it should go', async () => {
  const { client, calls } = jira({ 'GET /rest/api/2/issue/KAN-1': at({ id: '10001', name: 'Done' }) });

  await client.moveTo('KAN-1', 'Finalizada');

  assert.equal(calls.length, 1);
});

test('Jira fails clearly when the status cannot be reached', async () => {
  const { client } = jira({
    'GET /rest/api/2/issue/KAN-1': at({ id: '3', name: 'En curso' }),
    'GET /rest/api/2/issue/KAN-1/transitions': { body: { transitions: [] } },
  });

  await assert.rejects(client.moveTo('KAN-1', 'Finalizada'), /KAN-1 has no transition to "Finalizada"/);
});

test('Jira comments carry the mark of the bot and are redacted before they leave', async () => {
  const { client, calls } = jira({ 'POST /rest/api/2/issue/KAN-1/comment': { status: 201, body: {} } });

  await client.comment('KAN-1', 'listo con sk-ant-api03-abcdefghijk');

  assert.equal(calls[0].body.body, '[Bot de desarrollo] listo con [oculto]');
});

test('Jira creates a subtask by the id of its type, under its parent and with its labels', async () => {
  const { client, calls } = jira({ 'POST /rest/api/2/issue': { status: 201, body: { key: 'KAN-7' } } });

  const key = await client.create({ parent: 'KAN-1', type: 'Subtask', summary: 'Tope del cuerpo', description: 'd', labels: ['bot', 'back'] });

  assert.equal(key, 'KAN-7');
  assert.deepEqual(calls[0].body.fields, { project: { key: 'KAN' }, issuetype: { id: '10002' }, summary: 'Tope del cuerpo', description: 'd', labels: ['bot', 'back'], parent: { key: 'KAN-1' } });
});

test('Jira creates an Error by the id of its type', async () => {
  const { client, calls } = jira({ 'POST /rest/api/2/issue': { status: 201, body: { key: 'KAN-8' } } });

  await client.create({ type: 'Error', summary: 'Falla también en main', description: 'd', labels: ['bot'] });

  assert.deepEqual(calls[0].body.fields.issuetype, { id: '10006' });
  assert.equal(calls[0].body.fields.parent, undefined);
});

test('Jira reads an issue with its status in the names of the board, and changes its labels', async () => {
  const { client, calls } = jira({
    'GET /rest/api/2/issue/KAN-1': { body: { key: 'KAN-1', fields: { project: { key: 'KAN' }, summary: 'Tope', description: null, status: { id: '10002', name: 'In Review' }, labels: ['bot'], subtasks: [{ key: 'KAN-2' }], comment: { comments: [{ author: { displayName: 'Eze' }, body: 'dale', created: '2026-11-29' }] } } } },
    'PUT /rest/api/2/issue/KAN-1': { status: 204 },
  });

  const issue = await client.issue('KAN-1');
  await client.labels('KAN-1', { add: ['bot-trabado'], remove: ['bot-pregunta'] });

  assert.deepEqual(issue, { key: 'KAN-1', project: 'KAN', summary: 'Tope', description: '', status: 'En revisión', labels: ['bot'], parent: null, subtasks: ['KAN-2'], comments: [{ author: 'Eze', body: 'dale', created: '2026-11-29' }] });
  assert.deepEqual(calls[1].body, { update: { labels: [{ add: 'bot-trabado' }, { remove: 'bot-pregunta' }] } });
});

test('Jira reads a ticket under an epic as a main ticket, and a subtask with its ticket as parent', async () => {
  const { client, calls } = jira({
    'GET /rest/api/2/issue/KAN-88': { body: { key: 'KAN-88', fields: { project: { key: 'KAN' }, issuetype: { id: '10003', subtask: false }, parent: { key: 'KAN-7' }, status: { id: '10000' } } } },
    'GET /rest/api/2/issue/KAN-90': { body: { key: 'KAN-90', fields: { project: { key: 'KAN' }, issuetype: { id: '10002', subtask: true }, parent: { key: 'KAN-88' }, status: { id: '10000' } } } },
  });

  const ticket = await client.issue('KAN-88');
  const subtask = await client.issue('KAN-90');

  assert.equal(ticket.parent, null);
  assert.equal(subtask.parent, 'KAN-88');
  assert.match(calls[0].path, /fields=[^&]*issuetype/);
});

test('Jira keeps the bot state in an issue property, reads a missing one as empty and adds up costs', async () => {
  let stored = null;
  const { client, calls } = jira({
    'GET /rest/api/2/issue/KAN-1/properties/kan-bot': () => (stored ? { body: { key: 'kan-bot', value: stored } } : { status: 404 }),
    'PUT /rest/api/2/issue/KAN-1/properties/kan-bot': (options) => {
      stored = JSON.parse(options.body);
      return { status: 200 };
    },
  });

  assert.equal(await client.state('KAN-1'), null);
  await client.updateState('KAN-1', { set: { subtasks: ['KAN-2'] }, addCosts: { planner: 1, total: 1 } });
  await client.updateState('KAN-1', { set: { halted: true }, addCosts: { programmer: 2, total: 2 } });

  assert.deepEqual(stored, { subtasks: ['KAN-2'], halted: true, costs: { planner: 1, programmer: 2, total: 3 } });
  assert.equal(calls.filter((call) => call.method === 'PUT').length, 2);
});

test('GitHub reuses the open pull request of a branch', async () => {
  const fake = fakeFetch({ 'GET /repos/ezeellena2/ArquitecturaBaseMutitenant/pulls': { body: [{ number: 4, html_url: 'u' }] } });
  const client = new GitHub({ token: 't', fetch: fake.fetch });

  const pr = await client.openPullRequest('ArquitecturaBaseMutitenant', { head: 'bot/KAN-1', title: 'x', body: 'y' });

  assert.equal(pr.number, 4);
  assert.equal(fake.calls.length, 1);
  assert.match(fake.calls[0].path, /head=ezeellena2:bot\/KAN-1/);
});

test('GitHub opens a pull request to main when there is none', async () => {
  const fake = fakeFetch({
    'GET /repos/ezeellena2/ArquitecturaBaseMutitenantFront/pulls': { body: [] },
    'POST /repos/ezeellena2/ArquitecturaBaseMutitenantFront/pulls': { status: 201, body: { number: 9 } },
  });
  const client = new GitHub({ token: 't', fetch: fake.fetch });

  await client.openPullRequest('ArquitecturaBaseMutitenantFront', { head: 'bot/KAN-1', title: 'KAN-1 · Tope', body: 'b' });

  assert.deepEqual(fake.calls[1].body, { head: 'bot/KAN-1', base: 'main', title: 'KAN-1 · Tope', body: 'b' });
});

test('GitHub dispatches a workflow with its inputs and compares a branch with main', async () => {
  const fake = fakeFetch({
    'POST /repos/ezeellena2/ArquitecturaBaseMutitenant/actions/workflows/bot-programar.yml/dispatches': { status: 204 },
    'GET /repos/ezeellena2/ArquitecturaBaseMutitenant/compare/main...bot/KAN-1': { body: { ahead_by: 2, files: [{ filename: 'docs/contracts/openapi.json' }, { filename: 'src/a.cs' }] } },
  });
  const client = new GitHub({ token: 't', fetch: fake.fetch });

  await client.dispatch('ArquitecturaBaseMutitenant', 'bot-programar.yml', 'main', { ticket: 'KAN-1' });
  const comparison = await client.compare('ArquitecturaBaseMutitenant', 'bot/KAN-1');

  assert.deepEqual(fake.calls[0].body, { ref: 'main', inputs: { ticket: 'KAN-1' } });
  assert.deepEqual(comparison, { ahead: 2, files: ['docs/contracts/openapi.json', 'src/a.cs'] });
});

test('GitHub reads a missing branch as null and fails clearly without a token', async () => {
  const client = new GitHub({ token: 't', fetch: fakeFetch({}).fetch });

  assert.equal(await client.branchSha('ArquitecturaBaseMutitenant', 'bot/KAN-1'), null);
  assert.throws(() => new GitHub({ token: '' }), /needs a token/);
});

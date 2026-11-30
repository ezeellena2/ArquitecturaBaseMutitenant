// Lo que los workflows del bot tienen que cumplir para que ningún agente quede junto a una credencial (ADR 0073). Se lee
// el texto de cada YAML: alcanza para las reglas, y no suma dependencias.

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const workflow = (name) => readFileSync(new URL(`../../workflows/${name}`, import.meta.url), 'utf8');
const BOT_WORKFLOWS = ['bot-planificar.yml', 'bot-programar.yml', 'bot-pruebas.yml'];

// Las líneas de un trabajo: desde `  <nombre>:` hasta el próximo trabajo o el final.
function job(text, name) {
  const lines = text.split(/\r?\n/);
  const start = lines.findIndex((line) => line === `  ${name}:`);
  assert.ok(start >= 0, `falta el trabajo ${name}`);
  const end = lines.findIndex((line, index) => index > start && /^ {2}[a-z][\w-]*:$/.test(line));
  return lines.slice(start, end < 0 ? undefined : end).join('\n');
}

// Los pasos de un trabajo, cada uno con sus líneas.
const steps = (text) => text.split(/\n(?= {6}- )/).slice(1);
const secrets = (text) => [...new Set([...text.matchAll(/secrets\.(\w+)/g)].map((match) => match[1]))].sort();

test('the job where the agents of a subtask run names no secret but the Claude token', () => {
  const work = job(workflow('bot-programar.yml'), 'trabajar');

  assert.deepEqual(secrets(work), ['BOT_CLAUDE_TOKEN']);
  assert.doesNotMatch(work, /JIRA_|BOT_APP_|create-github-app-token|GITHUB_TOKEN|github\.token/);
});

test('in the planning job, the step with the agent has only the Claude token and Jira is in the other steps', () => {
  const planning = steps(job(workflow('bot-planificar.yml'), 'planificar'));
  const agent = planning.find((step) => step.includes('bot.mjs planificar'));

  assert.deepEqual(secrets(agent), ['BOT_CLAUDE_TOKEN']);
  for (const step of planning.filter((other) => other !== agent)) assert.ok(!secrets(step).includes('BOT_CLAUDE_TOKEN'), step);
});

test('the bot never writes with the GITHUB_TOKEN, and every checkout leaves no credential behind', () => {
  for (const name of BOT_WORKFLOWS) {
    const text = workflow(name);
    assert.doesNotMatch(text, /GITHUB_TOKEN|github\.token/, name);
    assert.match(text, /^permissions:\n {2}contents: read$/m, name);
    for (const step of text.split(/\n(?= {6}- )/).filter((part) => part.includes('actions/checkout@'))) {
      assert.match(step, /persist-credentials: false/, `${name}: ${step.trim().split('\n')[0]}`);
    }
  }
});

test('every action is pinned to a commit, as in ci.yml', () => {
  for (const name of BOT_WORKFLOWS) {
    for (const [, action] of workflow(name).matchAll(/uses: (\S+)/g)) assert.match(action, /^actions\/[\w-]+@[0-9a-f]{40}$/, `${name}: ${action}`);
  }
});

test('the inputs reach the scripts through the environment, never pasted into a command', () => {
  for (const name of BOT_WORKFLOWS) {
    for (const line of workflow(name).split(/\r?\n/).filter((text) => /^\s+run: /.test(text))) assert.doesNotMatch(line, /\$\{\{/, `${name}: ${line.trim()}`);
  }
});

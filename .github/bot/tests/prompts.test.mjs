import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { fill, prompt } from '../lib/prompts.mjs';
import { ROLES } from '../config.mjs';

test('fill replaces each field and fails on a missing one', () => {
  assert.equal(fill('Hola {{nombre}}, ticket {{ticket}}.', { nombre: 'bot', ticket: 'KAN-1' }), 'Hola bot, ticket KAN-1.');
  assert.throws(() => fill('{{falta}}', {}), /Missing prompt field: falta/);
});

test('a value is inserted as is, without filling fields inside it', () => {
  assert.equal(fill('{{descripcion}}', { descripcion: 'usa {{ticket}} literal' }), 'usa {{ticket}} literal');
});

const data = {
  ticket: 'KAN-1', titulo: 't', descripcion: 'd', comentarios: 'c', subtareas: 's', subtarea: 'KAN-2', repo: 'ArquitecturaBaseMutitenantFront',
  rama: 'bot/KAN-1', base: 'abc', plan: 'p', nivel: 'liviano', vuelta: 1, pendientes: '- x',
};

test('every role has a prompt that fills with the data the orchestrator gives it', () => {
  for (const role of Object.keys(ROLES)) {
    const text = prompt(role, data);
    assert.doesNotMatch(text, /\{\{/, role);
    assert.match(text, /esquema pedido/, role);
    assert.match(text, /GitHub Actions/, role);
    assert.doesNotMatch(text, /ArquitecturaBase(Front)?\b|AB-\d/, role);
  }
});

test('the agents that commit add the Jira line of the ticket', () => {
  for (const role of ['programmer', 'fixer']) assert.match(prompt(role, data), /`Jira: KAN-1`/, role);
});

// Los pedidos nombran archivos del repo: si uno se mueve, el agente buscaría algo que no está.
test('the files the prompts name exist in the repo', () => {
  const root = fileURLToPath(new URL('../../../', import.meta.url));
  for (const file of ['AGENTS.md', 'docs/guides/conducir-una-etapa.md', 'ArquitecturaBaseMultitenant.slnx', 'docs/contracts/openapi.json']) {
    assert.ok(existsSync(`${root}${file}`), file);
  }
});

import test from 'node:test';
import assert from 'node:assert/strict';
import { convert, rewriteLink } from './build.mjs';

test('el título sale del primer # y va al frontmatter', () => {
  const out = convert('# Guardado: una sola forma\n\nTexto.', 'rules/guardado.md');
  assert.match(out, /^---\ntitle: "Guardado: una sola forma"\n---\n\nTexto\.$/);
});

test('escapa < y llaves fuera del código, y deja el código intacto', () => {
  const out = convert('# T\n\nI<X>Service y {{1}} pero `I<X>Service {x}`\n\n```cs\nif (a < b) { }\n```', 'rules/a.md');
  assert.ok(out.includes('I&lt;X>Service y &#123;&#123;1&#125;&#125; pero `I<X>Service {x}`'));
  assert.ok(out.includes('if (a < b) { }'));
});

test('en una tabla escapa celda por celda aunque un | corte el código', () => {
  const out = convert('# T\n\n| a | `{title:string|null}` |', 'features/a.md');
  assert.ok(out.includes('`&#123;title:string|null&#125;`'));
});

test('los links a docs publicados van a la web y los demás a GitHub', () => {
  assert.equal(rewriteLink('../rules/guardado.md#como', 'features/roles.md'), '/rules/guardado#como');
  assert.equal(rewriteLink('README.md', 'decisions/0060-x.md'), '/decisions/index');
  assert.equal(rewriteLink('../plans/x.md', 'rules/a.md'), 'https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/x.md');
  assert.equal(rewriteLink('../../AGENTS.md', 'rules/a.md'), 'https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md');
  assert.equal(rewriteLink('https://x.com', 'rules/a.md'), 'https://x.com');
});

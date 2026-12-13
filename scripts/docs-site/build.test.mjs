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
  assert.equal(rewriteLink('../manual/identidad/index.mdx', 'rules/a.md'), '/manual/identidad/index');
});

test('el manual arma un grupo por área, ordenado por ordenArea y orden', async () => {
  const fs = await import('node:fs');
  const os = await import('node:os');
  const path = await import('node:path');
  const { manualGroups } = await import('./build.mjs');
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'manual-'));
  const write = (rel, text) => { fs.mkdirSync(path.dirname(path.join(root, rel)), { recursive: true }); fs.writeFileSync(path.join(root, rel), text); };
  write('manual/b/index.mdx', '---\ntitle: "Área B"\nordenArea: 1\norden: 0\n---\n');
  write('manual/b/dos.mdx', '---\ntitle: "Dos"\norden: 2\n---\n');
  write('manual/b/uno.mdx', '---\ntitle: "Uno"\norden: 1\n---\n');
  write('manual/a/index.mdx', '---\ntitle: "Área A"\nordenArea: 2\norden: 0\n---\n');
  assert.deepEqual(manualGroups(root), [
    { group: 'Área B', pages: ['manual/b/index', 'manual/b/uno', 'manual/b/dos'] },
    { group: 'Área A', pages: ['manual/a/index'] },
  ]);
  fs.rmSync(root, { recursive: true, force: true });
});

test('la regla de una ficha va en un recuadro', () => {
  const out = convert('# Guardado\n\n**Regla:** se guarda con `X`.\n', 'rules/guardado.md');
  assert.match(out, /<Info>\n\*\*Regla:\*\* se guarda con `X`\.\n<\/Info>/);
});

test('la portada de reglas arma el menú por grupo y falla si una ficha queda afuera', async () => {
  const fs = await import('node:fs');
  const os = await import('node:os');
  const path = await import('node:path');
  const { indexGroups } = await import('./build.mjs');
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'rules-'));
  fs.mkdirSync(path.join(root, 'rules'));
  for (const f of ['guardado', 'cache', 'logs']) fs.writeFileSync(path.join(root, 'rules', `${f}.md`), '# x\n');
  fs.writeFileSync(path.join(root, 'rules', 'README.md'), '# Reglas\n\n## Datos\n\n| a | [guardado](guardado.md) |\n| b | [cache](cache.md) |\n\n## Código\n\n| c | [logs](logs.md) |\n');
  assert.deepEqual(indexGroups('rules', root), [
    { group: 'Datos', pages: ['rules/guardado', 'rules/cache'] },
    { group: 'Código', pages: ['rules/logs'] },
  ]);
  fs.writeFileSync(path.join(root, 'rules', 'tests.md'), '# x\n');
  assert.throws(() => indexGroups('rules', root), /no enlaza: rules\/tests/);
  fs.rmSync(root, { recursive: true, force: true });
});

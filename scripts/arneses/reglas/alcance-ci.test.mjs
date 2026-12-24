import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { soloManual } from './alcance-ci.mjs';

const mdx = 'docs/manual/asistente/preguntar.mdx';
const foto = 'docs/manual/asistente/img/preguntar.jpg';
const cambio = (ruta, modo = '100644 100644', estado = 'M') =>
  ':' + modo + ' 1234567 89abcde ' + estado + '\0' + ruta + '\0';

test('solo páginas y fotos del manual, también altas y bajas', () => {
  assert.ok(soloManual(cambio(mdx) + cambio(foto)));
  assert.ok(soloManual(cambio(mdx, '000000 100644', 'A') + cambio(foto, '100644 000000', 'D')));
});

test('una ruta fuera del manual, dudosa o de otro tipo exige la corrida completa', () => {
  for (const ruta of ['docs/manuales/a.mdx', 'docs/contracts/openapi.json', 'docs/manual/x.mjs',
    'tests/a.jpg', 'docs/manual/x\n.mdx', 'docs/manual/../x.mdx', '.github/workflows/ci.yml',
    'docs/plans/a.mdx', 'src/a.cs', 'docs/manual/a.mdx.cs', 'docs/manual/a.svg']) {
    assert.equal(soloManual(cambio(foto) + cambio(ruta)), false, ruta);
  }
  for (const diff of ['', cambio(mdx).slice(0, -1), cambio(mdx, '100644 120000', 'T'),
    cambio(foto, '100755 100755'), cambio(mdx, '100644 100644', 'R100') + foto + '\0',
    cambio(mdx).repeat(301) + cambio('src/Api.cs')]) assert.equal(soloManual(diff), false);
});

test('el CI exige comparar ambos lados, comprobar la base y distinguir una omisión de un fallo', () => {
  const ci = readFileSync(new URL('../../../.github/workflows/ci.yml', import.meta.url), 'utf8');
  assert.match(ci, /github\.event\.pull_request\.base\.sha \|\| github\.event\.before/);
  assert.match(ci, /actions\/workflows\/ci.yml\/runs.*head_sha=/);
  assert.match(ci, /needs: \[alcance, formato, compilar, integracion\]/);
  assert.match(ci, /manual:success:skipped:skipped:skipped/);
  assert.match(ci, /completo:success:success:success:success/);
  assert.match(ci, /needs\.integracion\.result/);
});

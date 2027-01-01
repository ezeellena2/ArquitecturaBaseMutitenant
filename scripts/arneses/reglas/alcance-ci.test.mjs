import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { decidir, formatoDe, resumenDe, soloManual } from './alcance-ci.mjs';

const mdx = 'docs/manual/asistente/preguntar.mdx';
const foto = 'docs/manual/asistente/img/preguntar.jpg';
const cambio = (ruta, modo = '100644 100644', estado = 'M') =>
  ':' + modo + ' 1234567 89abcde ' + estado + '\0' + ruta + '\0';

test('solo páginas y fotos del manual, también altas y bajas', () => {
  assert.ok(soloManual(cambio(mdx) + cambio(foto)));
  assert.ok(soloManual(cambio(mdx, '000000 100644', 'A') + cambio(foto, '100644 000000', 'D')));
});

test('una ruta fuera del manual, dudosa o de otro tipo no es un cambio de manual', () => {
  for (const ruta of ['docs/manuales/a.mdx', 'docs/contracts/openapi.json', 'docs/manual/x.mjs',
    'tests/a.jpg', 'docs/manual/x\n.mdx', 'docs/manual/../x.mdx', '.github/workflows/ci.yml',
    'docs/plans/almacenamiento/10-historicos/plan.md', 'docs/rules/ciclo-de-vida.md',
    'tests/ArquitecturaBaseMultitenant.ArchitectureTests/TableRetention.txt', 'docs/plans/a.mdx', 'src/a.cs', 'docs/manual/a.mdx.cs', 'docs/manual/a.svg']) {
    assert.equal(soloManual(cambio(foto) + cambio(ruta)), false, ruta);
  }
  for (const diff of ['', cambio(mdx).slice(0, -1), cambio(mdx, '100644 120000', 'T'),
    cambio(foto, '100755 100755'), cambio(mdx, '100644 100644', 'R100') + foto + '\0',
    cambio(mdx).repeat(301) + cambio('src/Api.cs')]) assert.equal(soloManual(diff), false);
});

const sha = (letra) => letra.repeat(40);
const REPO = 'ezeellena2/ArquitecturaBaseMutitenant';
const ARBOL = sha('c');
const corridaDelPr = {
  event: 'pull_request', status: 'completed', conclusion: 'success', path: '.github/workflows/ci.yml',
  html_url: 'https://github.com/x/actions/runs/7', repository: { full_name: REPO }, head_repository: { full_name: REPO },
};
const verificado = { name: `verificado-${ARBOL}`, expired: false, workflow_run: { id: 7, repository_id: 1, head_repository_id: 1 } };
const rojo = (estado) => [{ number: 3, title: 'main en rojo', user: { login: 'github-actions[bot]' }, body: `x <!-- tocado:${JSON.stringify(estado)} -->` }];

function github({ issues = [], artifacts = [], corrida = corridaDelPr, main = 'success', completa = [], falla } = {}) {
  return async (ruta) => {
    if (falla?.test(ruta)) throw new Error('GitHub respondió 500');
    if (ruta.startsWith('issues')) return issues;
    if (ruta.startsWith('actions/artifacts')) return { artifacts };
    if (ruta.startsWith('actions/runs/')) return corrida;
    if (ruta.includes('event=push')) return { workflow_runs: [{ conclusion: main }] };
    return { workflow_runs: completa };
  };
}
const repo = (diff, esAncestro = true) => ({ diff: async () => diff, esAncestro: async () => esAncestro });
const push = { evento: 'push', repo: REPO, sha: sha('a'), arbol: ARBOL, antes: sha('b') };
const pr = { ...push, evento: 'pull_request', padre: sha('d') };
const tipo = async (...args) => (await decidir(...args)).tipo;

test('de noche y a mano corre todo; de noche, solo si main cambió desde la última pasada en verde', async () => {
  assert.equal(await tipo({ ...push, evento: 'workflow_dispatch' }, repo(''), github()), 'completo');
  assert.equal(await tipo({ ...push, evento: 'schedule' }, repo(''), github()), 'completo');
  assert.equal(await tipo({ ...push, evento: 'schedule' }, repo(''), github({ completa: [{ head_sha: push.sha, html_url: 'u' }] })), 'hecho');
  assert.equal(await tipo({ ...push, evento: 'schedule' }, repo(''), github({ falla: /runs/ })), 'completo');
});

test('un PR prueba lo que cambia contra la punta de main con la que se integra', async () => {
  const d = await decidir(pr, repo(cambio('src/a.cs')), github());
  assert.deepEqual([d.tipo, d.base, d.corto], ['cambio', pr.padre, true]);
  assert.equal(await tipo(pr, repo(cambio(mdx)), github()), 'manual');
  assert.equal(await tipo(pr, repo(cambio(mdx)), github({ main: 'failure' })), 'cambio');
});

test('main no repite un contenido que ya pasó en su PR', async () => {
  const d = await decidir(push, repo(cambio('src/a.cs')), github({ artifacts: [verificado] }));
  assert.deepEqual([d.tipo, d.enlace], ['repetido', corridaDelPr.html_url]);
});

test('ante cualquier duda sobre esa corrida, main prueba el cambio', async () => {
  const dudas = [
    { artifacts: [] },
    { artifacts: [{ ...verificado, expired: true }] },
    { artifacts: [{ ...verificado, name: `verificado-${sha('e')}` }] },
    { artifacts: [{ ...verificado, workflow_run: { id: 7, repository_id: 1, head_repository_id: 2 } }] },
    ...[{ event: 'push' }, { status: 'in_progress' }, { conclusion: 'failure' }, { path: '.github/workflows/otro.yml' },
      { head_repository: { full_name: 'otra/ArquitecturaBaseMutitenant' } }, { head_repository: null }]
      .map((x) => ({ artifacts: [verificado], corrida: { ...corridaDelPr, ...x } })),
    { artifacts: [verificado], falla: /artifacts/ },
    { artifacts: [verificado], falla: /issues/ },
  ];
  for (const duda of dudas) {
    const d = await decidir(push, repo(cambio('src/a.cs')), github(duda));
    assert.deepEqual([d.tipo, d.base], ['cambio', push.antes], JSON.stringify(duda));
  }
});

test('con main en rojo prueba todo desde el último verde y no saltea nada', async () => {
  const issues = rojo({ base: sha('f'), completo: false });
  const d = await decidir(push, repo(cambio(mdx)), github({ issues, artifacts: [verificado] }));
  assert.deepEqual([d.tipo, d.base, d.corto], ['cambio', sha('f'), false], 'lo que dejó main en rojo se vuelve a probar entero');
  assert.equal(await tipo(push, repo('', false), github({ issues })), 'completo');
  // Un aviso que abrió otra persona no cambia nada.
  const ajeno = issues.map((i) => ({ ...i, user: { login: 'alguien' } }));
  assert.equal(await tipo(push, repo(cambio('src/a.cs')), github({ issues: ajeno, artifacts: [verificado] })), 'repetido');
  // Si falló la pasada de la noche, un PR ya probado no se repite: el aviso espera otra pasada completa.
  assert.equal(await tipo(push, repo(''), github({ issues: rojo({ base: null, completo: true }), artifacts: [verificado] })), 'repetido');
});

test('sin saber contra qué comparar corre todo', async () => {
  assert.equal(await tipo({ ...push, antes: '0'.repeat(40) }, repo(''), github()), 'completo');
  assert.equal(await tipo(push, { ...repo(''), diff: async () => { throw new Error('bad object'); } }, github()), 'completo');
});

test('el formato mira los .cs tocados, o toda la solución si cambió su regla', () => {
  assert.equal(formatoDe('cambio', [{ ruta: 'src/a.cs', estado: 'M' }, { ruta: 'src/b.cs', estado: 'D' }, { ruta: 'x.md', estado: 'A' }]), 'src/a.cs');
  assert.equal(formatoDe('cambio', [{ ruta: 'x.md', estado: 'A' }]), 'nada');
  assert.equal(formatoDe('cambio', [{ ruta: '.editorconfig', estado: 'M' }]), '');
  assert.equal(formatoDe('completo', [{ ruta: 'x.md', estado: 'A' }]), '');
});

test('el resumen dice qué se prueba y por qué', () => {
  assert.match(resumenDe({ tipo: 'repetido', motivo: 'el mismo contenido ya pasó en el PR', enlace: 'https://x' }), /ya se probó.*\[Ver esa corrida\]\(https:\/\/x\)/);
  const seleccion = { todo: false, clases: new Map([['Legal.LegalCacheTests', { motivo: 'nombra LegalService' }]]) };
  const texto = resumenDe({ tipo: 'cambio', motivo: 'lo que cambia el PR' }, seleccion, [{ parte: 1, de: 1, clases: 1, segundos: 6 }]);
  assert.match(texto, /\| 1 de 1 \| 1 \| 6 \|/);
  assert.match(texto, /LegalCacheTests`: nombra LegalService/);
  assert.doesNotMatch(texto, /pasada completa/);

  // Con el recorte al subir, dice cuántas quedaron afuera y cuáles.
  const corto = resumenDe({ tipo: 'cambio', motivo: 'lo que cambia el PR' }, { ...seleccion, todo: true, motivoTodo: 'el cambio toca casi todas las áreas' },
    [{ parte: 1, de: 1, clases: 1, segundos: 6 }], [{ nombre: 'Organization.RolesTests', motivo: 'corre todo' }]);
  assert.match(corto, /1 clases? quedan? para la pasada completa/);
  assert.match(corto, /`Organization\.RolesTests`/);
  assert.doesNotMatch(corto, /Corre toda la integración/);
});

test('el CI usa esta decisión en todos los trabajos', () => {
  const ci = readFileSync(new URL('../../../.github/workflows/ci.yml', import.meta.url), 'utf8').replaceAll('\r\n', '\n');
  assert.match(ci, /run: node scripts\/arneses\/reglas\/alcance-ci\.mjs/);
  assert.match(ci, /  schedule:\n[\s\S]*?- cron: /);
  assert.match(ci, /  workflow_dispatch:\n/);
  assert.match(ci, /include: \$\{\{ fromJSON\(needs\.alcance\.outputs\.partes\) \}\}/);
  assert.match(ci, /needs: \[alcance, formato, compilar, arquitectura, integracion\]\n    if: always\(\)/);
  assert.match(ci, /PARTES: \$\{\{ needs\.alcance\.outputs\.cuantas \}\}[\s\S]*?INTEGRACION: \$\{\{ needs\.integracion\.result \}\}\n        run: node scripts\/tocado\/final\.mjs/);
  // Las reglas de ciclo de vida se aplican al diff, al catálogo de preguntas y al modelo EF.
  assert.ok(ci.includes('node scripts/arneses/reglas/cambio.mjs --desde "$BASE"'));
  assert.ok(ci.includes('"scripts/arneses/**/*.test.mjs"'));
  assert.ok(ci.includes('dotnet test --project tests/ArquitecturaBaseMultitenant.ArchitectureTests/'));
  // La lista de pruebas no entra en una variable de entorno, así que nadie pasa todos los datos de los trabajos juntos.
  assert.doesNotMatch(ci, /toJSON\(needs\)/);
  // Un PR sobre la rama de otro PR probó solo su parte: no puede dar por probado lo que llega a main.
  assert.match(ci, /if: github\.event_name == 'pull_request' && github\.event\.pull_request\.base\.ref == 'main' && github\.event\.pull_request\.head\.repo\.full_name == github\.repository/);
  assert.match(ci, /name: verificado-\$\{\{ needs\.alcance\.outputs\.arbol \}\}/);
  // Cada trabajo que puede fallar explica cómo repetirlo en la PC.
  assert.equal(ci.match(/run: node scripts\/tocado\/reproducir\.mjs/g).length, 4);
});

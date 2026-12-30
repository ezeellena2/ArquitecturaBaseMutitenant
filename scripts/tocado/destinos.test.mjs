import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { leerClases } from './clases.mjs';
import { COMUN, MIGRACION, SIEMPRE, destinoDe } from './destinos.mjs';

const raiz = join(dirname(fileURLToPath(import.meta.url)), '../..');
const src = 'src/ArquitecturaBaseMultitenant.';
const { clases } = leerClases(raiz);
const existe = (area) => [...clases.keys()].some((c) => c === area || c.startsWith(`${area}.`));
const archivos = execFileSync('git', ['ls-files', '--cached', '--others', '--exclude-standard', '-z', 'src'], { cwd: raiz, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 })
  .split('\0').filter(Boolean);

test('toda carpeta de src tiene un destino, y las pruebas de ese destino existen', () => {
  assert.ok(archivos.length > 1000);
  const sinDestino = new Set();
  const areas = new Set();
  for (const ruta of archivos) {
    const destino = destinoDe(ruta);
    if (destino.conocido === false) sinDestino.add(dirname(ruta));
    for (const area of destino.areas) areas.add(area);
  }
  assert.deepEqual([...sinDestino], [], 'Agregá estas carpetas a TEMAS o a COMUNES en scripts/tocado/destinos.mjs');
  assert.deepEqual([...areas].filter((a) => !existe(a)), [], 'Estas áreas no tienen pruebas de integración');
});

test('lo que corre siempre y lo común existe', () => {
  assert.deepEqual([...SIEMPRE, ...COMUN].filter((c) => !existe(c)), []);
  assert.ok([...clases.keys()].filter((c) => MIGRACION.test(c)).length > 40);
});

test('una carpeta nueva no queda sin probar en silencio: corre todo hasta que se le da un destino', () => {
  for (const ruta of ['Application/Services/Facturas/FacturaService.cs', 'Domain/Facturas/Factura.cs', 'Infrastructure/Modules/Facturas/X.cs', 'Api/Facturas/X.cs']) {
    const destino = destinoDe(src + ruta);
    assert.equal(destino.conocido, false, ruta);
    assert.equal(destino.todo, true, ruta);
  }
  assert.equal(destinoDe('src/ArquitecturaBaseMultitenant.Pagos/X.cs').todo, true);
});

test('OpenRouter comprueba organización y Plataforma sin pedir toda la integración', () => {
  for (const ruta of ['Application/Models/OpenRouter/OpenRouterUsageModels.cs', 'Application/Services/OpenRouter/OpenRouterUsagePolicy.cs']) {
    const destino = destinoDe(src + ruta);
    assert.deepEqual(destino.areas, ['Organization', 'Platform'], ruta);
    assert.ok(!destino.todo, ruta);
  }
});

test('cada módulo y cada área va a sus pruebas en las cuatro capas', () => {
  for (const ruta of ['Domain/Forms/FormDefinition.cs', 'Application/Modules/Forms/Services/X.cs', 'Infrastructure/Modules/Forms/Persistence/X.cs', 'Api/Modules/Forms/X.cs']) {
    assert.deepEqual(destinoDe(src + ruta).areas, ['Modules.Forms'], ruta);
  }
  for (const ruta of ['Domain/Helpdesk/HelpdeskAccessPolicy.cs', 'Api/Modules/Helpdesk/HelpdeskApiModule.cs']) {
    assert.deepEqual(destinoDe(src + ruta).areas, ['Modules.Helpdesk']);
  }
  for (const ruta of ['Domain/Legal/LegalDocument.cs', 'Application/Services/Legal/LegalService.cs', 'Application/Models/Legal/X.cs', 'Infrastructure/Persistence/Repositories/LegalRepository.cs']) {
    assert.deepEqual(destinoDe(src + ruta).areas, ['Legal'], ruta);
  }
  assert.deepEqual(destinoDe(`${src}Infrastructure/Messaging/Email/Templates/X.cs`).areas, ['Messaging']);
  assert.deepEqual(destinoDe(`${src}Infrastructure/Persistence/Readers/RoleReader.cs`).areas, ['Organization']);
});

test('lo común, las migraciones y lo que cambia la solución se distinguen', () => {
  for (const ruta of ['Infrastructure/Persistence/UnitOfWork.cs', 'Domain/Common/X.cs', 'Api/Program.cs', 'Api/Authorization/X.cs', 'AppHost/AppHost.cs',
    'Application/Interfaces/Integrations/Engagement/X.cs', 'Application/Interfaces/Persistence/IUnitOfWork.cs']) assert.equal(destinoDe(src + ruta).comun, true, ruta);
  assert.equal(destinoDe(`${src}Infrastructure/Persistence/Migrations/20261224_X.cs`).migracion, true);
  for (const ruta of ['Directory.Packages.props', 'global.json', 'ArquitecturaBaseMultitenant.slnx', `${src}Api/ArquitecturaBaseMultitenant.Api.csproj`,
    'tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/xunit.runner.json']) assert.equal(destinoDe(ruta).todo, true, ruta);
});

test('la documentación y las pruebas sin base no piden integración', () => {
  for (const ruta of ['docs/rules/tests.md', 'AGENTS.md', `${src}Api/Controllers/AGENTS.md`, 'tests/ArquitecturaBaseMultitenant.ArchitectureTests/HarnessTests.cs',
    'tests/ArquitecturaBaseMultitenant.ArchitectureTests/ArquitecturaBaseMultitenant.ArchitectureTests.csproj', 'scripts/hooks/pre-commit', '.github/workflows/secretos.yml']) {
    const { areas, comun, todo, migracion } = destinoDe(ruta);
    assert.deepEqual([areas.length, comun, todo, migracion], [0, undefined, undefined, undefined], ruta);
  }
});

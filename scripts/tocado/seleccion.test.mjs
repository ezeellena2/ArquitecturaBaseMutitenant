import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { PREFIJO, agregar, leerClases, metodosDe, tiposDe } from './clases.mjs';
import { PRUEBAS, SIEMPRE } from './destinos.mjs';
import { MAXIMO_DE_PARTES, MEDICION, armarPartes, repartir } from './partes.mjs';
import { CERCANIA, paraLaPc, paraSubir, seleccionar } from './seleccion.mjs';

const raiz = join(dirname(fileURLToPath(import.meta.url)), '../..');
const src = 'src/ArquitecturaBaseMultitenant.';

function indiceDe(archivos) {
  const indice = { clases: new Map(), apoyos: new Map() };
  for (const [ruta, cuerpo] of Object.entries(archivos)) {
    agregar(indice, PRUEBAS + ruta, `namespace ${PREFIJO}${dirname(ruta).replaceAll('/', '.')};\n${cuerpo}\n`);
  }
  return indice;
}

const indice = indiceDe({
  'Legal/LegalCacheTests.cs': 'public sealed class LegalCacheTests { }',
  'Organization/RolesTests.cs': 'public sealed class RolesTests { }',
  'Organization/CompaniesTests.cs': 'public sealed class CompaniesTests(ApiFactory f) { }',
  'Platform/PlatformSettingsTests.cs': 'public sealed class PlatformSettingsTests { void M(RoleService s) { } }',
  'Modules/Forms/FormTests.cs': 'public sealed partial class FormTests { }',
  'Modules/Forms/FormTests.Web.cs': 'public sealed partial class FormTests { FormDouble doble; }',
  'Modules/Forms/FormsMigrationTests.cs': 'public sealed class FormsMigrationTests { }',
  'Tenancy/RouteIsolationMatrixTests.cs': 'public sealed class RouteIsolationMatrixTests { }',
  'Persistence/ModelSnapshotTests.cs': 'public sealed class ModelSnapshotTests { }',
  'Support/ApiFactory.cs': 'public sealed class ApiFactory { SharedPostgres p; }',
  'Support/SharedPostgres.cs': 'internal static class SharedPostgres { }',
  'TestFeatures/FormDouble.cs': 'internal sealed class FormDouble { }',
});
const elegidas = (cambios, duraciones = {}) => seleccionar(cambios, indice, duraciones);
const nombres = (s) => [...s.clases.keys()].sort();

test('un área corre sus clases, las que nombran el tipo cambiado y las que corren siempre', () => {
  const s = elegidas([{ ruta: `${src}Application/Services/Roles/RoleService.cs`, tipos: ['RoleService'] }]);

  assert.deepEqual(nombres(s), ['Organization.CompaniesTests', 'Organization.RolesTests', 'Persistence.ModelSnapshotTests', 'Platform.PlatformSettingsTests', 'Tenancy.RouteIsolationMatrixTests']);
  assert.equal(s.clases.get('Platform.PlatformSettingsTests').cercania, CERCANIA.nombra);
  assert.equal(s.clases.get('Organization.RolesTests').cercania, CERCANIA.parecida);
  assert.equal(s.todo, false);
});

test('quien cumple un contrato de otro módulo suma las clases de ese módulo, después de las propias', () => {
  const s = elegidas([{ ruta: `${src}Application/Modules/WhatsApp/Canal.cs`, tipos: ['Canal'], usan: [{ area: 'Modules.Forms', contrato: 'ICanal' }] }]);

  assert.deepEqual(s.clases.get('Modules.Forms.FormTests'), { cercania: CERCANIA.usa, motivo: 'Modules.Forms usa ICanal' });
  assert.ok(!nombres(s).includes('Modules.Forms.FormsMigrationTests'));
});

test('una migración suma las pruebas de migraciones y el modelo contra el snapshot', () => {
  const s = elegidas([{ ruta: `${src}Infrastructure/Persistence/Migrations/X.cs` }]);

  assert.deepEqual(nombres(s), ['Modules.Forms.FormsMigrationTests', 'Persistence.ModelSnapshotTests', 'Tenancy.RouteIsolationMatrixTests']);
});

test('una prueba tocada corre siempre, también desde uno de sus archivos parciales', () => {
  const s = elegidas([{ ruta: `${PRUEBAS}Modules/Forms/FormTests.Web.cs` }]);

  assert.equal(s.clases.get('Modules.Forms.FormTests').cercania, CERCANIA.cambiada);
  // En la PC entra aunque sola pase el tiempo.
  assert.ok(paraLaPc(s, { 'Modules.Forms.FormTests': 900 }).corre.some((c) => c.nombre === 'Modules.Forms.FormTests'));
});

test('un archivo de apoyo corre las clases que dependen de él, también a través de otro', () => {
  assert.ok(nombres(elegidas([{ ruta: `${PRUEBAS}TestFeatures/FormDouble.cs` }])).includes('Modules.Forms.FormTests'));
  assert.ok(nombres(elegidas([{ ruta: `${PRUEBAS}Support/SharedPostgres.cs` }])).includes('Organization.CompaniesTests'));
});

test('la documentación no corre integración y un paquete corre todo', () => {
  assert.equal(elegidas([{ ruta: 'docs/rules/tests.md' }, { ruta: 'scripts/hooks/pre-commit' }]).clases.size, 0);
  const s = elegidas([{ ruta: 'Directory.Packages.props' }]);
  assert.equal(s.todo, true);
  assert.equal(s.clases.size, indice.clases.size);
  assert.match(s.motivoTodo, /^Directory\.Packages\.props: /);
});

test('en la PC corre lo más cercano hasta llenar el tiempo y dice qué queda', () => {
  const s = elegidas([{ ruta: `${src}Application/Services/Roles/RoleService.cs`, tipos: ['RoleService'] }]);
  const pc = paraLaPc(s, { 'Platform.PlatformSettingsTests': 20, 'Organization.RolesTests': 20, 'Tenancy.RouteIsolationMatrixTests': 71, 'Persistence.ModelSnapshotTests': 1, 'Organization.CompaniesTests': 20 }, { presupuesto: 45, porClase: 60 });

  assert.deepEqual(pc.corre.map((c) => c.nombre), ['Platform.PlatformSettingsTests', 'Organization.RolesTests', 'Persistence.ModelSnapshotTests']);
  assert.deepEqual(pc.quedan.map((c) => c.nombre), ['Tenancy.RouteIsolationMatrixTests', 'Organization.CompaniesTests']);
});

test('al subir corre lo más cercano aunque el cambio toque casi todo, y el resto espera la pasada completa', () => {
  const pesadas = Object.fromEntries([...indice.clases.keys()].map((n) => [n, 700]));
  const s = elegidas([
    { ruta: `${src}Application/Services/Roles/RoleService.cs`, tipos: ['RoleService'] },
    { ruta: `${src}Application/Modules/Forms/Services/FormService.cs`, tipos: ['FormService'] },
    { ruta: `${PRUEBAS}Legal/LegalCacheTests.cs` },
  ], pesadas);
  assert.deepEqual([s.todo, s.obligado], [true, false], 'toca casi todas las áreas, y nada obliga a correr todo');

  const { corre, quedan } = paraSubir(s, pesadas, { presupuesto: 1500 });
  assert.deepEqual(corre.map((c) => c.nombre), ['Legal.LegalCacheTests', 'Platform.PlatformSettingsTests', 'Persistence.ModelSnapshotTests', 'Tenancy.RouteIsolationMatrixTests'],
    'la tocada, la que nombra el tipo y, aunque no quede tiempo, las de aislamiento y modelo');
  assert.equal(corre.length + quedan.length, indice.clases.size, 'nada se pierde: lo que no corre queda nombrado');
});

test('un cambio de paquetes o de la solución corre todo también al subir', () => {
  const s = elegidas([{ ruta: 'Directory.Packages.props' }]);
  const { corre, quedan } = paraSubir(s, {}, { presupuesto: 1 });
  assert.equal(s.obligado, true);
  assert.deepEqual([corre.length, quedan.length], [indice.clases.size, 0]);
});

test('lee los tipos de primer nivel y los casos de cada método', () => {
  assert.deepEqual(tiposDe('public sealed record Uno(int A);\ninternal static partial class Dos\n{\n    private sealed class Lease { }\n}\npublic interface ITres { }\n'), ['Uno', 'Dos', 'ITres']);
  assert.deepEqual([...metodosDe('    [Fact]\n    public async Task Uno()\n    [Theory]\n    [InlineData(1)]\n    [InlineData(2)]\n    public void Dos(int x)\n    public void Suelto()\n')], [['Uno', 1], ['Dos', 2]]);
});

test('reparte de la más lenta a la más rápida y siempre igual', () => {
  const pesos = { Lenta: 10, Media: 6, Media2: 6, Corta: 3, Corta2: 3, Nueva: 0 };
  const grupos = repartir(pesos, 2);

  assert.deepEqual(grupos.map((g) => g.piezas), [['Lenta', 'Corta', 'Nueva'], ['Media', 'Media2', 'Corta2']]);
  assert.deepEqual(repartir(Object.fromEntries(Object.entries(pesos).reverse()), 2), grupos);
});

const real = leerClases(raiz);
const duraciones = JSON.parse(readFileSync(join(raiz, MEDICION), 'utf8'));
const lineas = (parte) => parte.filtros.split('\n').filter(Boolean);

test('lee del código las clases que midió la última corrida', () => {
  // Una clase renombrada no frena a nadie: hasta la próxima medición pesa el promedio.
  const medidas = Object.keys(duraciones);
  assert.ok(medidas.filter((c) => real.clases.has(c)).length > medidas.length * 0.9);
});

test('corriendo todo, cada clase está en un solo trabajo y el último corre lo que nadie nombró', () => {
  const partes = armarPartes([...real.clases.keys()], duraciones, real, { todo: true });

  assert.ok(partes.length <= MAXIMO_DE_PARTES);
  // Cada trabajo recibe sus filtros en una variable de entorno, y Linux la corta en 131.072 bytes. Antes de llegar, avisa.
  assert.ok(Math.max(...partes.map((p) => Buffer.byteLength(p.filtros))) < 100_000, 'Los filtros de un trabajo ya casi no entran en una variable de entorno: pasalos por un archivo');
  assert.deepEqual(partes.map((p) => p.parte), partes.map((_, i) => i + 1));
  const [opcion, ...excluidas] = lineas(partes.at(-1));
  assert.equal(opcion, '--filter-not-class');
  const nombradas = partes.slice(0, -1).flatMap((p) => {
    const [filtro, ...valores] = lineas(p);
    // Una clase larga va partida por método: su último trabajo es «la clase menos esos métodos».
    if (filtro === '--filter-method') return [];
    assert.equal(filtro, '--filter-class');
    return valores.includes('--filter-not-method') ? valores.slice(0, 1) : valores;
  });
  assert.deepEqual(nombradas.toSorted(), excluidas.toSorted());
  assert.equal(new Set(nombradas).size, nombradas.length);
});

test('una clase más larga que un trabajo se parte por método sin perder casos', () => {
  const larga = [...real.clases.keys()].find((c) => duraciones[c] > 240);
  if (!larga) return;
  const partes = armarPartes([larga], duraciones, real);
  const ultima = lineas(partes.at(-1));
  const anteriores = partes.slice(0, -1).flatMap((p) => lineas(p).slice(1));

  assert.ok(partes.length > 1);
  assert.deepEqual(ultima, ['--filter-class', PREFIJO + larga, '--filter-not-method', ...anteriores]);
});

test('un mensaje nuevo de un módulo corre las pruebas que recorren todo el catálogo de mensajes', () => {
  // Viven en el núcleo y no nombran el mensaje: el PR 202 sumó uno, ninguna corrió y la falla llegó a main.
  const s = seleccionar([{ ruta: `${src}Application/Modules/WhatsApp/Models/AvisoNuevo.cs`, tipos: ['AvisoNuevo'] }], real, duraciones);

  assert.deepEqual(['Hosting.BackgroundCatalogTests', 'Hosting.DispatchMessageReaderTests', 'Hosting.QueuedMessageRetryJitterTests', 'Persistence.MessagingSchemaDriftTests']
    .filter((clase) => !s.clases.has(clase)), []);
});

test('el PR más grande usa pocos trabajos al subir', () => {
  const s = seleccionar([
    { ruta: `${src}Infrastructure/DependencyInjection.cs` },
    { ruta: `${src}Infrastructure/Persistence/Migrations/X.cs` },
    ...['Assistant', 'Forms', 'Integrations', 'WhatsApp'].map((m) => ({ ruta: `${src}Application/Modules/${m}/Services/X.cs`, tipos: ['X'] })),
    ...['Identity', 'Roles', 'Platform', 'Messaging'].map((t) => ({ ruta: `${src}Application/Services/${t}/X.cs`, tipos: ['X'] })),
  ], real, duraciones);
  assert.equal(s.todo, true);
  const { corre, quedan } = paraSubir(s, duraciones);
  assert.ok(armarPartes(corre.map((c) => c.nombre), duraciones, real).length <= MAXIMO_DE_PARTES / 2);
  assert.deepEqual(SIEMPRE.filter((n) => !corre.some((c) => c.nombre === n)), [], 'aislamiento, permisos y modelo corren en cada subida');
  assert.ok(quedan.length > 0);
});

test('un cambio en un módulo usa pocos trabajos y uno de documentación, ninguno', () => {
  const ruta = `${src}Application/Services/Legal/LegalService.cs`;
  const s = seleccionar([{ ruta, tipos: ['LegalService'] }], real, duraciones);

  assert.equal(armarPartes([...s.clases.keys()], duraciones, real).length, 1);
  assert.deepEqual(armarPartes([], duraciones, real), []);
});

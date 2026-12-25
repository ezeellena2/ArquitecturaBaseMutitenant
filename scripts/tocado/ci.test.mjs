import assert from 'node:assert/strict';
import { test } from 'node:test';
import { TITULO, avisar, conMarca, decidirAviso, estadoDe } from './aviso-main.mjs';
import { esperadoDe, problemasDe } from './final.mjs';
import { comandoDeClase, explicar, fallasDe } from './reproducir.mjs';

const sha = (letra) => letra.repeat(40);
const corrida = { verde: false, tipo: 'cambio', base: sha('a'), sha: sha('b'), ultimo: sha('b'), enlace: 'https://corrida' };
const aviso = (estado) => ({ numero: 3, cuerpo: conMarca('texto', estado), ...estado });

test('un rojo al subir abre el aviso y guarda el último verde', () => {
  const d = decidirAviso(null, corrida);
  assert.equal(d.accion, 'abrir');
  assert.deepEqual(estadoDe(d.cuerpo), { base: sha('a'), completo: false });
});

// main: X (verde) ← A ← B ← C. Como X = a, A = b y B = c, la base de A es a y la de B es b.
const conApi = async (abierto, corridas, compare) => {
  let cuerpo = abierto;
  const orden = 'abcd';
  const api = async (ruta, opciones) => {
    if (ruta.startsWith('issues?')) return cuerpo ? [{ number: 9, title: TITULO, user: { login: 'github-actions[bot]' }, body: cuerpo }] : [];
    if (ruta.startsWith('compare/')) {
      const [uno, otro] = ruta.slice(8).split('...').map((s) => orden.indexOf(s[0]));
      return compare ? compare() : { status: otro > uno ? 'ahead' : 'behind' };
    }
    if (opciones?.cuerpo?.body && !ruta.endsWith('/comments')) cuerpo = opciones.cuerpo.body;
    return { sha: sha('d') };
  };
  let accion;
  for (const c of corridas) accion = await avisar(api, { ...corrida, ...c });
  return { accion, estado: estadoDe(cuerpo) };
};
const fallaA = { base: sha('a'), sha: sha('b') };
const fallaB = { base: sha('b'), sha: sha('c') };

test('si fallan dos subidas, guarda la base más vieja aunque la segunda termine antes', async () => {
  for (const orden of [[fallaA, fallaB], [fallaB, fallaA]]) {
    assert.deepEqual((await conApi(null, orden)).estado, { base: sha('a'), completo: false });
  }
  // C arregló solo lo de B y probó desde A: no alcanza para cerrar.
  const verde = { verde: true, base: sha('b'), sha: sha('d') };
  assert.equal((await conApi(null, [fallaB, fallaA, verde])).accion, 'nada');
  assert.equal((await conApi(null, [fallaB, fallaA, { ...verde, base: sha('a') }])).accion, 'cerrar');
});

test('si no se sabe cuál base es más vieja, pide una pasada completa', async () => {
  for (const compare of [() => ({ status: 'diverged' }), () => { throw new Error('GitHub respondió 500'); }]) {
    assert.deepEqual((await conApi(null, [fallaB, fallaA], compare)).estado, { base: null, completo: true });
  }
  // Una pasada completa en rojo no toca la base que ya estaba.
  assert.deepEqual((await conApi(null, [fallaA, { tipo: 'completo', base: '' }])).estado, { base: sha('a'), completo: true });
});

test('un verde cierra el aviso solo si volvió a probar desde el último verde y es la punta de main', () => {
  const abierto = aviso({ base: sha('a'), completo: false });
  assert.equal(decidirAviso(abierto, { ...corrida, verde: true }).accion, 'cerrar');
  assert.equal(decidirAviso(abierto, { ...corrida, verde: true, base: sha('c') }).accion, 'nada');
  assert.equal(decidirAviso(abierto, { ...corrida, verde: true, ultimo: sha('d') }).accion, 'nada');
  assert.equal(decidirAviso(null, { ...corrida, verde: true }).accion, 'nada');
});

test('si falló la pasada completa, solo otra pasada completa cierra el aviso', () => {
  const d = decidirAviso(null, { ...corrida, tipo: 'completo', base: '' });
  assert.deepEqual(estadoDe(d.cuerpo), { base: null, completo: true });
  assert.match(d.cuerpo, /gh workflow run ci\.yml/);
  const abierto = aviso({ base: null, completo: true });
  for (const tipo of ['cambio', 'repetido', 'hecho', 'manual']) assert.equal(decidirAviso(abierto, { ...corrida, verde: true, tipo }).accion, 'nada', tipo);
  assert.equal(decidirAviso(abierto, { ...corrida, verde: true, tipo: 'completo' }).accion, 'cerrar');
  // Fallaron las dos cosas: lo subido vuelve a verde, pero falta la pasada completa.
  const ambos = decidirAviso(aviso({ base: sha('a'), completo: true }), { ...corrida, verde: true });
  assert.equal(ambos.accion, 'actualizar');
  assert.deepEqual(estadoDe(ambos.cuerpo), { base: null, completo: true });
});

test('un aviso viejo o con la marca rota pide una pasada completa', () => {
  for (const cuerpo of ['El CI de main falló', '<!-- tocado:{roto} -->', '<!-- tocado:{"base":"x","completo":false} -->', null]) {
    assert.deepEqual(estadoDe(cuerpo), { base: null, completo: true }, String(cuerpo));
  }
});

test('el aviso se escribe con una sola incidencia abierta por el CI', async () => {
  const pedidos = [];
  const api = async (ruta, opciones) => {
    pedidos.push([opciones?.metodo ?? 'GET', ruta.split('?')[0]]);
    if (ruta.startsWith('issues?')) return [{ number: 9, title: TITULO, user: { login: 'github-actions[bot]' }, body: conMarca('x', { base: sha('a'), completo: false }) }];
    return { sha: sha('b') };
  };
  assert.equal(await avisar(api, { ...corrida, verde: true }), 'cerrar');
  assert.deepEqual(pedidos.slice(2), [['POST', 'issues/9/comments'], ['PATCH', 'issues/9']]);
});

const elegido = (tipo, conFormato = 'true', partes = '0') => ({ tipo, conFormato, partes });
const salio = (formato, compilar, integracion, resto = {}) => ({ alcance: 'success', formato, compilar, arquitectura: compilar, integracion, ...resto });

test('el control final acepta un trabajo salteado solo si se eligió saltearlo', () => {
  const conTodo = elegido('cambio', 'true', '1');
  assert.deepEqual(problemasDe(conTodo, salio('success', 'success', 'success')), []);
  assert.deepEqual(problemasDe(elegido('cambio', 'false'), salio('skipped', 'success', 'skipped')), []);
  assert.deepEqual(problemasDe(elegido('repetido'), salio('skipped', 'skipped', 'skipped')), []);
  for (const [que, como] of [
    [conTodo, salio('success', 'success', 'skipped')],
    [conTodo, salio('success', 'success', 'failure')],
    [conTodo, salio('success', 'cancelled', 'success')],
    [conTodo, salio('success', 'success', 'success', { arquitectura: 'failure' })],
    [elegido('completo'), salio('success', 'success', 'skipped')],
    [elegido('cambio', 'true', ''), salio('success', 'success', 'skipped')],
    [elegido('cambio', '', '1'), salio('skipped', 'success', 'success')],
    [elegido(''), salio('skipped', 'skipped', 'skipped')],
    [elegido('repetido'), salio('skipped', 'skipped', 'skipped', { alcance: 'failure' })],
  ]) assert.ok(problemasDe(que, como).length > 0, JSON.stringify([que, como]));
  assert.equal(esperadoDe(elegido('otro')), null);
});

const informe = `<assembly><test name="x" type="ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal.LegalCacheTests" method="Uno" time="1" result="Fail"><failure><message><![CDATA[Assert.Equal() Failure
detalle]]></message></failure></test><test name="y" type="ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal.LegalCacheTests" method="Dos" result="Pass" /></assembly>`;

test('una corrida roja dice qué falló y el comando para repetirlo', () => {
  assert.deepEqual(fallasDe(informe), [{ clase: 'ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal.LegalCacheTests', metodo: 'Uno', mensaje: 'Assert.Equal() Failure' }]);
  const texto = explicar({ pasos: { integracion: { outcome: 'failure' }, compilar: { outcome: 'success' } }, informes: [informe] });
  assert.match(texto, /LegalCacheTests\.Uno`: Assert\.Equal\(\) Failure/);
  assert.match(texto, /node scripts\/arneses\/verificar\.mjs --integracion --clase ArquitecturaBaseMultitenant\.Api\.IntegrationTests\.Legal\.LegalCacheTests/);
  assert.match(explicar({ pasos: { formato: { outcome: 'failure' } }, archivos: 'src/a.cs' }), /dotnet format ArquitecturaBaseMultitenant\.slnx --include src\/a\.cs/);
  assert.match(explicar({ pasos: { reglas: { outcome: 'failure' } } }), /cambio\.mjs --desde origin\/main/);
  assert.match(explicar({ pasos: { rapidos: { outcome: 'failure' } }, informes: [] }), /se cortaron/);
  assert.match(explicar({ pasos: {} }), /mirá su registro/);
});

test('cada proyecto de pruebas tiene su comando', () => {
  assert.equal(comandoDeClase('ArquitecturaBaseMultitenant.ArchitectureTests.MethodSizeTests'), 'node scripts/arneses/verificar.mjs --proyecto ArchitectureTests --clase ArquitecturaBaseMultitenant.ArchitectureTests.MethodSizeTests');
  assert.equal(comandoDeClase('ArquitecturaBaseMultitenant.Domain.UnitTests.Legal.X'), 'node scripts/arneses/verificar.mjs --proyecto Domain.UnitTests --clase ArquitecturaBaseMultitenant.Domain.UnitTests.Legal.X');
  assert.equal(comandoDeClase('Otra.Cosa'), null);
});

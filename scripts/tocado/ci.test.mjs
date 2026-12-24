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

test('otro rojo conserva el primer verde', () => {
  const d = decidirAviso(aviso({ base: sha('a'), completo: false }), { ...corrida, base: sha('c') });
  assert.equal(d.accion, 'actualizar');
  assert.deepEqual(estadoDe(d.cuerpo), { base: sha('a'), completo: false });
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

const trabajos = (outputs, formato, compilar, integracion) => ({ alcance: { result: 'success', outputs }, formato: { result: formato }, compilar: { result: compilar }, arquitectura: { result: compilar }, integracion: { result: integracion } });

test('el control final acepta un trabajo salteado solo si se eligió saltearlo', () => {
  const partes = '[{"parte":1}]';
  assert.deepEqual(problemasDe(trabajos({ tipo: 'cambio', formato: 'a.cs', partes }, 'success', 'success', 'success')), []);
  assert.deepEqual(problemasDe(trabajos({ tipo: 'cambio', formato: 'nada', partes: '[]' }, 'skipped', 'success', 'skipped')), []);
  assert.deepEqual(problemasDe(trabajos({ tipo: 'repetido' }, 'skipped', 'skipped', 'skipped')), []);
  for (const malo of [
    trabajos({ tipo: 'cambio', formato: 'a.cs', partes }, 'success', 'success', 'skipped'),
    trabajos({ tipo: 'cambio', formato: 'a.cs', partes }, 'success', 'success', 'failure'),
    trabajos({ tipo: 'cambio', formato: 'a.cs', partes }, 'success', 'cancelled', 'success'),
    trabajos({ tipo: 'completo', formato: '', partes: '[]' }, 'success', 'success', 'skipped'),
    trabajos({ tipo: 'cambio', formato: 'a.cs', partes: '[roto' }, 'success', 'success', 'skipped'),
    trabajos({ tipo: '' }, 'skipped', 'skipped', 'skipped'),
    { ...trabajos({ tipo: 'cambio', formato: 'a.cs', partes }, 'success', 'success', 'success'), arquitectura: { result: 'failure' } },
    { ...trabajos({ tipo: 'repetido' }, 'skipped', 'skipped', 'skipped'), alcance: { result: 'failure', outputs: {} } },
  ]) assert.ok(problemasDe(malo).length > 0, JSON.stringify(malo));
  assert.equal(esperadoDe({ tipo: 'otro', partes: [] }), null);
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

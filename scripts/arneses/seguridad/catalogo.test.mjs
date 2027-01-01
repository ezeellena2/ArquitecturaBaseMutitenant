import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { catalogo } from './catalogo.mjs';
import { validar, seleccionar, contrastar } from './politica.mjs';
import { detectar } from './detectores/catalogo.mjs';
import { muestra } from './fixtures/muestra.mjs';
import { seccion } from './guia.mjs';

test('contrato v1 completo, sin referencias huérfanas ni selectores libres', () => {
  assert.deepEqual(validar(catalogo), []);
  for (const mutar of [
    c => c.version++,
    c => c.casos.pop(),
    c => c.casos[2].id = 'V01',
    c => c.preguntas.pop(),
    c => c.preguntas[0].senales = [],
    c => c.preguntas[0].regla = '../fuera',
    c => c.casos[0].pregunta = 'Q99',
    c => c.casos[0].permitido = '',
    c => c.casos[0].perfil = 'otro',
    c => c.casos[0].selector = 'node archivo',
    c => c.casos[0].antecedentes = ['tests/../otro.cs'],
    c => c.casos[0].orden = 1,
    c => c.casos[1].orden = 3,
  ]) {
    const copia = structuredClone(catalogo);
    mutar(copia);
    assert.ok(validar(copia).length, String(mutar));
    assert.throws(() => seleccionar(copia, ['ruta']));
  }
});

test('cada señal compartida activa todas sus preguntas', () => {
  const preguntas = senal => new Set(seleccionar(catalogo, [senal]).map(c => c.pregunta));
  assert.deepEqual(preguntas('permiso'), new Set(['Q01', 'Q09']));
  assert.deepEqual(preguntas('filtro'), new Set(['Q02', 'Q04']));
});

test('unión sin duplicar, una señal desconocida o ausente no equivale a cero riesgos', () => {
  const casos = seleccionar(catalogo, ['ruta', 'archivo', 'ruta']);
  assert.ok(casos.some(c => c.id === 'V01'));
  assert.ok(casos.some(c => c.id === 'V10'));
  assert.equal(new Set(casos).size, casos.length);
  assert.throws(() => seleccionar(catalogo, ['ruta', 'otra']));
  assert.throws(() => seleccionar(catalogo, []));
});

test('los 52 pares sintéticos distinguen omisión, revisión ajena y fallo aun con otra variante ausente', () => {
  for (const caso of catalogo.casos) {
    const datos = muestra(caso);
    const ver = cambios => contrastar(caso, 'par-1', { ...datos, ...cambios });
    assert.equal(ver({}), 'coincide');
    for (const variante of ['permitido', 'denegado']) {
      assert.equal(ver({ [variante]: undefined }), 'incompleto');
      assert.equal(ver({ [variante]: caso.fallo }), 'falló');
    }
    assert.equal(ver({ permitido: undefined, denegado: caso.fallo }), 'falló');
    for (const campo of ['revision', 'selector', 'perfil', 'id']) {
      assert.equal(ver({ [campo]: 'otro' }), 'incompleto');
    }
    assert.equal(ver({ omitido: true }), 'incompleto');
    assert.equal(ver({ cantidad: 0 }), 'incompleto');
    assert.equal(contrastar(caso, '', {}), 'incompleto');
  }
});

test('una exclusión necesita motivo, control no aplicable y revisión ajena de la misma pareja', () => {
  const caso = catalogo.casos[0];
  const datos = { ...muestra(caso), exclusion: 'El cambio solo modifica la guía' };
  const revision = { revision: 'par-1', id: caso.id, autor: 'ana', revisor: 'bea', aplicable: false, motivo: datos.exclusion };
  assert.equal(contrastar(caso, 'par-1', datos), 'incompleto');
  assert.equal(contrastar(caso, 'par-1', datos, revision), 'excluido');
  assert.equal(contrastar(caso, 'par-1', { ...datos, denegado: caso.fallo }, revision), 'falló');
  for (const alterado of [{ aplicable: true }, { revisor: 'ana' }, { revisor: '' }, { id: 'V02' },
    { revision: 'par-2' }, { motivo: '' }]) {
    assert.equal(contrastar(caso, 'par-1', datos, { ...revision, ...alterado }), 'incompleto');
  }
  assert.equal(contrastar(caso, 'par-1', { ...datos, exclusion: ' ' }, { ...revision, motivo: ' ' }), 'incompleto');
});

test('inventario sin ejecutar ni leer archivos, detecta ausencia de copia y de referencia', async () => {
  const indice = { esArchivo: () => true };
  const avisos = [];
  const ctx = { repo: 'back', archivos: indice, hermano: indice, crear: h => h, avisar: mensaje => avisos.push(mensaje) };
  assert.deepEqual(await detectar(ctx), []);
  assert.match(avisos.join('\n'), /48 con prueba relacionada · 2 con flujo de CI · 2 con guía operativa/);
  assert.match(avisos.join('\n'), /0 controles de producto acreditados/);
  assert.ok((await detectar({ ...ctx, hermano: null })).length);
  const front = { esArchivo: ruta => !ruta.endsWith('/AssistantMarkdown.test.tsx') };
  assert.match((await detectar({ ...ctx, repo: 'front', archivos: front }))[0].real, /A17/);
  const sinRls = { esArchivo: ruta => !ruta.endsWith('/RlsBarrierTests.cs') };
  const problemas = await detectar({ ...ctx, archivos: sinRls });
  assert.equal(problemas.length, 1);
  assert.match(problemas[0].real, /A02/);
});

test('los anexos de SEG se derivan de la única fuente mientras exista el plan', async () => {
  const base = new URL('../../../docs/plans/auditoria/seguridad/', import.meta.url);
  try { await readFile(new URL('plan.md', base)); }
  catch (error) { if (error.code === 'ENOENT') return; throw error; }
  for (const parte of ['preguntas', 'casos', 'canales']) {
    const texto = await readFile(new URL('spec-parte-' + parte + '.md', base), 'utf8');
    assert.equal(texto.replaceAll('\r', '').split('<!-- catálogo -->')[1]?.trim(), seccion(parte));
  }
});

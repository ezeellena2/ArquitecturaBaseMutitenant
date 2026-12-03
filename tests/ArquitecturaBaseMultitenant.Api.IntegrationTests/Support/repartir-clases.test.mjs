import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { Prefijo, filtros, repartir } from './repartir-clases.mjs';

const medicion = { 'A.Lenta': 10, 'A.Media': 6, 'B.Media': 6, 'B.Corta': 3, 'C.Corta': 3, 'C.Nueva': 0 };

test('cada clase va a la parte que menos suma, de la más lenta a la más rápida', () => {
  const grupos = repartir(medicion, 2);

  assert.deepEqual(grupos.map((grupo) => grupo.clases), [['A.Lenta', 'B.Corta', 'C.Nueva'], ['A.Media', 'B.Media', 'C.Corta']]);
  assert.deepEqual(grupos.map((grupo) => grupo.segundos), [13, 15]);
});

test('el reparto no depende del orden de la medición', () => {
  const alReves = Object.fromEntries(Object.entries(medicion).reverse());

  assert.deepEqual(repartir(alReves, 3), repartir(medicion, 3));
});

test('las primeras partes eligen sus clases y la última corre todas las demás', () => {
  const partes = 3;
  const elegidas = [1, 2].flatMap((parte) => {
    const [opcion, ...clases] = filtros(medicion, parte, partes);
    assert.equal(opcion, '--filter-class');
    return clases;
  });
  const [opcion, ...excluidas] = filtros(medicion, partes, partes);

  assert.equal(opcion, '--filter-not-class');
  assert.deepEqual(excluidas.toSorted(), elegidas.toSorted());
  assert.ok(elegidas.every((clase) => clase.startsWith(Prefijo)));
  assert.equal(new Set(elegidas).size, elegidas.length);
});

test('rechaza una parte fuera de rango o menos de dos partes', () => {
  assert.throws(() => filtros(medicion, 0, 4), /entre 1 y 4/);
  assert.throws(() => filtros(medicion, 5, 4), /entre 1 y 4/);
  assert.throws(() => repartir(medicion, 1), /2 partes o más/);
});

test('con la medición del repositorio las cuatro partes quedan parejas', () => {
  const carpeta = dirname(fileURLToPath(import.meta.url));
  const duraciones = JSON.parse(readFileSync(join(carpeta, 'api-test-durations.json'), 'utf8'));
  const segundos = repartir(duraciones, 4).map((grupo) => grupo.segundos);

  assert.ok(Math.max(...segundos) - Math.min(...segundos) <= Math.max(...Object.values(duraciones)),
    `Partes desparejas: ${segundos.join(', ')}`);
});

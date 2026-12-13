import { test } from 'node:test';
import assert from 'node:assert/strict';
import { clasificar } from './detectores/excel.mjs';

const casos = ['Control', 'Kan773Total', 'Kan774Hojas'];
const muestra = (nombre) => 'failed Pruebas.' + nombre + ' (23ms)\n  Assert.Equal() Failure\n';
const resumen = 'total: 3\nfailed: 1\nsucceeded: 2\nskipped: 0';

test('identifica el caso rojo, sin tomar el fallo de infraestructura por una regresión', () => {
  assert.deepEqual(clasificar(2, muestra(casos[1]) + resumen, casos), [casos[1]]);
  assert.throws(() => clasificar(1, 'build failed', casos));
  assert.throws(() => clasificar(2, muestra('Control') + resumen, casos));
  assert.throws(() => clasificar(2, muestra(casos[1]).replace('Assert.Equal()', 'IOException') + resumen, casos));
});

test('no acepta cero pruebas, casos omitidos, filtros incorrectos ni un error sin resultado', () => {
  const verde = 'total: 3\nfailed: 0\nsucceeded: 3\nskipped: 0';
  assert.deepEqual(clasificar(0, verde, casos), []);
  for (const salida of ['', 'total: 0', verde.replace('total: 3', 'total: 2'), verde.replace('skipped: 0', 'skipped: 1')])
    assert.throws(() => clasificar(0, salida, casos));
  assert.throws(() => clasificar(1, verde, casos));
});

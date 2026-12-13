import assert from 'node:assert/strict';
import { test } from 'node:test';
import { resumir } from './resumen.mjs';

const informe = (paquete, archivo, lineas) => `<?xml version="1.0"?><coverage><packages>
  <package name="${paquete}"><classes><class name="X" filename="${archivo}">
    <methods><method name="M"><lines>${lineas}</lines></method></methods>
    <lines>${lineas}</lines>
  </class></classes></package></packages></coverage>`;
const linea = (numero, hits) => `<line number="${numero}" hits="${hits}" branch="False" />`;

test('junta los informes: una línea cubierta por cualquier proyecto cuenta una sola vez', () => {
  const filas = resumir([
    informe('ArquitecturaBaseMultitenant.Domain', 'a.cs', linea(1, 1) + linea(2, 0)),
    informe('ArquitecturaBaseMultitenant.Domain', 'a.cs', linea(1, 0) + linea(2, 3) + linea(3, 0)),
  ]);

  assert.deepEqual(filas, [{ proyecto: 'Domain', cubiertas: 2, lineas: 3 }]);
});

test('deja afuera las pruebas y las librerías de terceros', () => {
  const filas = resumir([
    informe('ArquitecturaBaseMultitenant.Domain.UnitTests', 't.cs', linea(1, 1)),
    informe('FluentValidation', 'v.cs', linea(1, 1)),
    informe('ArquitecturaBaseMultitenant.Application', 'b.cs', linea(1, 0)),
  ]);

  assert.deepEqual(filas, [{ proyecto: 'Application', cubiertas: 0, lineas: 1 }]);
});

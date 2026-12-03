// Reparte las clases de la integración entre los trabajos paralelos del CI, con lo que tardó cada una en la última
// medición (api-test-durations.json, la misma que pesa las colecciones de ApiTestCollectionFactory). De la más lenta a la
// más rápida, cada clase va a la parte que menos suma y, si empatan, a la que tiene menos clases; las clases empatadas
// van por nombre, así el reparto es fijo para una misma medición. Las partes 1 a N-1 corren sus clases con --filter-class. La última corre todo lo demás con
// --filter-not-class: una clase nueva, que todavía no figura en la medición, cae ahí y ninguna queda sin correr.
//
//   node tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Support/repartir-clases.mjs <parte> <partes>
//
// Imprime un argumento de dotnet test por renglón.
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

export const Prefijo = 'ArquitecturaBaseMultitenant.Api.IntegrationTests.';

/** Las clases de cada parte, de la más lenta a la más rápida. */
export function repartir(duraciones, partes) {
  if (!Number.isInteger(partes) || partes < 2) throw new Error(`Hacen falta 2 partes o más, no ${partes}.`);
  const grupos = Array.from({ length: partes }, () => ({ segundos: 0, clases: [] }));
  const clases = Object.entries(duraciones)
    .sort(([a, sa], [b, sb]) => sb - sa || (a < b ? -1 : a > b ? 1 : 0));
  for (const [clase, segundos] of clases) {
    const liviano = grupos.reduce((menor, grupo) =>
      (grupo.segundos < menor.segundos || (grupo.segundos === menor.segundos && grupo.clases.length < menor.clases.length) ? grupo : menor));
    liviano.segundos += segundos;
    liviano.clases.push(clase);
  }
  return grupos;
}

/** Los argumentos de dotnet test que eligen las clases de la parte (contada desde 1). */
export function filtros(duraciones, parte, partes) {
  if (!Number.isInteger(parte) || parte < 1 || parte > partes) throw new Error(`La parte ${parte} no está entre 1 y ${partes}.`);
  const grupos = repartir(duraciones, partes);
  if (parte < partes) return ['--filter-class', ...grupos[parte - 1].clases.map((clase) => Prefijo + clase)];
  return ['--filter-not-class', ...grupos.slice(0, -1).flatMap((grupo) => grupo.clases).map((clase) => Prefijo + clase)];
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const [parte, partes] = process.argv.slice(2).map(Number);
  const duraciones = JSON.parse(readFileSync(join(dirname(fileURLToPath(import.meta.url)), 'api-test-durations.json'), 'utf8'));
  const grupos = repartir(duraciones, partes);
  console.error(`Parte ${parte} de ${partes}: ${grupos[parte - 1].clases.length} clases medidas, ${grupos[parte - 1].segundos} s.`);
  console.log(filtros(duraciones, parte, partes).join('\n'));
}

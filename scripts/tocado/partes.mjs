// Reparte las clases elegidas entre los trabajos paralelos de GitHub, con lo que tardó cada una en la última medición
// (Support/api-test-durations.json, la misma que pesa las colecciones de ApiTestCollectionFactory).
import { PREFIJO, metodosDe } from './clases.mjs';
import { PRUEBAS } from './destinos.mjs';
import { SEGUNDOS_SIN_MEDIR } from './seleccion.mjs';

export const MEDICION = `${PRUEBAS}Support/api-test-durations.json`;

// Un runner corre cuatro clases a la vez: 9.665 segundos sumados tardaron 2.775 de reloj (24/12). 600 son unos 3 minutos,
// 4 en la parte más despareja; con la compilación, el trabajo no llega a 7.
export const SEGUNDOS_POR_PARTE = 600;
// La cuenta gratuita corre 20 trabajos a la vez, entre todos los PR y los dos repositorios.
export const MAXIMO_DE_PARTES = 12;
// Una clase corre sus casos de a uno: si sola pasa los 4 minutos, se parte por método.
const SEGUNDOS_POR_CLASE = 240;

/** De la más lenta a la más rápida, cada pieza va al grupo que menos suma y, si empatan, al que tiene menos piezas. */
export function repartir(pesos, grupos) {
  const salida = Array.from({ length: grupos }, () => ({ segundos: 0, piezas: [] }));
  const orden = Object.entries(pesos).sort(([a, sa], [b, sb]) => sb - sa || (a < b ? -1 : a > b ? 1 : 0));
  for (const [pieza, segundos] of orden) {
    const liviano = salida.reduce((menor, g) =>
      (g.segundos < menor.segundos || (g.segundos === menor.segundos && g.piezas.length < menor.piezas.length) ? g : menor));
    liviano.segundos += segundos;
    liviano.piezas.push(pieza);
  }
  return salida;
}

/** Los trabajos de una clase larga. El último corre lo que no corren los otros: un caso nuevo no queda afuera. */
function porMetodo(nombre, segundos, texto) {
  const metodos = metodosDe(texto);
  const casos = [...metodos.values()].reduce((a, b) => a + b, 0);
  const cuantas = Math.min(metodos.size, Math.ceil(segundos / SEGUNDOS_POR_CLASE));
  if (cuantas < 2) return null;
  const clase = PREFIJO + nombre;
  const pesos = Object.fromEntries([...metodos].map(([m, n]) => [`${clase}.${m}`, (n * segundos) / casos]));
  const grupos = repartir(pesos, cuantas);
  return grupos.map((g, i) => ({
    clases: 1,
    segundos: Math.round(g.segundos),
    filtros: i < cuantas - 1
      ? ['--filter-method', ...g.piezas]
      : ['--filter-class', clase, '--filter-not-method', ...grupos.slice(0, -1).flatMap((x) => x.piezas)],
  }));
}

/**
 * @param nombres las clases a correr. @param indice el de clases.mjs.
 * @param todo corre todas: la última parte pide «todo menos lo de las otras», así una clase que no se supo leer también corre.
 * @returns [{ parte, de, clases, segundos, filtros }]
 */
export function armarPartes(nombres, duraciones, indice, { todo = false } = {}) {
  if (!nombres.length) return [];
  const largas = [];
  const pesos = {};
  for (const nombre of nombres) {
    const segundos = duraciones[nombre] ?? SEGUNDOS_SIN_MEDIR;
    const trozos = segundos > SEGUNDOS_POR_CLASE ? porMetodo(nombre, segundos, indice.clases.get(nombre)?.texto ?? '') : null;
    if (trozos) largas.push({ nombre, trozos });
    else pesos[nombre] = segundos;
  }
  const sueltos = largas.flatMap((l) => l.trozos);
  const suma = Object.values(pesos).reduce((a, b) => a + b, 0);
  const minimo = todo || Object.keys(pesos).length ? 1 : 0;
  const cuantas = Math.max(minimo, Math.min(Math.ceil(suma / SEGUNDOS_POR_PARTE), MAXIMO_DE_PARTES - sueltos.length));
  const grupos = cuantas ? repartir(pesos, cuantas) : [];
  const partes = grupos.map((g) => ({ clases: g.piezas.length, segundos: g.segundos, filtros: ['--filter-class', ...g.piezas.map((p) => PREFIJO + p)] }));
  if (todo) {
    const deOtras = [...grupos.slice(0, -1).flatMap((g) => g.piezas), ...largas.map((l) => l.nombre)];
    // Sin nada que excluir no hace falta filtro: corre el proyecto entero.
    partes.at(-1).filtros = deOtras.length ? ['--filter-not-class', ...deOtras.map((n) => PREFIJO + n)] : [];
  }
  const total = [...sueltos, ...partes];
  return total.map((p, i) => ({ parte: i + 1, de: total.length, ...p, filtros: p.filtros.join('\n') }));
}

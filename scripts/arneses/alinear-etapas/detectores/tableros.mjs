import { readFile } from 'node:fs/promises';
import { join } from 'node:path';
import { CARPETA, INDICE, LIENZO, enPalabras, esCodigoDeAlla, esTablero, leerIndice } from '../etapas.mjs';

export const nombre = 'tableros';

// El índice por área no enumera todas las pantallas. Cada colección declara sus propias fuentes.
async function revisarEstudio(ctx, leer, hallazgos) {
  const ids = new Set();
  for (const ruta of ctx.hermano?.archivos ?? []) {
    if (!/^docs\/design\/estudio\/[^/]+\/canvas\.json$/.test(ruta)) continue;
    const avisar = (tipo, clave, real) => hallazgos.push(ctx.crear({
      archivo: INDICE, linea: 1, tipo, clave: ruta + ':' + clave, real, accion: 'humano',
    }));
    let boards;
    try { boards = JSON.parse(await leer(ruta)).boards; }
    catch { /* El manifiesto se informa junto con el resto de las colecciones. */ }
    const archivos = boards && typeof boards === 'object' && !Array.isArray(boards) ? Object.keys(boards) : [];
    if (!archivos.length || archivos.some(a => !/^[^/\\]+\.dc\.html$/.test(a))) {
      avisar('manifiesto-invalido', 'boards', 'Revisar las fuentes declaradas en ' + ruta);
      continue;
    }
    for (const archivo of archivos) {
      const fuente = ruta.slice(0, -'canvas.json'.length) + archivo;
      if (ctx.hermano.existe(fuente)) ids.add(archivo.slice(0, -'.dc.html'.length));
      else avisar('tablero-no-existe', archivo, 'Falta la fuente ' + fuente);
    }
  }
  return ids;
}

export async function detectar(ctx, leerFront = ruta => readFile(join(ctx.hermano.raiz, ruta), 'utf8')) {
  const hallazgos = [];
  const estudio = await revisarEstudio(ctx, leerFront, hallazgos);
  const id = fila => fila.id ?? 'E' + fila.numero;
  const anotar = (fila, tipo, clave, real) => hallazgos.push(ctx.crear({ archivo: INDICE, linea: fila.linea, tipo, clave: `${id(fila)}:${clave}`, real, accion: 'humano' }));
  const existe = (tablero) => estudio.has(tablero) || ctx.hermano.existe(`${LIENZO}/${tablero}.dc.html`);

  for (const fila of await leerIndice(ctx)) {
    const etapa = id(fila);
    if (!fila.tramos.length) {
      anotar(fila, 'fila-sin-etiqueta', 'fila', `${etapa}: la fila no dice qué tableros están aprobados, a revisar, a redibujar o por dibujar`);
      continue;
    }
    for (const { etiqueta, nombres } of fila.tramos) {
      if (!ctx.hermano) break;
      for (const tablero of nombres.filter(esTablero)) {
        if (etiqueta === 'Por dibujar' && existe(tablero)) anotar(fila, 'tablero-ya-existe', tablero, `${etapa}: ${tablero} figura por dibujar y ya está en el lienzo`);
        if (etiqueta !== 'Por dibujar' && !existe(tablero)) anotar(fila, 'tablero-no-existe', tablero, `${etapa}: ${tablero} figura «${etiqueta}» y no está en el lienzo`);
      }
    }
    const porDibujar = fila.tramos.filter((t) => t.etiqueta === 'Por dibujar').flatMap((t) => t.nombres);
    const codigos = porDibujar.filter(esCodigoDeAlla);
    if (codigos.length) anotar(fila, 'tablero-sin-nombre', 'codigos', `${etapa}: sin nombre de tablero: ${enPalabras(codigos)}`);
    const conPorDibujar = fila.tramos.some((t) => t.etiqueta === 'Por dibujar');
    const texto = `${CARPETA}/${String(fila.numero).padStart(2, '0')}-texto-diseno.md`;
    if (fila.numero != null && conPorDibujar && !ctx.archivos.existe(texto)) anotar(fila, 'falta-texto-diseno', 'texto', `${etapa}: tiene tableros por dibujar y no tiene su texto para Diseño`);
  }
  return hallazgos;
}

// Las clases de integración del repositorio, leídas del código: qué archivos las forman, qué tipos nombran y qué casos
// tienen. No hace falta compilar, así la selección tarda menos de un segundo.
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { PRUEBAS } from './destinos.mjs';

export const PREFIJO = 'ArquitecturaBaseMultitenant.Api.IntegrationTests.';

const TIPO = /^(?:(?:public|internal|private|protected|file|sealed|abstract|static|partial|readonly|ref|new)\s+)*(?:class|interface|enum|struct|record(?:\s+(?:class|struct))?)\s+([A-Z]\w*)/gm;

/** Los tipos que declara un archivo de C#. Los anidados no cuentan: se llaman igual en muchos lados (Lease, Sender). */
export function tiposDe(texto) {
  return [...new Set([...texto.matchAll(TIPO)].map(([, nombre]) => nombre))];
}

const sinComentarios = (texto) => texto.replace(/\/\/.*/g, '');

/** Dónde empieza y termina la lista de lo que hereda o cumple cada tipo, salteando su constructor. */
function herencias(texto) {
  const tramos = [];
  for (const m of texto.matchAll(TIPO)) {
    let hondo = 0;
    for (let i = m.index + m[0].length; i < texto.length; i++) {
      if ('(<['.includes(texto[i])) hondo++;
      else if (')>]'.includes(texto[i])) hondo--;
      else if (!hondo && '{;'.includes(texto[i])) break;
      else if (!hondo && texto[i] === ':') {
        const largo = texto.slice(i).search(/[{;]|\bwhere\b/);
        tramos.push([i, largo < 0 ? texto.length : i + largo]);
        break;
      }
    }
  }
  return tramos;
}

/** Las interfaces que cumple un archivo. Las genéricas no: cada módulo las usa con sus propios tipos. */
export function contratosDe(texto) {
  const limpio = sinComentarios(texto);
  return [...new Set(herencias(limpio).flatMap(([desde, hasta]) => limpio.slice(desde, hasta).match(/\bI[A-Z]\w+\b(?!\s*<)/g) ?? []))];
}

/** Si un archivo pide ese contrato para usarlo; cumplirlo o registrarlo no cuenta. */
export function usaContrato(texto, contrato) {
  let limpio = sinComentarios(texto);
  for (const [desde, hasta] of herencias(limpio).reverse()) limpio = limpio.slice(0, desde) + limpio.slice(hasta);
  return new RegExp(`\\b${contrato}\\b`).test(limpio.replace(/\b(?:(?:Try)?Add\w*|ServiceDescriptor\.\w+)\s*<[^>]*>/g, ''));
}

function archivosDe(carpeta) {
  return readdirSync(carpeta, { recursive: true, withFileTypes: true })
    .filter((e) => e.isFile() && e.name.endsWith('.cs'))
    .map((e) => join(e.parentPath, e.name))
    .filter((ruta) => !/[\\/](?:bin|obj)[\\/]/.test(ruta));
}

/**
 * `clases`: nombre corto («Legal.LegalCacheTests») → { rutas, palabras, texto }. `apoyos`: los archivos sin clases de
 * prueba (fábricas, dobles, recorridos) → { tipos, palabras }.
 */
export function leerClases(raiz) {
  const base = join(raiz, PRUEBAS);
  const clases = new Map();
  const apoyos = new Map();
  if (!existsSync(base)) return { clases, apoyos };
  for (const completa of archivosDe(base)) {
    const ruta = completa.slice(raiz.length + 1).replaceAll('\\', '/');
    agregar({ clases, apoyos }, ruta, readFileSync(completa, 'utf8'));
  }
  return { clases, apoyos };
}

export function agregar({ clases, apoyos }, ruta, texto) {
  const espacio = /^namespace\s+([\w.]+)/m.exec(texto)?.[1] ?? '';
  const corto = `${espacio}.`.startsWith(PREFIJO) ? `${espacio}.`.slice(PREFIJO.length) : '';
  const palabras = new Set(texto.match(/\b[A-Z]\w+/g) ?? []);
  const pruebas = tiposDe(texto).filter((t) => t.endsWith('Tests') && !new RegExp(`\\babstract\\s+(?:partial\\s+)?class\\s+${t}\\b`).test(texto));
  for (const nombre of pruebas) {
    const clase = clases.get(corto + nombre) ?? { rutas: [], palabras: new Set(), texto: '' };
    clase.rutas.push(ruta);
    for (const palabra of palabras) clase.palabras.add(palabra);
    clase.texto += `${texto}\n`;
    clases.set(corto + nombre, clase);
  }
  if (!pruebas.length) apoyos.set(ruta, { tipos: tiposDe(texto), palabras });
}

/** Los métodos de prueba de una clase con sus casos: uno, o uno por fila de InlineData. */
export function metodosDe(texto) {
  const metodos = new Map();
  let casos = 0;
  let abierta = false;
  for (const linea of texto.split(/\r?\n/)) {
    if (/^\s*\[(?:Fact|Theory)\b/.test(linea)) { abierta = true; casos = 0; }
    if (!abierta) continue;
    casos += (linea.match(/\bInlineData\s*\(/g) ?? []).length;
    const metodo = /^\s*public\s+(?:async\s+)?(?:Task|ValueTask|void)\s+(\w+)\s*\(/.exec(linea)?.[1];
    if (metodo) { metodos.set(metodo, Math.max(1, casos)); abierta = false; }
  }
  return metodos;
}

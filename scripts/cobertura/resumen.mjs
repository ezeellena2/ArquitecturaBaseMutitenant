#!/usr/bin/env node
// Resume los informes Cobertura de una carpeta en una tabla por proyecto de src/ (KAN-686): el CI la pega en el resumen
// del job. Uso: node scripts/cobertura/resumen.mjs TestResults/cobertura
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const PREFIJO = 'ArquitecturaBaseMultitenant.';

export function resumir(informes) {
  // Una misma línea aparece en varios informes (y dos veces por informe: en el método y en la clase).
  const proyectos = new Map();
  for (const xml of informes) {
    for (const [, paquete, contenido] of xml.matchAll(/<package\s[^>]*?\bname="([^"]*)"[^>]*>([\s\S]*?)<\/package>/g)) {
      if (!paquete.startsWith(PREFIJO) || paquete.endsWith('Tests')) continue;
      const proyecto = paquete.slice(PREFIJO.length);
      const lineas = proyectos.get(proyecto) ?? new Map();
      proyectos.set(proyecto, lineas);
      for (const [, archivo, clase] of contenido.matchAll(/<class\s[^>]*?\bfilename="([^"]*)"[^>]*>([\s\S]*?)<\/class>/g)) {
        for (const [, numero, hits] of clase.matchAll(/<line\s+number="(\d+)"\s+hits="(\d+)"/g)) {
          const clave = `${archivo}:${numero}`;
          lineas.set(clave, lineas.get(clave) === true || Number(hits) > 0);
        }
      }
    }
  }

  return [...proyectos]
    .map(([proyecto, lineas]) => ({ proyecto, cubiertas: [...lineas.values()].filter(Boolean).length, lineas: lineas.size }))
    .sort((a, b) => a.proyecto.localeCompare(b.proyecto));
}

export function tabla(filas) {
  return [
    '### Cobertura del back (líneas)',
    '',
    'Solo los tests de Domain y Application: la integración no se mide, así que lo que cubre ella figura sin cubrir.',
    '',
    '| Proyecto | Cubiertas | Líneas | % |',
    '|---|---:|---:|---:|',
    ...filas.map(({ proyecto, cubiertas, lineas }) =>
      `| ${proyecto} | ${cubiertas} | ${lineas} | ${lineas ? (100 * cubiertas / lineas).toFixed(1) : '—'} |`),
    '',
  ].join('\n');
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const carpeta = process.argv[2];
  const informes = readdirSync(carpeta)
    .filter(nombre => nombre.endsWith('.cobertura.xml'))
    .map(nombre => readFileSync(join(carpeta, nombre), 'utf8'));
  if (!informes.length) throw new Error(`No hay informes .cobertura.xml en ${carpeta}.`);
  process.stdout.write(tabla(resumir(informes)));
}

import { appendFile } from 'node:fs/promises';
import { pathToFileURL } from 'node:url';
import { git } from '../comun/git.mjs';
import { inspeccionar } from './reglas.mjs';

function esFuente(archivo) {
  return /^src\/.*\.cs$/.test(archivo) && !archivo.includes('/Migrations/');
}

const protecciones = [
  [/\[\s*Has(?:Company|Platform)?Permission(?:Attribute)?\s*\(/, 'permisos', 'Confirmá qué permiso protege ahora la ruta y probá el rechazo sin permiso.'],
  [/\[\s*NotAudited\s*\]/, 'auditoria', 'Al quitar NotAudited, comprobá que el historial no exponga datos sensibles.'],
  [/\.\s*RequireTransaction\s*\(/, 'guardado', 'Comprobá que la operación siga exigiendo una transacción.'],
];

// Los tickets ya tienen el texto y un diff -U0. El hook reconstruye el texto del índice
// desde el propio parche, sin leer archivos del directorio de trabajo ni lanzar Git por archivo.
export function revisarArchivo(archivo, texto, diff) {
  if (!esFuente(archivo)) return [];
  const nuevas = new Set(), bajas = new Set();
  const avisos = [];
  let bloque;
  function cerrarBloque() {
    if (!bloque) return;
    const retiradas = patron => bloque.quita.filter(l=>patron.test(l)).length - bloque.suma.filter(l=>patron.test(l)).length;
    for (const [patron,tipo,real] of protecciones) {
      const cantidad = retiradas(patron);
      if (cantidad <= 0) continue;
      // Una acción retirada completa también pierde su atributo de permiso.
      if (tipo === 'permisos' && retiradas(/\[\s*Http(?:Get|Post|Put|Delete|Patch|Head|Options)\b/) >= cantidad &&
          retiradas(/\bpublic\s+.*\(/) >= cantidad) continue;
      avisos.push({archivo, linea:bloque.linea, tipo, real, aviso:true});
    }
    bloque = null;
  }
  let linea = 0;
  for (const fila of diff.split(/\r?\n/)) {
    const inicio = fila.match(/^@@ -[\d,]+ \+(\d+)(?:,(\d+))? @@/);
    if (inicio) {
      cerrarBloque();
      linea = Number(inicio[1]) + (inicio[2] === '0' ? 1 : 0);
    } else if (linea && /^[+-]/.test(fila)) {
      bloque ??= {linea, suma:[], quita:[]};
      if (fila.startsWith('+')) {
        if (!/^\+\s*\/\//.test(fila)) bloque.suma.push(fila);
        nuevas.add(linea++);
      } else {
        if (!/^-\s*\/\//.test(fila)) bloque.quita.push(fila);
        bajas.add(linea);
      }
    } else if (linea && fila.startsWith(' ')) {
      cerrarBloque();
      linea++;
    }
  }
  cerrarBloque();
  const controles = inspeccionar(archivo, texto, (desde, hasta) => {
    if (!diff) return desde; // archivo nuevo de un ticket
    for (let n = desde; n <= hasta; n++)
      if (nuevas.has(n) || (n > desde && bajas.has(n))) return n;
    return 0;
  });
  return [...controles, ...avisos];
}

export async function controlar(raiz, revisiones = ['--cached']) {
  const diff = await git(raiz, ['diff','--no-color','--no-ext-diff','--no-textconv','--find-renames',
    '--src-prefix=a/','--dst-prefix=b/','--diff-filter=ACMR','-U9999999', ...revisiones,
    '--','src/*.cs',':(exclude)**/Migrations/**']);
  const salida = [];
  for (const parche of diff.split(/^diff --git /m)) {
    const ruta = /^\+\+\+ b\/([^\r\n\t]+)/m.exec(parche)?.[1];
    if (!ruta || !esFuente(ruta)) continue;
    const texto = parche.slice(parche.indexOf('\n@@ ')).split(/\r?\n/).slice(2)
      .filter(l => l.startsWith('+') || l.startsWith(' ')).map(l => l.slice(1)).join('\n');
    salida.push(...revisarArchivo(ruta, texto, parche));
  }
  return salida;
}

export function describir(h) {
  return (h.aviso ? 'Aviso' : 'Error')+' · '+h.archivo+':'+h.linea+' · '+h.tipo+' · '+h.real+' (docs/rules/'+h.tipo+'.md)';
}

if (process.argv[1] && pathToFileURL(process.argv[1]).href === import.meta.url) {
  const ultimo = process.argv[2] === '--ultimo';
  const hallazgos = await controlar(process.cwd(), ultimo ? ['HEAD^','HEAD'] : undefined);
  const mensajes = hallazgos.map(describir);
  for (const mensaje of mensajes) console.error(mensaje);
  if (ultimo && process.env.GITHUB_STEP_SUMMARY) {
    const detalle = mensajes.length ? mensajes.map(m => '    '+m).join('\n') : 'Sin hallazgos en el cambio.';
    await appendFile(process.env.GITHUB_STEP_SUMMARY, '### Reglas del cambio\n\n'+detalle+'\n');
  }
  if (hallazgos.some(h => !h.aviso)) process.exitCode = 1;
}

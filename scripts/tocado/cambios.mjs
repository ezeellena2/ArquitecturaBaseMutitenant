// Qué archivos cambiaron, con los tipos de C# que declara cada uno.
import { execFileSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdtempSync, readFileSync, readdirSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { contratosDe, tiposDe, usaContrato } from './clases.mjs';
import { destinoDe, moduloDe } from './destinos.mjs';

export function git(raiz, ...args) {
  return execFileSync('git', args, { cwd: raiz, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024, stdio: ['ignore', 'pipe', 'pipe'], windowsHide: true });
}

/** La punta de la que salió este trabajo. */
export function baseDe(raiz, contra = 'origin/main') {
  return git(raiz, 'merge-base', contra, 'HEAD').trim();
}

/**
 * Un árbol de git con lo que hay ahora en la carpeta: lo commiteado, lo que no y los archivos nuevos. Usa una copia del
 * índice, así lo que estaba preparado para el próximo commit queda como estaba.
 */
export function fotoDe(raiz) {
  const carpeta = mkdtempSync(join(tmpdir(), 'tocado-'));
  const env = { ...process.env, GIT_INDEX_FILE: join(carpeta, 'index') };
  const correr = (...args) => execFileSync('git', args, { cwd: raiz, env, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'], windowsHide: true });
  try {
    copyFileSync(resolve(raiz, git(raiz, 'rev-parse', '--git-path', 'index').trim()), env.GIT_INDEX_FILE);
    correr('add', '--all');
    return correr('write-tree').trim();
  } finally {
    rmSync(carpeta, { recursive: true, force: true });
  }
}

/** Los cambios entre dos revisiones. Un renombre cuenta como una baja y un alta: se prueban las dos carpetas. */
export function cambiosDesde(raiz, base, hasta) {
  const campos = git(raiz, 'diff', '--name-status', '-z', '--no-renames', '--no-ext-diff', '--ignore-submodules=none', base, hasta, '--')
    .split('\0').filter(Boolean);
  const cambios = [];
  for (let i = 0; i < campos.length; i += 2) cambios.push({ estado: campos[i], ruta: campos[i + 1] });
  return cambios.map((c) => {
    const texto = textoDe(raiz, base, c);
    const usan = quienesUsan(raiz, c.ruta, texto);
    return { ...c, tipos: tiposDe(texto), ...(usan.length ? { usan } : {}) };
  });
}

function textoDe(raiz, base, { ruta }) {
  // Las migraciones pesan megas y sus tipos no los nombra ninguna prueba.
  if (!ruta.endsWith('.cs') || ruta.includes('/Persistence/Migrations/')) return '';
  const completa = join(raiz, ruta);
  return existsSync(completa) ? readFileSync(completa, 'utf8') : git(raiz, 'show', `${base}:${ruta}`);
}

/**
 * Los módulos se hablan por contratos del núcleo: si cambia quien cumple uno, el error aparece en el módulo que lo usa
 * (KAN-781: el canal de WhatsApp rompió la publicación de Formularios).
 * @returns [{ area, contrato }] las pruebas de los otros módulos que usan un contrato que cumple este archivo.
 */
function quienesUsan(raiz, ruta, texto) {
  const modulo = moduloDe(ruta);
  if (!modulo) return [];
  const carpeta = join(raiz, dirname(ruta));
  const nombre = ruta.slice(ruta.lastIndexOf('/') + 1).split('.')[0];
  // Una clase partida en archivos puede decir qué cumple en otro de sus archivos.
  const partes = /\bpartial\b/.test(texto) && existsSync(carpeta)
    ? readdirSync(carpeta).filter((n) => n.startsWith(`${nombre}.`) && n.endsWith('.cs')).map((n) => readFileSync(join(carpeta, n), 'utf8')) : [];
  const cumple = [...new Set([texto, ...partes].flatMap(contratosDe))];
  if (!cumple.length) return [];
  // Las marcas del dominio (ITenantOwned, IVersioned) y las de .NET no son un pedido de un módulo a otro.
  const delNucleo = buscar(raiz, ['-h', '-o', '-E', `interface (${cumple.join('|')})\\b`], ['src/*.cs', ':!src/*/Modules/*', ':!src/*.Domain/*'])
    .map((linea) => linea.split(' ').at(-1));
  if (!delNucleo.length) return [];
  const rutas = buscar(raiz, ['-l', '-w', ...delNucleo.flatMap((c) => ['-e', c])], ['src/*/Modules/*.cs']).filter((r) => moduloDe(r) !== modulo);
  const usan = new Map();
  for (const r of rutas) {
    const contrato = delNucleo.find((c) => usaContrato(readFileSync(join(raiz, r), 'utf8'), c));
    for (const area of contrato ? destinoDe(r).areas : []) if (!usan.has(area)) usan.set(area, contrato);
  }
  return [...usan].map(([area, contrato]) => ({ area, contrato }));
}

/** Los renglones que encuentra git en la carpeta, también en los archivos nuevos. */
function buscar(raiz, opciones, donde) {
  try {
    return git(raiz, 'grep', '--untracked', ...opciones, '--', ...donde).split('\n').filter(Boolean);
  } catch (e) {
    if (e.status === 1) return []; // No encontró nada.
    throw e;
  }
}

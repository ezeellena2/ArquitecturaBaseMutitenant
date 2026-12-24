// Qué archivos cambiaron, con los tipos de C# que declara cada uno.
import { execFileSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { tiposDe } from './clases.mjs';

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
  return cambios.map((c) => ({ ...c, tipos: tiposDelArchivo(raiz, base, c) }));
}

function tiposDelArchivo(raiz, base, { ruta }) {
  // Las migraciones pesan megas y sus tipos no los nombra ninguna prueba.
  if (!ruta.endsWith('.cs') || ruta.includes('/Persistence/Migrations/')) return [];
  const completa = join(raiz, ruta);
  return tiposDe(existsSync(completa) ? readFileSync(completa, 'utf8') : git(raiz, 'show', `${base}:${ruta}`));
}

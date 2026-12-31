// Cada clon comprueba su propia configuración. No se necesitan paquetes npm ni acceso a la red.
import { spawnSync } from 'node:child_process';
import { accessSync, constants, existsSync, readdirSync, realpathSync } from 'node:fs';
import { resolve } from 'node:path';

const raiz = resolve(import.meta.dirname, '../..');
const ruta = 'scripts/hooks';
function git(...args) {
  const r = spawnSync('git', args, { cwd: raiz, encoding: 'utf8', windowsHide: true });
  if (r.error) throw r.error;
  if (r.status === 1 && args.includes('--get')) return null;
  if (r.status !== 0) throw new Error(r.stderr.trim() || 'Falló Git al comprobar el clon.');
  return r.stdout.trimEnd();
}

function activar() {
  if (process.env.CI && process.env.CI !== 'false') return;
  if (!existsSync(resolve(raiz, '.git'))) return; // Paquete o exportación sin Git.
  if (process.env.GIT_DIR || process.env.GIT_WORK_TREE ||
      realpathSync(git('rev-parse', '--show-toplevel')) !== realpathSync(raiz)) {
    throw new Error('Git apunta a otra carpeta. Revisá el entorno del clon.');
  }
  for (const nombre of ['pre-commit', 'commit-msg']) {
    accessSync(resolve(raiz, ruta, nombre), constants.X_OK);
  }
  if (existsSync(resolve(raiz, ruta, 'post-commit'))) {
    throw new Error('Hay un post-commit en scripts/hooks. Revisá la versión antes de activar.');
  }
  const actual = git('config', '--get', 'core.hooksPath');
  if (actual !== null && actual !== ruta) {
    throw new Error('Se conserva core.hooksPath=' + actual + '. Revisá cómo combinar tus controles.');
  }
  if (actual === null) {
    const dir = resolve(raiz, git('rev-parse', '--git-path', 'hooks'));
    const propios = existsSync(dir) ? readdirSync(dir).filter(n => !n.endsWith('.sample')) : [];
    if (propios.length) throw new Error('Se conservan tus hooks existentes: ' + propios.join(', '));
    git('config', '--local', 'core.hooksPath', ruta);
    if (git('config', '--get', 'core.hooksPath') !== ruta) throw new Error('Revisá core.hooksPath.');
  }
  console.log('Hooks de calidad activos en ' + raiz);
}

try {
  activar();
} catch (error) {
  console.error('No se pudo confirmar la activación de los hooks. ' + error.message);
  if (!process.argv.includes('--auto')) process.exitCode = 1;
}

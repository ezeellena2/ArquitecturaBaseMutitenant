import { execFileSync } from 'node:child_process';
import { pathToFileURL } from 'node:url';

// --raw -z sin renombres: tanto una baja como un alta deben pertenecer al manual.
// Un enlace, modo ejecutable o formato inesperado requiere la verificación completa.
export function soloManual(diff) {
  const campos = diff.split('\0');
  if (campos.pop() !== '' || !campos.length || campos.length % 2) return false;
  for (let i = 0; i < campos.length; i += 2) {
    const cabecera = /^:(100644|000000) (100644|000000) [a-f0-9]+ [a-f0-9]+ ([AMD])$/.exec(campos[i]);
    if (!cabecera || !/^docs\/manual\/(?:[a-z0-9-]+\/)+[a-z0-9-]+\.(?:mdx|jpg)$/.test(campos[i + 1])) return false;
    const [, antes, despues, tipo] = cabecera;
    if ((antes === '000000') !== (tipo === 'A') || (despues === '000000') !== (tipo === 'D')) return false;
  }
  return true;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const base = process.env.BASE;
  let alcance = 'completo';
  if (/^[a-f0-9]{40}$/.test(base) && !/^0+$/.test(base)) {
    try {
      const diff = execFileSync('git', ['diff', '--raw', '-z', '--no-renames', '--no-ext-diff',
        '--ignore-submodules=none', base, 'HEAD', '--'], { encoding: 'utf8' });
      if (soloManual(diff)) alcance = 'manual';
    } catch {
      console.error('No se pudo comprobar el cambio completo. Se ejecutan todas las pruebas.');
    }
  }
  console.log(alcance);
}

import { basename, dirname, join } from 'node:path';
import { copyFile, mkdir, mkdtemp, rm, rmdir } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import { git } from '../comun/git.mjs';
import { crearCopia, enlazarNodeModules, quitarCopia } from '../comun/copia.mjs';

// Solo se apartan conjuntos conocidos. Las rutas reservadas, los contratos y las entradas
// de compilación del mismo repo siguen protegidos, aunque el nombre del ticket no los mencione.
export function afecta(ruta, rutas) {
  const r = ruta.toLowerCase();
  const propias = rutas.map(p=>p.toLowerCase());
  if (propias.includes(r) || /^back\/(docs\/contracts|src\/[^/]+\.api\/contracts)\//.test(r)) return true;
  const repo = r.split('/')[0]+'/';
  if (!propias.some(p=>p.startsWith(repo))) return false;
  if (/^[^/]+\/docs\/design\//.test(r) || /^[^/]+\/docs\/(?!manual\/).*\.md$/.test(r))
    return propias.some(p=>p.startsWith(repo+'docs/') && !p.startsWith(repo+'docs/manual/'));
  if (/^[^/]+\/agents\.md$/.test(r)) return false;
  if (/^[^/]+\/\.agents\/skills\/.*\.md$/.test(r))
    return propias.some(p=>p.startsWith(repo+'.agents/') || p.startsWith(repo+'scripts/'));
  if (/^[^/]+\/scripts\/(auditoria|carga|arneses|hooks)\//.test(r)) {
    const familia = r.split('/').slice(0,3).join('/')+'/';
    return propias.some(p=>p.startsWith(familia));
  }
  return true;
}

export function delimitar(local, reserva) {
  const propias = local.rutas.filter(r=>reserva.rutas.includes(r));
  const nuevas = local.rutas.filter(r=>!reserva.previas.includes(r) && !reserva.rutas.includes(r));
  const riesgo = nuevas.filter(r=>!local.ajenas?.has(r) && afecta(r,reserva.rutas));
  if (riesgo.length) throw new Error('Cambios nuevos fuera del alcance. Identificá al dueño antes de continuar.\n'+riesgo.join('\n'));
  if (!propias.length) throw new Error('Sin cambios del ticket.');
  return propias;
}

// Nunca aceptar una historia divergente, ni usar el HEAD de hoy como si fuese el corte que se probó.
export async function comprobarBases(roots, antes, ahora, rutas, soloReserva=false, baseProbada=false) {
  for (const [repo, fin] of Object.entries(ahora)) {
    const base = antes?.[repo];
    if (!base || !/^[a-f0-9]{40}$/.test(base)) throw new Error('Falta la base de verificación de '+repo);
    if (base===fin) continue;
    const cwd = roots[repo];
    if ((await git(cwd,['merge-base',base,fin])).trim()!==base)
      throw new Error('La base de '+repo+' no coincide. Revisá la historia antes de verificar.');
    const diff = await git(cwd,['diff','--no-renames','--name-only','-z',base,fin,'--']);
    const conflictos = diff.split('\0').filter(Boolean).map(p=>repo+'/'+p).filter(r=>{
      if (rutas.some(p=>p.toLowerCase()===r.toLowerCase())) return true;
      if (soloReserva) return false;
      // Evidencia histórica únicamente. Nunca valida otro verde ni un PR sobre código nuevo.
      if (baseProbada && /^[^/]+\/(src|tests)\/.*\.(cs|tsx?)$/i.test(r) &&
          !/\/(contracts|migrations)\//i.test(r) &&
          !rutas.some(p=>dirname(p.toLowerCase())===dirname(r.toLowerCase()))) return false;
      return afecta(r,rutas);
    });
    if (conflictos.length)
      throw new Error('Cambió el código que afecta al ticket. La base no coincide. Revisá antes de verificar.\n'+conflictos.join('\n'));
  }
}

// Construir el mismo árbol que recibirá el PR. Ningún archivo de otra sesión se copia
// desde el checkout compartido. Si la fila pesada esperó, usar el corte explícito.
export async function conCopia(roots, bases, cambios, archivo, ejecutar) {
  const dir = await mkdtemp(join(roots.back,'.local','kan-'));
  const copias = {};
  try {
    for (const repo of ['back','front']) {
      const destino = join(dir,basename(roots[repo]));
      copias[repo] = destino;
      const {corte} = await crearCopia(roots[repo],destino);
      if (corte!==bases[repo]) await git(destino,['checkout','-q','--detach',bases[repo]]);
      const faltantes = await git(destino,['diff','--name-only','HEAD','--']);
      if (faltantes) throw new Error('La copia de '+repo+' no coincide con su base.\n'+faltantes);
      await enlazarNodeModules(roots[repo],destino);
    }
    for (const r of cambios) {
      const origen = archivo(roots,r);
      const destino = archivo(copias,r);
      if (existsSync(origen)) {
        await mkdir(dirname(destino),{recursive:true});
        await copyFile(origen,destino);
      } else await rm(destino,{force:true});
    }
    return await ejecutar(copias);
  } finally {
    await Promise.all(Object.values(copias).map(quitarCopia));
    await rmdir(dir);
  }
}

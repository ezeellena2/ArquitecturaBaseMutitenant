import { basename, dirname, join } from 'node:path';
import { copyFile, mkdir, mkdtemp, rm, rmdir } from 'node:fs/promises';
import { existsSync, lstatSync, readFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { areas } from '../../docs-site/impacto.mjs';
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

const pagina = /^back\/docs\/manual\/(?:pruebas\/([a-z-]+)|([a-z-]+)\/[a-z0-9-]+)\.mdx$/;
const adjunto = /^back\/\.codex-attachments\/(?:[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}\/){2}[\w-]+\.jpg$/;
function areaManual(r) {
  return /^back\/docs\/manual\/(?:pruebas\/)?([a-z-]+)(?:\/|\.mdx$)/i.exec(r)?.[1].toLowerCase();
}

// Comparar con el commit, nunca con otro archivo del checkout. El MDX puede
// contener código: proteger cabecera, módulos y expresiones, incluso en el simulador.
async function soloTexto(back,base,ruta,bytes,zonas) {
  const antes=await git(back,['show',base+':'+ruta.slice(5)]);
  const despues=bytes.toString().replaceAll('\r\n','\n');
  function protegido(s) {
    const cabecera=s.match(/^---\n[^]*?\n---\n/)?.[0] ?? '';
    const fin=/^\s*(?:import|export)\b/m.test(s) ? s.lastIndexOf('\n}')+2 : 0;
    const inicio=s.slice(0,Math.max(cabecera.length,fin));
    const etiquetas=s.slice(inicio.length).split('\n').filter(l=>
      /[<>{}]|^\s*(?:import|export)\b|\bon\w+\s*=|javascript:/i.test(l) &&
      !/^\s*<(?:Accordion title="[^"{}<>]+"|\/Accordion)>\s*$/.test(l));
    return JSON.stringify([inicio,etiquetas]);
  }
  if (protegido(antes)!==protegido(despues)) return false;
  const texto=(antes+'\n'+despues).toLowerCase();
  return !/[\0\uFFFD]|\bkan-\d+/.test(texto) && !zonas.some(z=>
    texto.includes('/manual/'+z+'/') || texto.includes('/manual/pruebas/'+z));
}

// Solo cambios locales. No cambia afecta(), que también decide la validez
// de commits posteriores al verde. Una autorización nunca cubre una ruta futura.
async function separar(roots,local,reserva,archivo,riesgo) {
  const impacto=areas(reserva.rutas);
  const guias=reserva.rutas.map(areaManual).filter(Boolean);
  const guiaPropia=reserva.rutas.some(r=>pagina.test(r) && impacto.includes(areaManual(r)));
  const zonas=[...new Set([...impacto.filter(a=>a!=='*'),...guias])];
  const dudoso=impacto.includes('*');
  const pendientes=[], huellas={};
  const indice=riesgo.some(r=>pagina.test(r)) ? (await git(roots.back,
    ['ls-tree','-r','--name-only',local.bases.back,'--','docs/manual'])).split('\n') : [];
  const conocidas=new Set(indice.map(r=>/^docs\/manual\/(?!pruebas\/)([a-z-]+)\/index\.mdx$/.exec(r)?.[1]).filter(Boolean));
  for (const r of riesgo) {
    const zona=pagina.test(r) && areaManual(r);
    const foto=adjunto.test(r);
    const estado=local.estados.get(r);
    const normal=r.normalize('NFC').toLowerCase();
    if (local.reclamadas.has(normal) || reserva.rutas.some(p=>p.normalize('NFC').toLowerCase()===normal)) continue;
    if (foto) {
      if (estado!=='??') continue;
    } else {
      if (!zona || estado!==' M' || !zonas.length || zonas.includes(zona)) continue;
      if (dudoso && !guiaPropia) continue;
      if (!conocidas.has(zona) && r!=='back/docs/manual/pruebas/auditoria-tecnica.mdx') continue;
    }
    const nombre=archivo(roots,r);
    if (lstatSync(nombre).mode & 0o111) continue;
    const bytes=readFileSync(nombre);
    if (foto) {
      if (bytes.subarray(0,3).toString('hex')!=='ffd8ff' || bytes.subarray(-2).toString('hex')!=='ffd9') continue;
    } else if (!await soloTexto(roots.back,local.bases.back,r,bytes,zonas)) continue;
    if (!foto && !dudoso && zona!=='auditoria-tecnica') {
      local.ajenas.add(r);
      continue;
    }
    pendientes.push(r);
    huellas[r]=createHash('sha256').update(estado).update(bytes).digest('hex');
  }
  if (local.reconocer) {
    const {motivo,rutas}=local.reconocer;
    if (!pendientes.length || pendientes.length!==rutas.length || pendientes.some(r=>!rutas.includes(r)))
      throw new Error('Indicá la lista exacta de cambios reconocibles fuera del alcance.\n'+riesgo.join('\n'));
    reserva.ajenos={motivo,huellas};
  }
  for (const r of pendientes)
    if (reserva.ajenos?.motivo?.trim() && reserva.ajenos.huellas[r]===huellas[r]) local.ajenas.add(r);
}

export async function delimitar(local, reserva, roots, archivo) {
  const propias = local.rutas.filter(r=>reserva.rutas.includes(r));
  const nuevas = local.rutas.filter(r=>!reserva.previas.includes(r) && !reserva.rutas.includes(r));
  const revisar = nuevas.filter(r=>!local.ajenas.has(r) && (afecta(r,reserva.rutas) || pagina.test(r)));
  if (revisar.length || local.reconocer) await separar(roots,local,reserva,archivo,revisar);
  const riesgo = revisar.filter(r=>!local.ajenas.has(r));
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

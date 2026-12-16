import { join } from 'node:path';
import { rm } from 'node:fs/promises';
import { createHash } from 'node:crypto';
import { git } from '../comun/git.mjs';
import { comprobarBases } from './alcance.mjs';
import { leer, guardar, invalidar } from './entrega.mjs';

const ruta = (dir,key) => join(dir,key+'.devuelta.json');
export const olvidarDevolucion = (dir,key) => rm(ruta(dir,key),{force:true});

// Una devolución acredita el punto de partida. No es una entrega válida para publicar.
export async function devolver(dir,key,vuelta,entrega) {
  if (entrega?.key!==key || !entrega.verde?.pasos || !entrega.verde.huella)
    throw new Error('Falta la entrega verificada de '+key);
  const cambios = Object.entries(entrega.archivos).flatMap(([repo,archivos])=>
    Object.keys(archivos).map(p=>repo+'/'+p));
  const rutas = entrega.rutas ?? cambios;
  if (!cambios.length || cambios.some(r=>!rutas.includes(r))) throw new Error('Alcance de devolución incompleto.');
  await guardar(ruta(dir,key),{key,vuelta,cambios,rutas,huella:entrega.verde.huella,
    bases:entrega.verde.bases,reanudacion:entrega.reanudacion,exigeRojo:Boolean(entrega.rojo?.pasos)});
}

export async function revisarEntrega(dir,key,vuelta,hallazgos) {
  if (!hallazgos) return olvidarDevolucion(dir,key);
  const entrega = await leer(join(dir,key+'.entrega.json'));
  if (entrega) {
    await devolver(dir,key,vuelta,entrega);
    await invalidar(dir,key);
  } else if ((await leer(ruta(dir,key)))?.vuelta!==vuelta) await olvidarDevolucion(dir,key);
}

export async function leerDevolucion(dir,key,args) {
  if (!args[0]?.startsWith('--devolucion=')) return;
  const vuelta = /^--devolucion=([1-9]\d{0,3})$/.exec(args.shift())?.[1];
  const previa = await leer(ruta(dir,key));
  if (!vuelta || args.length || previa?.key!==key || previa.vuelta!==Number(vuelta) ||
      await leer(join(dir,key+'.entrega.json')))
    throw new Error('Falta la devolución vigente de '+key+' o se indicaron rutas adicionales. Usá ampliar después de reservar.');
  args.push(...previa.rutas);
  return previa;
}

// La huella incluye rutas y bajas, y conserva los bytes exactos de la verificación original.
export function sumarContenido(hash,ruta,bytes) {
  hash.update(JSON.stringify([ruta,bytes?.length ?? -1]));
  if (bytes) hash.update(bytes);
}

export function huellaIndividual(bytes) {
  return bytes===null ? null : createHash('sha256').update(bytes).digest('hex');
}

export async function comprobarDevolucion(roots,local,previa,contenido) {
  const {rutas,cambios,vuelta} = previa;
  await comprobarBases(roots,previa.bases,local.bases,rutas,true);
  for (const [repo,cwd] of Object.entries(roots)) {
    const paths = rutas.filter(r=>r.startsWith(repo+'/')).map(r=>r.slice(repo.length+1));
    if (!paths.length) continue;
    const staged = await git(cwd,['--literal-pathspecs','diff','--cached','--no-renames','--name-only','-z','HEAD','--',...paths]);
    if (staged) throw new Error('Hay cambios preparados en el índice. Revisá '+staged.split('\0').filter(Boolean).join(', '));
  }
  const ocupadas = local.rutas.filter(r=>rutas.some(p=>r.toLowerCase()===p.toLowerCase()));
  if (ocupadas.length!==cambios.length || cambios.some(r=>!ocupadas.includes(r)))
    throw new Error('Las rutas cambiaron desde la devolución de '+previa.key+'. No se reservó nada.');
  const hash = createHash('sha256');
  const originales = {};
  for (const r of [...cambios].sort()) {
    const bytes = contenido(r);
    sumarContenido(hash,r,bytes);
    originales[r] = huellaIndividual(bytes);
  }
  if (hash.digest('hex')!==previa.huella)
    throw new Error('El contenido cambió desde la devolución de '+previa.key+'. No se reservó nada.');
  return {vuelta,originales,exigeRojo:previa.exigeRojo};
}

export function cambiosDeCorreccion(originales,actuales) {
  const rutas = new Set([...Object.keys(originales),...Object.keys(actuales)]);
  const cambios = [...rutas].filter(r=>originales[r]!==actuales[r]);
  if (!cambios.length) throw new Error('Falta una prueba nueva o modificada para la devolución.');
  return cambios;
}

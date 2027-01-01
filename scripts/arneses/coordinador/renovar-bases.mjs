// Renueva una reserva antes del traslado. Nunca cambia las ramas, los índices ni la evidencia.
import { createHash } from 'node:crypto';
import { existsSync, lstatSync, readFileSync } from 'node:fs';
import { basename, dirname, join } from 'node:path';
import { git } from '../comun/git.mjs';
import { guardar, manifiesto } from './entrega.mjs';
import { comprobarBases } from './alcance.mjs';

const inventario='back/tests/ArquitecturaBaseMultitenant.ArchitectureTests/FileSummaryBaseline.txt';
const api='back/docs/contracts/openapi.json';
const generados=[api,'front/src/shared/api/generated/schema.d.ts','front/src/shared/api/generated/validation.ts'];
const permitidos=[inventario,...generados];
const firma=s=>createHash('sha256').update(s).digest('hex');
const consultar=(cwd,...args)=>git(cwd,['--no-replace-objects','--no-optional-locks',...args]);
const separar=s=>s.split('\0').filter(Boolean);
const igual=(a,b)=>JSON.stringify(a)===JSON.stringify(b);

export function carpeta(roots,copia,repo) {
  let ruta=roots.back;
  for (const parte of ['.local','copias',copia,basename(roots[repo]),'.git']) {
    ruta=join(ruta,parte);
    const info=lstatSync(ruta,{throwIfNoEntry:false});
    if (!info?.isDirectory() || info.isSymbolicLink()) throw new Error('Copia inválida '+copia);
  }
  return dirname(ruta);
}

function bajas(original,actual) {
  const quedan=new Set(actual.split('\n'));
  const lineas=original.split('\n');
  const quitadas=lineas.filter(p=>!quedan.has(p));
  if (!quitadas.length || quitadas.some(p=>!/^src\/[^\r\n]+\.cs$/.test(p)) ||
      new Set(lineas).size!==lineas.length || lineas.filter(p=>quedan.has(p)).join('\n')!==actual)
    throw new Error('El inventario solo admite bajas exactas de archivos.');
  return quitadas;
}

async function conciliar(principal,copia,antes,ahora,arbol,propias) {
  const leer=(cwd,ref)=>consultar(cwd,'show',ref+':'+inventario.slice(5));
  const original=await leer(principal,antes);
  const vigente=await leer(principal,ahora);
  const integradas=bajas(original,vigente);
  const retiradas=bajas(original,await leer(copia,arbol));
  if (retiradas.some(p=>integradas.includes(p) || !Object.hasOwn(propias,'back/'+p)))
    throw new Error('Baja repetida o sin cambio propio en el inventario.');
  const final=vigente.split('\n').filter(p=>!retiradas.includes(p)).join('\n');
  return {integradas,retiradas,resultado:firma(final)};
}

async function identificar(principal,copia,rama,base,antes,arbol) {
  const refs=(await consultar(principal,'rev-parse','HEAD','refs/remotes/origin/main')).trim().split(/\r?\n/);
  if (!igual(refs,[base,base]) || (await consultar(principal,'branch','--show-current')).trim()!=='main')
    throw new Error('Base principal distinta de main u origin/main.');
  if ((await consultar(copia,'branch','--show-current')).trim()!==rama ||
      (await consultar(copia,'rev-parse','HEAD')).trim()!==antes)
    throw new Error('La rama de la copia no parte de la base original.');
  if ((await consultar(copia,'cat-file','-t',arbol).catch(()=>'')).trim()!=='tree' ||
      await consultar(copia,'diff','--cached','--name-only','-z',arbol,'--'))
    throw new Error('El árbol no coincide con el índice respaldado.');
  const estado=separar(await consultar(copia,'status','--porcelain=v1','-z','--no-renames','-uall'));
  if (!estado.length || estado.some(s=>!/^[AM] /.test(s)))
    throw new Error('El índice debe tener solo altas o ediciones preparadas, sin archivos sueltos.');
}

async function cambios(cwd,repo,antes,fin,seleccionar) {
  const delta=separar(await consultar(cwd,'diff','--no-renames','--raw','--no-abbrev','-z',antes,fin,'--'));
  const rutas={};
  for (let i=0;i<delta.length;i+=2) {
    const ruta=repo+'/'+delta[i+1];
    if (!seleccionar(ruta)) continue;
    if (!/^:(100644|000000) 100644 /.test(delta[i])) throw new Error('Modo o baja incompatible en '+ruta);
    rutas[ruta]=delta[i].split(' ')[3];
  }
  return rutas;
}

export async function renovar(roots,estado,reserva,local,args,actualizar) {
  const [copia,rama,back,front,indiceBack,indiceFront,confirmacion]=args;
  if (![6,7].includes(args.length) || !/^[\w-]+$/.test(copia) ||
      !new RegExp('^codex/'+reserva.key.toLowerCase()+'-[a-z0-9-]+$').test(rama) ||
      !args.slice(2,6).every(v=>/^[a-f0-9]{40}$/.test(v)))
    throw new Error('Indicá copia, rama del ticket, bases e identificadores de árbol completos.');
  const bases={back,front}, arboles={back:indiceBack,front:indiceFront};
  const pedido={copia,rama,bases,arboles};
  const previa=reserva.renovacion;
  if (previa) {
    if (confirmacion===previa.huella && igual(previa.pedido,pedido))
      return 'Bases ya renovadas. No se cambió la reserva. Revisá el estado antes de trasladar.';
    throw new Error('Ya existe una renovación. No se reemplaza.');
  }
  if (reserva.rojo || reserva.verificado || reserva.entregado || reserva.devolucion || reserva.reanudacion ||
      ['entrega','devuelta'].some(n=>existsSync(join(dirname(estado),reserva.key+'.'+n+'.json'))))
    throw new Error('Hay evidencia previa. Conservá el expediente y coordiná con PR.');
  const rutas=reserva.rutas;
  const reservadas=new Set(rutas.map(r=>r.toLowerCase()));
  const ocupada=r=>reservadas.has(r.toLowerCase());
  // situacion ya coteja todas las reservas activas. Las entregas antiguas pueden mencionar rutas hoy limpias.
  const limpio=s=>!s.rutas.some(r=>ocupada(r) || generados.includes(r));
  if (reservadas.size!==rutas.length || reserva.previas.some(ocupada) || !limpio(local))
    throw new Error('Ruta ocupada en el principal o con otra reserva.');
  const originales=reserva.bases;
  if (!igual(local.bases,bases)) throw new Error('No coinciden las bases aprobadas.');
  await comprobarBases(roots,originales,bases,[],true);
  const cruces=[],propias={};
  const comprobar=repo=>identificar(roots[repo],carpeta(roots,copia,repo),rama,bases[repo],originales[repo],arboles[repo]);
  for (const repo of ['back','front']) {
    await comprobar(repo);
    const archivos=await cambios(carpeta(roots,copia,repo),repo,originales[repo],arboles[repo],()=>true);
    for (const r of Object.keys(archivos)) {
      if (generados.includes(r)) throw new Error('Regenerá desde la nueva base, sin trasladar el generado '+r);
      if (!rutas.includes(r)) throw new Error('Archivo del índice fuera de la reserva '+r);
    }
    Object.assign(propias,archivos);
    for (const r of Object.keys(await cambios(roots[repo],repo,originales[repo],bases[repo],ocupada))) {
      if (!permitidos.includes(r) || !rutas.includes(r)) throw new Error('Cruce sin resolver '+r);
      cruces.push(r);
    }
  }
  if (!cruces.length) throw new Error('No hay cruce que renovar.');
  const union=cruces.includes(inventario) ? await conciliar(roots.back,carpeta(roots,copia,'back'),
    originales.back,back,indiceBack,propias) : null;
  const huella=firma(JSON.stringify({reserva,pedido,cruces,union}));
  const resumen=[reserva.key+' · '+copia+' · '+rama+' · '+rutas.length+' rutas',
    ...['back','front'].map(r=>r+' '+originales[r]+' → '+bases[r]+' · índice '+arboles[r]),
    'Cruces',...cruces,...(union ? ['Bajas integradas',...union.integradas,'Bajas propias',...union.retiradas] : [])];
  if (args.length===6) return [...resumen,'Solo cotejo. Confirmá con PR antes de repetir con la huella.','Huella '+huella].join('\n');
  if (confirmacion!==huella) throw new Error('Cambió la huella del cotejo. Revisá la reserva y los índices.');
  const final=await actualizar();
  if (!igual(final.bases,bases) || !limpio(final)) throw new Error('Cambió el principal durante el cotejo.');
  for (const repo of ['back','front']) await comprobar(repo);
  if (!igual(JSON.parse(readFileSync(estado,'utf8')),reserva)) throw new Error('Cambió la reserva.');
  // Única escritura, temporal exclusivo y reemplazo atómico bajo los dos candados del coordinador.
  const renovacion={anteriores:originales,pedido,cruces,union,propias,huella};
  await guardar(estado,{...reserva,bases,renovacion,verificado:null,entregado:false});
  return 'Bases renovadas. Falta trasladar, regenerar y verificar de nuevo.';
}

export async function exigirTraslado(roots,reserva,local,cambios,accion) {
  const r=reserva.renovacion;
  if (!r) return;
  if (!igual(local.bases,r.pedido.bases)) throw new Error('Cambiaron las bases del traslado.');
  if (accion==='rojo') return;
  if (r.union && (!cambios.includes(inventario) ||
      firma(readFileSync(join(roots.back,inventario.slice(5)),'utf8').replaceAll('\r\n','\n'))!==r.union.resultado))
    throw new Error('El inventario debe conservar las bajas de ambos cortes.');
  if (accion==='revisar') return;
  const fuentes=Object.keys(r.propias).filter(p=>p!==inventario);
  if (!fuentes.every(p=>cambios.includes(p))) throw new Error('Falta completar el traslado en las bases aprobadas.');
  const actual=await manifiesto(roots,fuentes,local.bases);
  for (const ruta of fuentes) {
    const [repo,...partes]=ruta.split('/');
    if (actual[repo][partes.join('/')]!==r.propias[ruta]) throw new Error('Cambió el contenido del traslado '+ruta);
  }
}

export function contratoRenovado(roots) {
  return firma(readFileSync(join(roots.back,api.slice(5)),'utf8').replaceAll('\r\n','\n'));
}

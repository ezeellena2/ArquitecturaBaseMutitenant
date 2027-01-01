import { link, mkdir, mkdtemp, readFile, writeFile, rename, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { createHash, randomUUID } from 'node:crypto';
import { git } from '../comun/git.mjs';
import { fallosDeTests, resumenDeTests } from '../verificar.mjs';
import { comandos, esPrueba } from './controles.mjs';
import { comprobarCommit } from '../../docs-site/impacto.mjs';
import { comprobarBases } from './alcance.mjs';

export async function guardar(ruta,datos) {
  const tmp = ruta+'.'+randomUUID();
  await writeFile(tmp,JSON.stringify(datos),{flag:'wx',mode:0o600});
  await rename(tmp,ruta);
}

export async function leer(ruta) {
  try { return JSON.parse(await readFile(ruta,'utf8')); }
  catch (e) { if (e.code === 'ENOENT') return null; throw e; }
}

// El historial no es una entrega publicable. Un reinicio solo puede reutilizar los mismos bytes.
export async function conservarEntrega(dir,key) {
  const origen=join(dir,key+'.entrega.json');
  const bytes=await readFile(origen).catch(e=>{ if (e.code==='ENOENT') return null; throw e; });
  if (!bytes) return;
  const previa=JSON.parse(bytes);
  if (previa.key!==key || !previa.verde?.pasos) throw new Error('Revisá la entrega anterior de '+key);
  const historial=join(dir,'historial');
  await mkdir(historial,{recursive:true});
  const huella=createHash('sha256').update(bytes).digest('hex');
  const destino=join(historial,key+'.'+huella+'.entrega.json');
  const temporal=destino+'.'+randomUUID();
  await writeFile(temporal,bytes,{flag:'wx',mode:0o600});
  try {
    // Publicar el archivo completo sin sobrescribir un comprobante previo.
    await link(temporal,destino).catch(e=>{ if (e.code!=='EEXIST') throw e; });
    if (!(await readFile(destino)).equals(bytes) || !(await readFile(origen)).equals(bytes))
      throw new Error('La entrega no coincide con el historial de '+key);
  } finally {
    await rm(temporal);
  }
}

export async function invalidar(dir, key) {
  await rm(join(dir,key+'.entrega.json'),{force:true});
}

function familia(ruta) {
  if (/^back\/(?:src\/.*\.cs$|tests\/.*Tests\.cs$)/.test(ruta)) return 'net';
  if (/^front\/src\/.*\.(tsx?|css)$/.test(ruta)) return 'web';
  if (/^(?:back\/scripts\/arneses|front\/scripts)\/.*\.mjs$/.test(ruta)) return 'node';
  return null;
}

export function exigirRojo(tipo, resultado) {
  const salida = ((resultado.stdout ?? '')+'\n'+(resultado.stderr ?? '')).replace(/\x1b\[[0-9;]*m/g,'');
  let valido = false;
  if (tipo === 'net' && resultado.codigo === 2) {
    const resumen = resumenDeTests(salida), fallos = fallosDeTests(salida);
    valido = resumen.fallaron > 0 && resumen.omitidos === 0 && resumen.fallaron === fallos.length &&
      resumen.total === resumen.fallaron + resumen.pasaron &&
      fallos.every(f=>f.detalle.some(l=> /Assert\.\w+\(\) Failure|Xunit\.Sdk\.\w+Exception/.test(l)));
  }
  if (tipo === 'web' && resultado.codigo === 1)
    valido = /Tests\s+1 failed\b/.test(salida) && /AssertionError:/.test(salida) &&
      !/Unhandled Error|Failed Suites|[1-9]\d* skipped/.test(salida);
  if (tipo === 'node' && resultado.codigo === 1)
    valido = /^# fail 1\s*$/m.test(salida) && /code: ['"]ERR_ASSERTION['"]/.test(salida) &&
      !/^# (?:cancelled|skipped|todo) [1-9]/m.test(salida);
  if (resultado.cortado || !valido)
    throw new Error('No se demostró una aserción fallida. Revisá el caso, la compilación y el entorno.');
}

// Para acreditar un rojo, limitar la ejecución a la prueba de regresión de cada archivo.
export function pruebasRojas(roots,cambios) {
  if (cambios.some(r=>!esPrueba(r) || !familia(r)))
    throw new Error('Registrá el rojo antes de tocar la implementación, solo con las pruebas permanentes.');
  return cambios.map(r=>{
    const tipo = familia(r);
    const paso = comandos(roots,[r],[r],{controles:[]}).find(p=>p.tipo===tipo);
    if (!paso) throw new Error('No hay un ejecutor de regresión para '+r);
    return {...paso,cmd:paso.cmd.filter(a=>a!=='--no-build')};
  });
}

export function exigirRegresion(cambios,rojo,pruebas,esError) {
  const codigo = cambios.filter(r=>!esPrueba(r) && familia(r));
  for (const ruta of codigo) {
    const repo = ruta.split('/')[0]+'/';
    const test = cambios.some(p=>p.startsWith(repo) && esPrueba(p) && familia(p)===familia(ruta));
    if (!test) throw new Error('Falta la prueba permanente para '+ruta+'. Registrá el rojo antes del arreglo.');
    if (esError && (!rojo || rojo.huella !== pruebas))
      throw new Error('Falta el rojo con la misma prueba permanente. Revisá el caso en la base original.');
  }
}

// git add consulta el índice para decidir si conserva CRLF en un archivo heredado.
// hash-object por sí solo puede normalizarlo a LF. Reproducimos el índice del PR por repo.
export async function manifiesto(roots, cambios, bases) {
  const archivos = {};
  for (const [repo,cwd] of Object.entries(roots)) {
    const rutas = cambios.filter(r=>r.startsWith(repo+'/')).map(r=>r.slice(repo.length+1));
    if (!rutas.length) continue;
    const dir = await mkdtemp(join(tmpdir(),'kan-indice-'));
    try {
      const indice = join(dir,'index');
      const base = bases[repo];
      await git(cwd,['read-tree',base],{indice});
      await git(cwd,['--literal-pathspecs','add','-A','--',...rutas],{indice});
      const diff = await git(cwd,['diff','--cached','--raw','--no-abbrev','--no-renames','-z',base,'--'],{indice});
      archivos[repo] = Object.fromEntries(blobs(diff));
      if (Object.keys(archivos[repo]).length!==rutas.length || rutas.some(r=>!Object.hasOwn(archivos[repo],r)))
        throw new Error('El índice de '+repo+' no coincide con las rutas verificadas.');
    } finally {
      await rm(dir,{recursive:true,force:true,maxRetries:3});
    }
  }
  return archivos;
}

function* blobs(diff) {
  const partes = diff.split('\0');
  for (let i=0; i<partes.length-1; i+=2) {
    const [,modo,,id] = partes[i].split(' ');
    const path = partes[i+1];
    if (!['100644','100755','000000'].includes(modo)) throw new Error('Modo de archivo no permitido en '+path);
    yield [path,modo==='000000' ? null : id,modo];
  }
}

export async function validarPr(roots,dir,key,repo,sha) {
  if (!['back','front'].includes(repo) || !/^[a-f0-9]{40}$/.test(sha))
    throw new Error('Indicá back o front y el SHA completo del commit del PR.');
  const entrega = await leer(join(dir,key+'.entrega.json'));
  const esperados = entrega?.archivos?.[repo];
  if (!esperados || entrega.key !== key) throw new Error('Falta la entrega verificada para '+key+' en '+repo);
  const cwd = roots[repo];
  const padres = (await git(cwd,['rev-list','--parents','-1',sha])).trim().split(' ');
  if (padres.length!==2) throw new Error('El PR individual se prepara en un commit de un solo padre.');
  if (entrega.tarjetas && padres[1]!==entrega.tarjetas.bases[repo])
    throw new Error('El padre del PR no coincide con la base aprobada para tarjetas.');
  const rutas = entrega.rutas ?? Object.entries(entrega.archivos).flatMap(([r,archivos])=>Object.keys(archivos).map(p=>r+'/'+p));
  await comprobarBases(roots,entrega.verde.bases,{[repo]:padres[1]},rutas);
  const diff = await git(cwd,['diff','--raw','--no-abbrev','--no-renames','-z',padres[1],sha,'--']);
  const vistos = new Set();
  for (const [path,id,modo] of blobs(diff)) {
    if (entrega.tarjetas && repo==='front' && path.endsWith('/assistant.json') && modo!=='100644')
      throw new Error('Modo de archivo no admitido en la entrega con tarjetas.');
    if (!Object.hasOwn(esperados,path) || esperados[path]!==id)
      throw new Error('El commit no coincide con la entrega. Revisá '+path);
    vistos.add(path);
  }
  if (vistos.size !== Object.keys(esperados).length) throw new Error('El commit no coincide con el alcance verificado.');
  await comprobarCommit(roots,repo,padres[1],sha,await git(cwd,['log','-1','--format=%B',sha]),entrega);
  return key+' · '+repo+' · el commit coincide con la entrega local ('+vistos.size+' archivos).';
}

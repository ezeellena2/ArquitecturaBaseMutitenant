// Corrección de extensión de una ficha web ya publicada. El comprobante original queda intacto.
import { constants, lstat, mkdtemp, open, readFile, writeFile } from 'node:fs/promises';
import { join, normalize, resolve } from 'node:path';
import { OWNER, REPOS } from '../../../.github/bot/config.mjs';
import { git } from '../comun/git.mjs';
import { conCandado } from '../carril.mjs';
import { conTurno } from '../fila.mjs';
import { conCopia } from './alcance.mjs';
import { validarPr, leer } from './entrega.mjs';
import { huellaIndividual } from './devolucion.mjs';
import { reservas, rutaReserva, incompatibles } from './reservas.mjs';
import { acuerdo, comprobarOrigen, comprobarManual } from './manual-publicado.mjs';
import { comprobarTitulo } from './titulo-publicado.mjs';
import { ordenar } from './cola.mjs';

const caso = 'mantiene completas todas las fichas';
const sha = /^[a-f0-9]{40}$/;
const consulta = (cwd,...args) => git(cwd,['--no-replace-objects',...args]);
const lineas = texto => texto.trimEnd().split(/\r?\n/).length;

// Quitar solo el excedente. Una línea entre dos párrafos, dentro de código o con espacios no es intercambiable.
export function comprobarBlancos(antes,despues) {
  const error = new Error('Solo se quitan líneas vacías junto a títulos hasta llegar a 60 líneas.');
  if (lineas(antes)<=60 || lineas(despues)!==60 || /^(?: {0,3}(?:```|~~~|<)|\t| {4})/m.test(antes) ||
      /[\0\uFFFD]/.test(antes)) throw error;
  const filas = antes.split(/(?<=\n)/);
  const titulo = s => /^#{1,6} \S/.test(s ?? '');
  let resto=despues, quitadas=0;
  for (const [i,fila] of filas.entries()) {
    if (resto.startsWith(fila)) resto=resto.slice(fila.length);
    else if (/^\r?\n$/.test(fila) && (titulo(filas[i-1]) || titulo(filas[i+1]))) quitadas++;
    else throw error;
  }
  if (resto || quitadas!==lineas(antes)-60) throw error;
}

function destino({ruta,tipo='ficha'}) {
  if (tipo==='ficha' && /^front\/docs\/rules\/[a-z0-9-]+\.md$/.test(ruta))
    return {repo:'front',path:ruta.slice(6)};
  if (tipo==='titulo' && /^back\/docs\/features\/[a-z0-9-]+\.md$/.test(ruta))
    return {repo:'back',path:ruta.slice(5)};
  if (tipo==='manual' && /^back\/docs\/manual\/(?!pruebas\/)[a-z0-9-]+\/[a-z0-9-]+\.mdx$/.test(ruta))
    return {repo:'back',path:ruta.slice(5)};
  throw new Error('La ficha no corresponde al control solicitado.');
}

async function original(roots,dir,key,ficha,runner) {
  const {pr,padre,ruta}=ficha;
  const {repo,path}=destino(ficha);
  if (!/^[1-9]\d*$/.test(pr) || !sha.test(padre))
    throw new Error('Indicá número de PR, SHA completo y la ficha entregada.');
  const registro=await readFile(join(dir,key+'.entrega.json'));
  const entrega=JSON.parse(registro);
  if (!entrega.rutas.includes(ruta) || !entrega.archivos[repo]?.[path] || !entrega.verde?.pasos)
    throw new Error('La ficha no figura en la entrega verificada.');
  await validarPr(roots,dir,key,repo,padre);
  const base=entrega.verde.bases[repo];
  const actual=await runner(['gh','pr','view',pr,'--repo',OWNER+'/'+REPOS[repo],
    '--json','state,isCrossRepository,baseRefName,baseRefOid,headRefOid'],{cwd:roots[repo],timeoutMs:15000});
  if (actual.codigo!==0 || actual.cortado) throw new Error('No se pudo confirmar el PR publicado.');
  const datos=JSON.parse(actual.stdout);
  if (datos.state!=='OPEN' || datos.isCrossRepository!==false || datos.baseRefName!=='main' ||
      datos.headRefOid!==padre || datos.baseRefOid!==base ||
      (await consulta(roots[repo],'rev-parse',padre+'^')).trim()!==base)
    throw new Error('La punta o la base del PR publicado no coincide con la entrega.');
  if (await consulta(roots[repo],'status','--porcelain','--',path))
    throw new Error('La ficha tiene cambios locales en el repositorio principal.');
  if (ficha.tipo==='manual') comprobarOrigen(await consulta(roots.back,'show',padre+':'+path),ficha.manual);
  return {huella:huellaIndividual(registro),base,back:entrega.verde.bases.back,entrega};
}

export async function reservarFicha(roots,dir,key,args,runner,tipo) {
  const [pr,padre,ruta]=args;
  const manual=tipo==='manual' ? acuerdo(args.slice(3)) : undefined;
  if (!manual && args.length!==3) throw new Error('Reservá una sola ficha.');
  const ficha={pr,padre,ruta,tipo,manual};
  const {huella}=await original(roots,dir,key,ficha,runner);
  return conCandado(roots.back,'coordinador-ticket',async ()=>{
    const activas=await reservas(dir);
    const cola=ordenar(await leer(join(dir,'entrada.json')));
    const ticket=cola.todos.find(t=>t.key===key);
    if (!ticket || cola.antiguo || activas.has(key)) throw new Error('Revisá el corte y la reserva de '+key);
    const conflictos=incompatibles(cola,ticket,[ruta],activas);
    if (conflictos.length) throw new Error(conflictos.join('\n'));
    await writeFile(rutaReserva(dir,key),JSON.stringify({key,rutas:[ruta],previas:[],ficha:{...ficha,huella}}),
      {flag:'wx',mode:0o600});
    return key+' · ficha reservada sobre '+padre+'. Solo validar-'+tipo+' y liberar.';
  },{esperaMaxima:15000,cadaCuanto:75});
}

async function dirigido(front,runner) {
  // Vitest anuncia el informe por stdout. conCopia retira también esta carpeta privada.
  const prueba='src/test/harness.test.ts';
  const dir=await mkdtemp(resolve(front,'.vitest-ficha-'));
  const inicial=await lstat(dir,{bigint:true});
  const salida=join(dir,'informe.json');
  const cmd=[process.execPath,'node_modules/vitest/vitest.mjs','run',prueba,
    '-t',caso+'$','--reporter=json','--outputFile='+salida];
  const env={...process.env,NO_COLOR:'1'};
  for (const k of ['NODE_TEST_CONTEXT','JIRA_EMAIL','JIRA_TOKEN','GITHUB_TOKEN','GH_TOKEN']) delete env[k];
  const r=await runner(cmd,{cwd:front,timeoutMs:600000,env});
  if (r.codigo!==0 || r.cortado) throw new Error('Falló el dirigido de fichas. Revisá '+caso+'.');
  let informe;
  try {
    const actual=await lstat(dir,{bigint:true});
    if (!actual.isDirectory() || actual.dev!==inicial.dev || actual.ino!==inicial.ino)
      throw new Error('Cambió la carpeta del informe.');
    const archivo=await lstat(salida,{bigint:true});
    if (!archivo.isFile() || archivo.nlink!==1n || archivo.mtimeNs<inicial.mtimeNs)
      throw new Error('El informe no es un archivo nuevo y exclusivo.');
    const fd=await open(salida,constants.O_RDONLY | (constants.O_NOFOLLOW ?? 0));
    try {
      const abierto=await fd.stat({bigint:true});
      if (abierto.dev!==archivo.dev || abierto.ino!==archivo.ino) throw new Error('Cambió el informe.');
      informe=JSON.parse(await fd.readFile('utf8'));
    } finally { await fd.close(); }
  } catch (cause) {
    throw new Error('Falta el informe válido del dirigido de fichas de esta ejecución.',{cause});
  }
  const suite=informe?.testResults?.[0];
  const casos=suite?.assertionResults;
  const dirigidos=Array.isArray(casos) ? casos.filter(t=>t?.title===caso || t?.status!=='skipped') : [];
  if (informe?.success!==true || informe.numPassedTests!==1 || informe.numFailedTests!==0 ||
      informe.numFailedTestSuites!==0 || !Array.isArray(informe.testResults) || informe.testResults.length!==1 ||
      suite?.status!=='passed' || typeof suite.name!=='string' || normalize(suite.name)!==resolve(front,prueba) ||
      dirigidos.length!==1 || dirigidos[0]?.status!=='passed' || dirigidos[0].title!==caso)
    throw new Error('Falta el caso dirigido de fichas aprobado.');
}

export async function validarFicha(roots,dir,key,args,runner,tipo) {
  const [hijo]=args;
  const reserva=(await reservas(dir)).get(key)?.reserva;
  const ficha=reserva?.ficha;
  if (!ficha || (ficha.tipo ?? 'ficha')!==tipo || reserva.rutas.length!==1 || reserva.rutas[0]!==ficha.ruta || args.length!==1 || !sha.test(hijo))
    throw new Error('Falta la reserva de ficha publicada o el SHA completo del hijo.');
  const {padre,ruta,huella}=ficha;
  const {repo,path}=destino(ficha);
  const gitRepo=(...cmd)=>consulta(roots[repo],...cmd);
  if ((await gitRepo('rev-list','--parents','-1',hijo)).trim()!==hijo+' '+padre)
    throw new Error('El ajuste debe tener como único padre el commit publicado.');
  const diff=await gitRepo('diff','--raw','--no-renames','-z',padre,hijo,'--');
  if (!/^:100644 100644 [a-f0-9]+ [a-f0-9]+ M$/.test(diff.split('\0')[0]) || diff.slice(diff.indexOf('\0'))!=='\0'+path+'\0')
    throw new Error('Debe cambiar solo la ficha reservada y conservar su modo.');
  const antes=await gitRepo('show',padre+':'+path);
  const despues=await gitRepo('show',hijo+':'+path);
  if (tipo==='ficha') comprobarBlancos(antes,despues);
  const arbol=(await gitRepo('rev-parse',hijo+'^{tree}')).trim();
  const confirmar=async ()=>{
    const vigente=await leer(rutaReserva(dir,key));
    if (JSON.stringify(vigente)!==JSON.stringify(reserva)) throw new Error('Cambió la reserva.');
    const datos=await original(roots,dir,key,ficha,runner);
    if (datos.huella!==huella) throw new Error('Cambió la entrega original.');
    return datos;
  };
  return conTurno(roots.back,'rapida',async ()=>{
    const {back,entrega}=await confirmar();
    let detalle=tipo==='titulo'?'título de Mintlify':caso;
    if (tipo==='titulo') await comprobarTitulo(roots.back,key,path,padre,hijo,antes,despues);
    else if (tipo==='manual') detalle=await comprobarManual(roots,ficha,hijo,antes,despues,entrega);
    else await conCopia(roots,{back,front:hijo},[],null,async copia=>{
      const exacto=async ()=>{
        if ((await consulta(copia.front,'rev-parse','HEAD')).trim()!==hijo ||
            await consulta(copia.front,'status','--porcelain','--untracked-files=no'))
          throw new Error('El árbol de la copia cambió.');
      };
      await exacto();
      await dirigido(copia.front,runner);
      await exacto();
    });
    await confirmar();
    return key+' · PR #'+ficha.pr+' · '+ruta+' · '+detalle+' · padre '+padre+' · hijo '+hijo+' · árbol '+arbol;
  },{copia:key,esperaMaxima:600000});
}

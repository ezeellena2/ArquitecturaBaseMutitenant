// Corrección de extensión de una ficha web ya publicada. El comprobante original queda intacto.
import { readFile, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { OWNER, REPOS } from '../../../.github/bot/config.mjs';
import { git } from '../comun/git.mjs';
import { conCandado } from '../carril.mjs';
import { conTurno } from '../fila.mjs';
import { conCopia } from './alcance.mjs';
import { validarPr, leer } from './entrega.mjs';
import { huellaIndividual } from './devolucion.mjs';
import { reservas, rutaReserva, incompatibles } from './reservas.mjs';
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

async function original(roots,dir,key,{pr,padre,ruta},runner) {
  if (!/^[1-9]\d*$/.test(pr) || !sha.test(padre) || !/^front\/docs\/rules\/[a-z0-9-]+\.md$/.test(ruta))
    throw new Error('Indicá número de PR web, SHA completo y una ficha de front/docs/rules.');
  const registro=await readFile(join(dir,key+'.entrega.json'));
  const entrega=JSON.parse(registro);
  const path=ruta.slice(6);
  if (!entrega.rutas.includes(ruta) || !entrega.archivos.front?.[path] || !entrega.verde?.pasos)
    throw new Error('La ficha no figura en la entrega verificada.');
  await validarPr(roots,dir,key,'front',padre);
  const base=entrega.verde.bases.front;
  const actual=await runner(['gh','pr','view',pr,'--repo',OWNER+'/'+REPOS.front,
    '--json','state,isCrossRepository,baseRefName,baseRefOid,headRefOid'],{cwd:roots.front,timeoutMs:15000});
  if (actual.codigo!==0 || actual.cortado) throw new Error('No se pudo confirmar el PR publicado.');
  const datos=JSON.parse(actual.stdout);
  if (datos.state!=='OPEN' || datos.isCrossRepository!==false || datos.baseRefName!=='main' ||
      datos.headRefOid!==padre || datos.baseRefOid!==base ||
      (await consulta(roots.front,'rev-parse',padre+'^')).trim()!==base)
    throw new Error('La punta o la base del PR publicado no coincide con la entrega.');
  if (await consulta(roots.front,'status','--porcelain','--',path))
    throw new Error('La ficha tiene cambios locales en el repositorio principal.');
  return {huella:huellaIndividual(registro),base,back:entrega.verde.bases.back};
}

export async function reservarFicha(roots,dir,key,args,runner) {
  const [pr,padre,ruta]=args;
  if (args.length!==3) throw new Error('Reservá una sola ficha.');
  const ficha={pr,padre,ruta};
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
    return key+' · ficha reservada sobre '+padre+'. Solo validar-ficha y liberar.';
  },{esperaMaxima:15000,cadaCuanto:75});
}

async function dirigido(front,runner) {
  const cmd=[process.execPath,'node_modules/vitest/vitest.mjs','run','src/test/harness.test.ts',
    '-t',caso+'$','--reporter=json'];
  const env={...process.env,NO_COLOR:'1'};
  for (const k of ['NODE_TEST_CONTEXT','JIRA_EMAIL','JIRA_TOKEN','GITHUB_TOKEN','GH_TOKEN']) delete env[k];
  const r=await runner(cmd,{cwd:front,timeoutMs:600000,env});
  if (r.codigo!==0 || r.cortado) throw new Error('Falló el dirigido de fichas. Revisá '+caso+'.');
  const informe=JSON.parse(r.stdout);
  const casos=informe.testResults?.flatMap(t=>t.assertionResults).filter(t=>t.status==='passed');
  if (informe.success!==true || casos?.length!==1 || casos[0].title!==caso)
    throw new Error('Falta el caso dirigido de fichas aprobado.');
}

export async function validarFicha(roots,dir,key,args,runner) {
  const [hijo]=args;
  const reserva=(await reservas(dir)).get(key)?.reserva;
  const ficha=reserva?.ficha;
  if (!ficha || reserva.rutas.length!==1 || reserva.rutas[0]!==ficha.ruta || args.length!==1 || !sha.test(hijo))
    throw new Error('Falta la reserva de ficha publicada o el SHA completo del hijo.');
  const {padre,ruta,huella}=ficha;
  const path=ruta.slice(6);
  const gitWeb=(...cmd)=>consulta(roots.front,...cmd);
  if ((await gitWeb('rev-list','--parents','-1',hijo)).trim()!==hijo+' '+padre)
    throw new Error('El ajuste debe tener como único padre el commit publicado.');
  const diff=await gitWeb('diff','--raw','--no-renames','-z',padre,hijo,'--');
  if (!/^:100644 100644 [a-f0-9]+ [a-f0-9]+ M$/.test(diff.split('\0')[0]) || diff.slice(diff.indexOf('\0'))!=='\0'+path+'\0')
    throw new Error('Debe cambiar solo la ficha reservada y conservar su modo.');
  comprobarBlancos(await gitWeb('show',padre+':'+path),await gitWeb('show',hijo+':'+path));
  const arbol=(await gitWeb('rev-parse',hijo+'^{tree}')).trim();
  const confirmar=async ()=>{
    const vigente=await leer(rutaReserva(dir,key));
    if (JSON.stringify(vigente)!==JSON.stringify(reserva)) throw new Error('Cambió la reserva.');
    const datos=await original(roots,dir,key,ficha,runner);
    if (datos.huella!==huella) throw new Error('Cambió la entrega original.');
    return datos.back;
  };
  return conTurno(roots.back,'rapida',async ()=>{
    const back=await confirmar();
    await conCopia(roots,{back,front:hijo},[],null,async copia=>{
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
    return key+' · PR #'+ficha.pr+' · '+ruta+' · '+caso+' · padre '+padre+' · hijo '+hijo+' · árbol '+arbol;
  },{copia:key,esperaMaxima:600000});
}

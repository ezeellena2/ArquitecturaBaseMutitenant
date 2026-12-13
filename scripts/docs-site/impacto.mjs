// Misma regla sobre los archivos del ticket, el índice de Git y cada commit de CI.
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { git } from '../arneses/comun/git.mjs';

const manual = /^back\/docs\/manual\/(?!pruebas\/)([^/]+)\/[^/]+\.mdx$/;
const test = /(?:^back\/tests\/.+Tests\.cs$|^front\/.+\.(?:test|spec)\.tsx?$|^front\/scripts\/recorrido-usuario-.+\.mjs$)/;
const visible = /^front\/src\/.*(?:\.tsx|\.css|\/locales\/es\/.+\.json)$/;
function producto(r) {
  return /^(?:back\/src\/.+\.(?:cs|resx)|front\/src\/.+\.(?:tsx?|css|json))$/.test(r)
    && !test.test(r) && !/\/(?:test|__tests__|__mocks__|generated|Migrations)\/|\.g\.cs$|\.d\.ts$/.test(r);
}

function area(ruta) {
  const r = ruta.toLowerCase();
  if (/\/(?:forms|formularios|formrecords|formcatalogs)\/|\/forms\w*\.json$/.test(r)) return 'formularios';
  if (/\/whatsapp\//.test(r)) return 'whatsapp';
  if (/\/(assistant|reports)\//.test(r)) return 'asistente';
  if (/\/modules\/integrations\/|\/mcp\//.test(r)) return 'organizacion';
  if (/\/platform\/|\/platform\w+\.json$/.test(r)) return 'plataforma';
  if (/\/(?:identity|auth|account|personal|invitations)\/|\/(?:auth|account|invitations)\.json$/.test(r)) return 'identidad';
  if (/\/(business|storefront|roles|users|companies|organizations|tenancy|public-page|public\/site)\/|\/(roles|users|companies|publicPage|home)\.json$/i.test(r)) return 'organizacion';
  return '*';
}

export function areas(rutas) {
  return [...new Set(rutas.filter(producto).map(area))];
}

function secciones(texto) {
  const limpio = texto.replace(/^---\r?\n[\s\S]*?\r?\n---\r?\n/, '')
    .replace(/<!--[^]*?-->|<Frame\b[^]*?<\/Frame>|<[^>]*>|!\[[^\]]*\]\([^)]+\)/g,'')
    .replace(/\[([^\]]+)\]\([^)]+\)/g,'$1');
  const normal = s => s.replace(/^#+ .*$/gm,'').replace(/[^\p{L}\p{N}]+/gu,' ').trim();
  const partes = limpio.split(/(?=^## )/m);
  const qa = partes.filter(p=>/^## Para probar[ \t]*\r?\n/.test(p));
  return [normal(partes.filter(p=>!/^## (?:Para probar|Seguí con)[ \t]*\r?\n/.test(p)).join('\n')),
    qa.length===1 ? normal(qa[0]) : ''];
}

// Solo cuentan las altas y modificaciones como evidencia. Una eliminación de producto también exige revisión.
export function comprobar(rutas, versiones, motivo='', retiradas=[]) {
  const fuentes = [...rutas,...retiradas].filter(producto);
  if (!fuentes.length) return;
  if (motivo) {
    if (motivo.trim().length < 24 || motivo.trim().split(/\s+/).length < 5)
      throw new Error('QA-interno requiere un motivo concreto que explique por qué no cambia la conducta visible.');
    return;
  }
  for (const repo of new Set(fuentes.map(r=>r.split('/')[0]))) {
    if (!rutas.some(r=>r.startsWith(repo+'/') && test.test(r)))
      throw new Error('Falta una prueba de conducta actualizada en '+repo+'.');
  }
  const guias = rutas.filter(r=>manual.test(r)).map(r=>{
    const [antes,despues] = versiones(r);
    const previas = secciones(antes);
    const actual = secciones(despues);
    return {area:r.match(manual)[1], texto:despues,
      actualizada:actual.every((s,i)=>s.length>=12 && s!==previas[i])};
  });
  for (const a of areas(fuentes)) {
    const candidatas = guias.filter(g=>g.actualizada && (a==='*'||a===g.area));
    if (!candidatas.length) throw new Error('Actualizá el manual en docs/manual/'+a+'/ y su sección «Para probar» en la misma página. Si no cambia la conducta, justificá QA-interno.');
    if (fuentes.some(r=>area(r)===a && visible.test(r)) &&
        !candidatas.some(g=>rutas.some(r=>r.startsWith('back/docs/manual/'+g.area+'/img/') &&
          /\.jpg$/.test(r) && g.texto.includes('src="'+r.slice('back/docs'.length)+'"'))))
      throw new Error('Falta una captura renovada y enlazada en la guía de '+a+'. Usá capturas-manual-funciones.mjs o capturas-manual.mjs.');
  }
}

async function leerGuias(back,rutas,base,destino) {
  const pares=new Map();
  for (const ruta of rutas.filter(r=>manual.test(r))) {
    const archivo=ruta.slice(5);
    const existe=(await git(back,['ls-tree','--name-only',base,'--',archivo])).trim();
    const antes=existe ? await git(back,['show',base+':'+archivo]) : '';
    const despues=destino===undefined ? readFileSync(join(back,archivo),'utf8') : await git(back,['show',(destino??'')+':'+archivo]);
    pares.set(ruta,[antes,despues]);
  }
  return ruta=>pares.get(ruta);
}

export async function comprobarTicket(back,rutas,retiradas,motivo) {
  return comprobar(rutas,await leerGuias(back,rutas,'HEAD',undefined),motivo,retiradas);
}

async function diff(dir,repo,base,fin) {
  const args=['diff','--no-renames','--name-status','-z',...(fin?[base,fin]:['--cached',base]),'--'];
  const fields=(await git(dir,args)).split('\0');
  const vivas=[],bajas=[];
  for(let i=0;i<fields.length-1;i+=2) (fields[i]==='D'?bajas:vivas).push(repo+'/'+fields[i+1]);
  return {vivas,bajas};
}

export async function comprobarCommit(repos,repo,base,fin,mensaje,entrega) {
  const {vivas,bajas}=await diff(repos[repo],repo,base,fin);
  if (![...vivas,...bajas].some(producto)) return;
  const motivo=mensaje.match(/^QA-interno:[ \t]*(.+)$/mi)?.[1]?.trim();
  if (entrega && (entrega.verde.interno || '') !== (motivo || ''))
    throw new Error('La declaración QA-interno no coincide con la entrega verificada.');
  if(motivo) {
    comprobar(vivas,null,motivo,bajas);
    return;
  }
  if(repo==='front') {
    const sha=mensaje.match(/^Manual-QA:[ \t]*([0-9a-f]{40})[ \t]*\r?$/mi)?.[1];
    if (!sha) throw new Error('Esperaba Manual-QA: <SHA completo del commit del back con el manual y su caso de QA>.');
    if ((await git(repos.front,['log','-1','--format=%H','--fixed-strings','--grep='+sha,base])).trim())
      throw new Error('Ese commit de manual ya se usó en el historial del front. Actualizá la tarea y su caso de QA.');
    if (entrega) {
      const manuales=Object.entries(entrega.archivos.back??{}).filter(([ruta])=>ruta.startsWith('docs/manual/'));
      for(const [ruta,blob] of manuales) {
        if (blob && (await git(repos.back,['rev-parse',sha+':'+ruta])).trim()!==blob)
          throw new Error('El manual vinculado no coincide con la entrega de '+ruta);
      }
    }
    base=sha+'^';
    fin=sha;
    const docs=await diff(repos.back,'back',base,fin);
    vivas.push(...docs.vivas.filter(r=>r.startsWith('back/docs/manual/')));
  }
  comprobar(vivas,await leerGuias(repos.back,vivas,base,fin),'',bajas);
}

async function main([repo,modo,valor,fin]) {
  if(!['back','front'].includes(repo)) throw new Error('Indicá back o front.');
  const back=fileURLToPath(new URL('../../',import.meta.url));
  const repos={back,front:process.cwd()};
  const cwd=repos[repo];
  if(modo==='--mensaje') {
    return comprobarCommit(repos,repo,'HEAD',null,readFileSync(valor,'utf8'));
  }
  if(modo!=='--ci'||!/^[a-f0-9]{40}$/.test(fin)) throw new Error('Rango de CI inválido.');
  const base=/^[a-f0-9]{40}$/.test(valor)&&!/^0+$/.test(valor) ? valor : fin+'^';
  const commits=(await git(cwd,['rev-list','--reverse','--no-merges',base+'..'+fin])).trim().split('\n').filter(Boolean);
  for(const sha of commits) {
    const mensaje=await git(cwd,['log','-1','--format=%B',sha]);
    await comprobarCommit(repos,repo,sha+'^',sha,mensaje);
    console.log('Manual y QA comprobados · '+sha.slice(0,10));
  }
}

if(process.argv[1] && resolve(process.argv[1])===fileURLToPath(import.meta.url)) {
  main(process.argv.slice(2)).catch(e=>{console.error(e.message);process.exitCode=1;});
}

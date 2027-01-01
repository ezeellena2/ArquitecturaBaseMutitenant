// Dos altas de traducciones en una copia del ticket. El primer guardado de la principal nunca se traslada.
import { readFileSync, existsSync } from 'node:fs';
import { join } from 'node:path';
import { git } from '../comun/git.mjs';
import { huellaIndividual } from './devolucion.mjs';
import { carpeta } from './renovar-bases.mjs';

export const rutasTarjetas = ['es','en'].map(i=>'front/src/modules/assistant/locales/'+i+'/assistant.json');
export const pruebaTarjetas = 'src/modules/assistant/components/AssistantActionCard.test.tsx';
const consultar = (cwd,...args)=>git(cwd,['--no-replace-objects','--no-optional-locks',...args]);
const texto = bytes=>new TextDecoder('utf-8',{fatal:true,ignoreBOM:true}).decode(bytes).replaceAll('\r\n','\n');
const distinto = ()=>{ throw new Error('Solo se permiten las dos altas de tarjetas de Formularios por idioma.'); };

// Reconstruir el texto esperado conserva orden, espacios y todo el contenido fuera de las dos altas.
// Comparar solo objetos parseados permitiría claves duplicadas.
function comprobarAltas(base,actual) {
  const original=JSON.parse(base).actionCard.actions;
  const acciones=JSON.parse(actual).actionCard?.actions;
  let esperado=base;
  for(const id of ['forms','formcatalogs']) {
    const edit=acciones?.[id]?.icon?.edit;
    const campos=['name','open','applied','appliedLink','target','noPermission','noTarget'];
    const valido=s=>typeof s==='string' && s.trim();
    if(!original[id] || Object.hasOwn(original[id],'icon') || !edit || Object.keys(edit).length!==campos.length+1 ||
        !campos.every(k=>valido(edit[k])) || !valido(edit.fields?.icon) || !valido(edit.fields.remove) ||
        Object.keys(edit.fields).length!==2) distinto();
    const inicio='      "'+id+'": {\n';
    const bloque=JSON.stringify({icon:{edit}},null,2).split('\n').slice(1,-1).map(l=>'      '+l).join('\n');
    const tarjeta=esperado.indexOf('  "actionCard": {\n');
    const grupo=esperado.indexOf('    "actions": {\n',tarjeta);
    const indice=esperado.indexOf(inicio,grupo);
    if(tarjeta<0 || grupo<0 || indice<0) distinto();
    const pos=indice+inicio.length;
    esperado=esperado.slice(0,pos)+bloque+',\n'+esperado.slice(pos);
  }
  if(actual!==esperado) distinto();
}

export async function reservarTarjetas(roots,reserva,local,args,archivo,dir) {
  const [copia,rama,back,front,...huellas]=args;
  if(!/^[\w-]+$/.test(copia) || !new RegExp('^codex/'+reserva.key.toLowerCase()+'-[a-z0-9-]+$').test(rama) ||
      huellas.length!==2 || !huellas.every(h=>/^[a-f0-9]{64}$/i.test(h)))
    throw new Error('Indicá copia, rama, las dos bases y las huellas SHA-256 de los originales es y en.');
  if(reserva.tarjetas || reserva.devolucion || reserva.reanudacion || reserva.verificado || reserva.entregado ||
      ['entrega','devuelta'].some(n=>existsSync(join(dir,reserva.key+'.'+n+'.json'))) ||
      !reserva.rutas.some(r=>r.startsWith('front/src/modules/forms/')) ||
      rutasTarjetas.some(r=>!reserva.previas.includes(r) || reserva.rutas.some(p=>p.toLowerCase()===r.toLowerCase())))
    throw new Error('Se requiere reserva previa de Formularios, sin entrega y con ambos cambios ajenos previos.');
  if(reserva.renovacion && (reserva.renovacion.pedido.copia!==copia || reserva.renovacion.pedido.rama!==rama))
    throw new Error('La copia no coincide con la renovación.');
  const tarjetas={copia,rama,bases:{back,front},huellas:huellas.map(h=>h.toLowerCase())};
  await leerTarjetas(roots,{...reserva,tarjetas},local,archivo,true);
  return tarjetas;
}

async function comprobarBasesTarjetas(roots,bases) {
  for(const repo of ['back','front']){
    const refs=(await consultar(roots[repo],'rev-parse','HEAD','refs/remotes/origin/main')).trim().split(/\r?\n/);
    if(refs.length!==2 || refs.some(v=>v!==bases[repo]) ||
        (await consultar(roots[repo],'branch','--show-current')).trim()!=='main')
      throw new Error('La base de tarjetas debe coincidir con main y origin/main.');
  }
}

export async function leerTarjetas(roots,reserva,local,archivo,inicial=false) {
  const fuentes=new Map();
  if(!reserva.tarjetas) return fuentes;
  const {copia,rama,bases,huellas}=reserva.tarjetas;
  if(['back','front'].some(k=>bases[k]!==reserva.bases[k] || bases[k]!==local.bases[k]))
    throw new Error('Cambió la base de tarjetas. Revisá el traslado antes de ampliar.');
  await comprobarBasesTarjetas(roots,bases);
  const front=carpeta(roots,copia,'front');
  if((await consultar(front,'branch','--show-current')).trim()!==rama ||
      (await consultar(front,'rev-parse','HEAD')).trim()!==bases.front)
    throw new Error('Copia de tarjetas fuera de la rama o base aprobada.');
  for(const [i,r] of rutasTarjetas.entries()){
    const rel=r.slice(6);
    const previa=readFileSync(archivo(roots,r));
    if((!inicial && !reserva.rutas.includes(r)) || local.estados.get(r)!==' M' || huellaIndividual(previa)!==huellas[i] ||
        await consultar(roots.front,'diff','--cached','--name-only',bases.front,'--',rel))
      throw new Error('Cambió la huella o el índice de la principal en '+r);
    const base=await consultar(roots.front,'show',bases.front+':'+rel);
    const antes=JSON.parse(base).operations.firstSave, despues=JSON.parse(texto(previa)).operations?.firstSave;
    const linea=s=>'"firstSave": '+JSON.stringify(s);
    if(typeof antes!=='string' || typeof despues!=='string' || antes===despues ||
        base.replace(linea(antes),()=>linea(despues))!==texto(previa))
      throw new Error('Cambio previo distinto de operations.firstSave en '+r);
    const nombre=archivo({front},r);
    const bytes=readFileSync(nombre);
    const entrada=await consultar(front,'ls-files','--stage','--',rel);
    const blob=/^100644 ([a-f0-9]{40}) 0\t[^\r\n]+\r?\n$/.exec(entrada)?.[1];
    if(!blob || texto(bytes)!==await consultar(front,'cat-file','blob',blob))
      throw new Error('La tarjeta no coincide con el índice de la copia en '+r);
    if(inicial){
      if(texto(bytes)!==base) throw new Error('Reservá las tarjetas antes de editarlas.');
    } else {
      comprobarAltas(base,texto(bytes));
      fuentes.set(r,{front,nombre,bytes,blob});
    }
  }
  return fuentes;
}

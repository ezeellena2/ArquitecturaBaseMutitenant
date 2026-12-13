import { appendFile, mkdir, readFile } from 'node:fs/promises';
import { join } from 'node:path';
import { consumoDe as codex } from '../comun/motores/codex.mjs';
import { consumoDe as claude } from '../comun/motores/claude.mjs';

export async function registrar(dir,key,tipo,datos={}) {
  await mkdir(dir,{recursive:true});
  await appendFile(join(dir,'metricas.jsonl'),JSON.stringify({key,tipo,fecha:Date.now(),...datos})+'\n',{mode:0o600});
}

// Solo se guardan contadores. Una segunda lectura de la misma sesión reemplaza la medición anterior.
export function consumo(motor,sesion,entrada) {
  if (!/^[\w-]{1,60}$/.test(sesion??'') || !['claude','codex','manual'].includes(motor))
    throw new Error('Indicá claude, codex o manual y un identificador de sesión sin datos personales.');
  let dato;
  if (motor==='codex') dato=codex(entrada);
  else {
    let json;
    try { json=JSON.parse(entrada); } catch { throw new Error('El consumo requiere un objeto JSON válido.'); }
    if (motor==='manual') dato=json;
    else if (Number.isSafeInteger(json?.usage?.input_tokens) && Number.isSafeInteger(json?.usage?.output_tokens))
      dato=claude(json);
  }
  const {tokensEntrada,tokensSalida,costoUsd=null} = dato??{};
  if (![tokensEntrada,tokensSalida].every(x=>Number.isSafeInteger(x) && x>=0) ||
      (costoUsd!==null && (!Number.isFinite(costoUsd) || costoUsd<0))) throw new Error('Consumo incompleto o inválido.');
  return {motor,sesion,tokensEntrada,tokensSalida,costoUsd};
}

export function resumir(eventos) {
  const tickets = new Map();
  for (const e of eventos) {
    if (!tickets.has(e.key)) tickets.set(e.key,{key:e.key,inicio:null,ms:0,verificaciones:0,fallos:0,
      entregas:0,rojos:0,controlesMs:0,sesiones:new Map(),revisiones:new Map()});
    const t=tickets.get(e.key);
    if (e.tipo==='inicio') t.inicio=e.fecha;
    if (e.tipo==='rojo') t.rojos++;
    if (e.tipo==='verificar') {
      t.verificaciones++;
      if (!e.ok) t.fallos++;
      t.controlesMs+=e.ms;
    }
    if (e.tipo==='entrega' || e.tipo==='liberar') {
      if (e.tipo==='entrega') t.entregas++;
      if (t.inicio!==null) t.ms+=Math.max(0,e.fecha-t.inicio);
      t.inicio=null;
    }
    if (e.tipo==='consumo') t.sesiones.set(e.motor+'/'+e.sesion,e);
    if (e.tipo==='revision') t.revisiones.set(e.vuelta,e.hallazgos);
  }
  const suma = valores => valores.reduce((a,b)=>a+b,0);
  const filas = [];
  let revisados=0, devueltos=0, conConsumo=0, conCosto=0;
  for (const t of tickets.values()) {
    const sesiones = [...t.sesiones.values()], revisiones=[...t.revisiones.values()];
    if (revisiones.length) revisados++;
    if (revisiones.some(n=>n>0)) devueltos++;
    if (sesiones.length) conConsumo++;
    const usd = sesiones.length && sesiones.every(s=>s.costoUsd!==null) ?
      suma(sesiones.map(s=>s.costoUsd)).toFixed(4) : 'sin dato';
    if (usd!=='sin dato') conCosto++;
    filas.push([t.key,t.inicio===null ? (t.ms/60000).toFixed(1) : 'en curso',t.rojos,t.entregas,
      t.verificaciones,t.fallos,(t.controlesMs/1000).toFixed(1),
      revisiones.length ? suma(revisiones) : 'sin dato',revisiones.length ? revisiones.filter(n=>n>0).length : 'sin dato',
      sesiones.length ? suma(sesiones.map(s=>s.tokensEntrada+s.tokensSalida)) : 'sin dato',usd].join(' | '));
  }
  return ['Jira | min transcurridos | rojos | entregas | verificaciones | fallidas | s de controles | hallazgos | devoluciones | tokens informados | USD informados',
    ...filas,filas.length+' tickets medidos. '+devueltos+' con devoluciones de '+revisados+' revisados.',
    conConsumo+' con tokens informados y '+conCosto+' con costo para todas las sesiones informadas. El tiempo incluye esperas.'].join('\n');
}

export async function metricas(dir,key) {
  let texto;
  try { texto=await readFile(join(dir,'metricas.jsonl'),'utf8'); }
  catch(e) { if(e.code!=='ENOENT') throw e; texto=''; }
  return resumir(texto.split('\n').filter(Boolean).map(l=>JSON.parse(l)).filter(e=>!key || e.key===key));
}

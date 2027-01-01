import { carpeta, claveDeRuta, enRepo, esPlan, esSpec, referencias } from '../comun/planes.mjs';
import { posix, win32, resolve } from 'node:path';
import { existsSync, readFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { programa } from './etapas.mjs';
export { programa };

// Se conserva el orden editorial, no se impone un orden artificial entre ramas independientes.
export function evaluar(filas) {
  const porId = new Map(filas.map(f=>[f.id,f]));
  for (const campo of ['id','plan','spec','tickets']) {
    const vistos = new Set();
    for (const f of filas) {
      if (!f.id || !Array.isArray(f.requiere)) throw new Error('Etapa sin clave o requisitos');
      for (const valor of [f[campo]].flat().filter(Boolean)) {
        if (vistos.has(valor)) throw new Error(campo+' repetido: '+valor);
        vistos.add(valor);
      }
    }
  }
  const visitadas = new Set();
  function visitar(id, rama) {
    if (visitadas.has(id)) return;
    if (rama.includes(id)) throw new Error('Ciclo: '+[...rama,id].join(' → '));
    const f = porId.get(id);
    if (!f) throw new Error('Requisito desconocido: '+[...rama,id].join(' → '));
    for (const anterior of f.requiere) visitar(anterior,[...rama,id]);
    visitadas.add(id);
  }
  for (const f of filas) visitar(f.id,[]);
  return filas.map(f=>{
    if (!['verificada','código listo','pendiente','externa','en curso'].includes(f.estado))
      throw new Error('Estado desconocido para '+f.id);
    const faltan = f.requiere.filter(id=>porId.get(id).estado!=='verificada');
    if (f.estado==='verificada' && faltan.length)
      throw new Error(f.id+' verificada con requisitos pendientes: '+faltan.join(', '));
    return {...f,faltan};
  });
}

const etapas = evaluar(programa);
export const pausa = etapas.find(f=>f.id==='ASIGNAR').faltan;
export const avisoPausa = (faltan=pausa) => faltan.length
  ? 'Nuevas reservas en pausa · faltan '+faltan.join(', ')+'. Solo análisis de candidatos.' : '';
const porTicket = new Map(etapas.flatMap(f=>f.tickets.map(k=>[k,f])));
export function porSpec(ruta) {
  const archivo = enRepo(ruta);
  if (esSpec(archivo)) {
    const principal = etapas.find(f=>f.spec && carpeta(f.spec)===posix.dirname(archivo));
    if (!principal) return undefined;
    // Una parte puede seguir pendiente aunque ya se haya aprobado la spec principal.
    const clave = posix.basename(archivo,'.md').replace(/^spec/,principal.spec);
    return etapas.find(f=>f.spec===clave) ?? principal;
  }
  if (!ruta.startsWith('docs/plans/formularios/') || !ruta.endsWith('.md')) return undefined;
  const nombre = win32.basename(ruta,'.md');
  return etapas.find(f=>f.spec && (nombre===f.spec || nombre.startsWith(f.spec+'-parte-')));
}
export function faltanParaTicket(key) {
  return porTicket.get(key)?.faltan ?? [];
}

export function porPlan(ruta) {
  const clave = claveDeRuta(ruta);
  const archivo = enRepo(ruta);
  return etapas.find(f=>f.plan===clave && (!esPlan(archivo) || archivo===carpeta(clave)+'/plan.md'));
}

export function declaraciones(texto, spec, plan) {
  if (plan && esPlan(enRepo(plan))) {
    const dir = carpeta(spec);
    // Una línea Spec también puede enlazar revisiones y contratos de referencia.
    const rutas = referencias(texto,plan).filter(a=>esSpec(a) || /^docs\/plans\/formularios\/[^/]+\.md$/.test(a));
    const anexos = porPlan(plan)?.anexos ?? [];
    const faltantes = ['spec.md',...anexos.map(a=>'spec-parte-'+a+'.md')]
      .map(n=>dir+'/'+n).filter(r=>!rutas.includes(r));
    const propias = Boolean(dir) && !faltantes.length &&
      rutas.every(a=>esSpec(a) && a.startsWith(dir+'/spec'));
    const nombres = rutas.map(a=>posix.basename(a,'.md').replace(/^spec/,spec));
    return { propias, nombres, faltantes };
  }
  const linea = texto.split(/\r?\n/).find(l=>/\bSpec:/.test(l)) ?? '';
  const nombres = [...linea.matchAll(/\(formularios\/([\w-]+)\.md\)/g)].map(m=>m[1]);
  const propias = nombres.includes(spec) && nombres.every(s=>s===spec || s.startsWith(spec+'-parte-'));
  return { propias, nombres };
}

export function comprobarPlan(ruta) {
  const fase = porPlan(ruta);
  if (!fase) throw new Error('Plan sin registrar en el programa: '+ruta);
  if (fase.faltan.length) throw new Error(fase.id+' espera '+fase.faltan.join(', '));
  if (fase.estado==='verificada') throw new Error(fase.id+' ya verificada');
  return fase.id;
}

async function iniciar(ruta) {
  const clave = comprobarPlan(ruta);
  const plan = resolve(carpeta(porPlan(ruta).plan), 'plan.md');
  if (resolve(ruta)!==plan || !existsSync(plan)) throw new Error('Falta el plan registrado en docs/plans');
  const texto = readFileSync(plan,'utf8');
  const { terminado } = await import('../alinear-etapas/preguntas.mjs');
  if (terminado(texto)) throw new Error('No se inicia una entrega sobre un plan cerrado o un insumo');
  const {spec} = porPlan(plan);
  if (spec) {
    const {propias,nombres,faltantes} = declaraciones(texto,spec,plan);
    const ausentes = nombres.map(s=>carpeta(spec)+'/spec'+s.slice(spec.length)+'.md')
      .filter(r=>!existsSync(resolve(r)));
    if (!propias || ausentes.length)
      throw new Error(['Comprobar la spec de '+clave+' y sus partes',...faltantes,...ausentes].join(' · '));
  }
  const { ejecutar } = await import('../alinear-etapas/premisas.mjs');
  if (await ejecutar(process.cwd(),[ruta,'--verificar'],console.error))
    throw new Error('Completá los diez pasos antes de iniciar o retomar. Usá premisas.mjs '+ruta+' --actualizar');
  console.log('Habilitado '+clave);
}

if (process.argv[1] && import.meta.url===pathToFileURL(resolve(process.argv[1])).href) {
  const [accion,ruta] = process.argv.slice(2);
  if (accion==='--json') console.log(JSON.stringify(etapas));
  else if (accion==='--plan' && ruta) {
    iniciar(ruta).catch(error=>{ console.error(error.message); process.exitCode=1; });
  } else if (accion) {
    console.error('Uso: programa.mjs [--json | --plan <ruta>]');
    process.exitCode=1;
  } else {
    for (const f of etapas) console.log([f.id,f.nombre,f.estado,f.faltan.length?'espera '+f.faltan.join(', '):''].join(' · '));
  }
}

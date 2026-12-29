/** Comparte la lectura del plan entre el índice, el PR y alinear-etapas. Solo avisa. */
import { posix } from 'node:path';
import { enlaces, filasDeTabla, lineas } from '../comun/markdown.mjs';
import { esPlan } from '../comun/planes.mjs';
import { porPlan } from '../coordinador/programa.mjs';
import { lineaDeEstado } from '../estado-docs/clases.mjs';
import { estado, terminado } from './preguntas.mjs';
import { PLAN } from './etapas.mjs';

const visible = s=>s.replace(/\[([^\]]+)\]\([^)]+\)/g,'$1').replace(/[*\x60]/g,'').trim();
const hecha = /^(?:🟢|✅|(?:ya )?(?:hech|integrad|cerrad|terminad|completad|verificad)[ao]s?\b)/i;
const rutaPlan = (base,ruta)=>posix.join(posix.dirname(base),ruta);
export const planesEnHoja = hoja=>enlaces(hoja).map(e=>rutaPlan(PLAN,e.ruta)).filter(esPlan);

function entregas(archivo,texto) {
  const filas = new Map();
  let familia;
  let columna = -1, situacion = -1, anterior;
  for (const {linea,celdas} of filasDeTabla(texto)) {
    if (linea!==anterior+1) {
      columna = celdas.findIndex(c=>/^(Entrega|Fase)$/i.test(visible(c)));
      if (celdas[0]==='Ticket' && celdas.includes('Alcance')) columna=0;
      familia = columna>=0 && /^fase$/i.test(visible(celdas[columna])) ? 'Fase' : 'Entrega';
      situacion = celdas.findIndex(c=>/^estado$/i.test(visible(c)));
      anterior = linea+1; // La fila separadora no la devuelve filasDeTabla.
      continue;
    }
    anterior = linea;
    const celda = celdas[columna];
    if (!celda) continue;
    const etiqueta = visible(celda).replace(/\s+\([BFK]\d[^)]*\)$/,'');
    const codigo = etiqueta.split(/\s+·\s+/)[0].replace(/^Entrega\s+/i,'');
    const id = /^\d+$/.test(codigo) ? familia+' '+codigo : codigo;
    const titulo = /^\d+\b/.test(etiqueta) ? etiqueta.replace(/^\d+/,id) : etiqueta;
    const destino = enlaces(celda)[0]?.ruta;
    const verificada = destino && porPlan(rutaPlan(archivo,destino))?.estado==='verificada';
    const avance = visible(celdas[situacion]??'');
    const lista = avance ? hecha.test(avance) && !/parcial|pendiente|falta/i.test(avance) :
      verificada || celdas.some(c=>/^Integrad[ao] en #\d+/i.test(visible(c)));
    filas.set(titulo,{linea,id,titulo,lista});
  }
  for (const {n,contenido,codigo} of lineas(texto)) {
    const m = !codigo && visible(contenido).match(/^#{2,4} (Entrega \d+[a-z]?)\b(.*)/i);
    if (m && ![...filas.values()].some(f=>f.id===m[1])) filas.set(m[1],{linea:n,id:m[1],titulo:m[1]+m[2]});
  }
  return [...filas.values()];
}

// En una guía de coordinación solo cuenta la lista vigente, no su historial ni lo de después del corte.
export function listaVigente(guia) {
  const bloque = guia.match(/^### Terminar lo empezado\b[^\n]*\n([\s\S]*?)(?=^###? |(?![\s\S]))/m);
  return (bloque?.[1]??guia).replace(/\]\((?:\.\.\/)+docs\/plans\//g,'](');
}

function referencias(archivo,hoja) {
  const propias = [], comunes = [];
  let grupo;
  for (const {contenido,codigo} of lineas(hoja)) {
    if (codigo || /^\s*(?:[-*|] )?(?:🟢|✅)/u.test(contenido)) continue;
    const planes = planesEnHoja(contenido);
    if (/^\*\*\d+\. |^#{2,5} /.test(contenido) || /^\[/.test(contenido) && planes.length) grupo = planes;
    const contexto = planes.length ? planes : grupo;
    const texto = visible(contenido).replace(/\b([A-Z]+\d+) ([A-Z]) y ([A-Z])\b/g,'$1 $2 y $1 $3');
    if (contexto?.includes(archivo)) propias.push(texto);
    else if (!contexto?.length) comunes.push(texto);
  }
  return {propias,comunes};
}

function figura({id,titulo},{propias,comunes},repetida) {
  if (repetida) {
    const parte = titulo.split(' · ')[1]?.toLowerCase();
    return propias.some(l=>l.split(/[^A-Za-z0-9]+/).includes(id) && parte && l.toLowerCase().includes(parte));
  }
  if (/^KAN-\d+$/.test(id)) return propias.some(l=>new RegExp('\\b'+id.slice(4)+'\\b').test(l)) ||
    comunes.some(l=>new RegExp('\\b'+id+'\\b').test(l));
  const numero = id.match(/^(Entrega|Fase) (\d+)$/i);
  if (numero) {
    const nombre = titulo.split(' · ')[1];
    const lista = new RegExp('\\b'+numero[1]+'s?\\s+(\\d+(?:(?:,\\s*| y )\\d+)*)','ig');
    return propias.some(l=>[...l.matchAll(lista)].some(m=>m[1].split(/\D+/).includes(numero[2])) ||
      (nombre?.length>=6 && l.toLowerCase().includes(nombre.toLowerCase())));
  }
  const clave = id.match(/^([A-Z]+)(\d+)(?:\s*([A-Za-z]))?$/);
  if (!clave) return propias.some(l=>l.toLowerCase().includes(id.toLowerCase()));
  const [,prefijo,n,sufijo] = clave;
  const token = new RegExp('\\b'+prefijo+n+(sufijo?'\\s*'+sufijo:'')+'\\b','i');
  const rango = new RegExp('\\b'+prefijo+'(\\d+)\\s*(?:a|[–-])\\s*'+prefijo+'(\\d+)\\b','gi');
  return [...propias,...comunes].some(l=>token.test(l) || (!sufijo &&
    [...l.matchAll(rango)].some(([,a,b])=>Number(a)<=Number(n) && Number(n)<=Number(b))));
}

export function faltantes(archivo,texto,hoja) {
  if (!texto || terminado(texto)) return [];
  const filas = entregas(archivo,texto);
  if (estado(texto)!=='en curso' && !filas.some(f=>f.lista)) return [];
  const refs = referencias(archivo,hoja);
  const aviso = (linea,motivo)=>({archivo,linea,aviso:true,tipo:'documentacion',real:'Hoja de ruta · '+motivo});
  if (!filas.length && porPlan(archivo)?.estado==='verificada') return [];
  if (!filas.length) return [aviso(1,'revisá a mano las entregas del plan en curso sin tabla ni títulos de entrega')];
  const resumen = lineaDeEstado(texto)?.texto ?? '';
  const completas = resumen.split(/[.;·]/).filter(s=>/integradas?\b|integrados?\b|se corrigió/i.test(s) && !/pendiente|falta|parcial|no /i.test(s));
  return filas.filter(f=>{
    if (f.lista) return false;
    const repetida = filas.some(otra=>otra!==f && otra.id===f.id);
    if (!repetida && /^(?:KAN-)?[A-Z]*\d+[a-z]?$/i.test(f.id) && completas.some(s=>
      s.match(/\b(?:KAN-)?[A-Z]*\d+[a-z]?\b/g)?.includes(f.id) ||
      [...s.matchAll(/\bKAN-(\d+) a (?:KAN-)?(\d+)\b/g)].some(([,a,b])=>
        /^KAN-/.test(f.id) && +a<=Number(f.id.slice(4)) && Number(f.id.slice(4))<=+b))) return false;
    return !figura(f,refs,repetida);
  }).map(f=>aviso(f.linea,
    'no se identificó '+f.titulo+' · agregá la referencia o comprobá si ya se completó'));
}

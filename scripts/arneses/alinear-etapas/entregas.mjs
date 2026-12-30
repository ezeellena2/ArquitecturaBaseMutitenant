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
    const ruta = destino && rutaPlan(archivo,destino);
    const hijo = esPlan(ruta) ? ruta : undefined;
    const avance = visible(celdas[situacion]??'');
    const lista = avance ? hecha.test(avance) && !/parcial|pendiente|falta/i.test(avance) :
      celdas.some(c=>/^Integrad[ao] en #\d+/i.test(visible(c))) || undefined;
    filas.set(titulo,{linea,id,titulo,lista,hijo});
  }
  for (const {n,contenido,codigo} of lineas(texto)) {
    const m = !codigo && visible(contenido).match(/^#{2,4} (Entrega \d+[a-z]?)\b(.*)/i);
    if (m && ![...filas.values()].some(f=>f.id===m[1])) filas.set(m[1],{linea:n,id:m[1],titulo:m[1]+m[2]});
  }
  return [...filas.values()];
}

// En una guía de coordinación solo cuenta la lista vigente, no su historial ni lo de después del corte.
export function listaVigente(guia) {
  const bloque = guia.match(/^###? Terminar lo empezado\b[^\n]*\n([\s\S]*?)(?=^###? |(?![\s\S]))/m);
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
    // La descripción de un enlace se corta al llegar al plan siguiente.
    const partes = planes.length>1 ? contenido.split(/(?=\[[^\]]*\]\([^\s)]+\/plan\.md(?:#[^)]*)?\))/) : [contenido];
    for (const parte of partes) {
      const vinculos = partes.length>1 ? planesEnHoja(parte) : contexto;
      const texto = visible(parte).replace(/\b([A-Z]+\d+) ([A-Z]) y ([A-Z])\b/g,'$1 $2 y $1 $3');
      if (vinculos?.length===1 && vinculos[0]===archivo) propias.push(texto);
      else if (!contexto?.length) comunes.push(texto);
    }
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

// El verbo acredita solo su entrega o lista inmediata. Otros hitos de la oración pueden seguir abiertos.
function cierresDelResumen(texto) {
  const resumen = visible(lineaDeEstado(texto)?.texto ?? '');
  const claves = new Set();
  const rangos = [];
  for (const parte of resumen.split(/[.;·]/)) {
    for (const [,id] of parte.matchAll(/\b((?:[Ee]ntrega|[Ff]ase) \d+|[A-Z]+\d+[a-z]?|KAN-\d+)\s+(?:ya )?(?:integrad|verificad|cerrad)[oa]\b(?!\s+(?:parcial|en parte))/g))
      claves.add(id.toUpperCase());
    for (const [,id] of parte.matchAll(/(?<!no )\bse corrigió (KAN-\d+)\b(?!\s+parcial)/g)) claves.add(id);
    for (const [,a,b] of parte.matchAll(/\bKAN-(\d+) a (?:KAN-)?(\d+) integrados\b(?!\s+parcial)/g)) rangos.push([Number(a),Number(b)]);
    const grupo = parte.match(/\b([A-Z]+\d+[a-z]?(?:(?:, | y )[A-Z]+\d+[a-z]?)*(?: y \p{Ll}+)?) integrad[oa]s\b(?!\s+parcial)/u);
    if (grupo) for (const id of grupo[1].match(/[A-Z]+\d+[a-z]?/g)) claves.add(id.toUpperCase());
  }
  return id=>claves.has(id.toUpperCase()) || (/^KAN-\d+$/.test(id) && rangos.some(([a,b])=>a<=Number(id.slice(4)) && Number(id.slice(4))<=b));
}

// En el índice y en un PR sólo se usan los planes hijos de esa revisión. No se ejecuta su catálogo.
export async function estadosDeHijos(archivo,texto,leer) {
  const hijos = new Map();
  if (texto && !terminado(texto)) for (const {hijo} of entregas(archivo,texto)) {
    if (hijo && !hijos.has(hijo)) hijos.set(hijo,estado(await leer(hijo)));
  }
  return ruta=>hijos.get(ruta);
}

export function faltantes(archivo,texto,hoja,hito=ruta=>porPlan(ruta)?.estado) {
  if (!texto || terminado(texto)) return [];
  const filas = entregas(archivo,texto);
  const cerrada = cierresDelResumen(texto);
  let iniciado = estado(texto)==='en curso';
  for (const f of filas) {
    const avance = f.hijo && hito(f.hijo);
    const enResumen = cerrada(f.id);
    f.repetida = filas.some(otra=>otra!==f && otra.id===f.id);
    f.lista ??= ['cerrado','verificada'].includes(avance) || (!f.repetida && enResumen);
    if (f.lista || enResumen || avance==='en curso') iniciado=true;
  }
  if (!iniciado) return [];
  const refs = referencias(archivo,hoja);
  const aviso = (linea,motivo)=>({archivo,linea,aviso:true,tipo:'documentacion',real:'Hoja de ruta · '+motivo});
  if (!filas.length && hito(archivo)==='verificada') return [];
  if (!filas.length) return [aviso(1,'revisá a mano las entregas del plan en curso sin tabla ni títulos de entrega')];
  return filas.filter(f=>!f.lista && !figura(f,refs,f.repetida)).map(f=>aviso(f.linea,
    'no se identificó '+f.titulo+' · agregá la referencia o comprobá si ya se completó'));
}

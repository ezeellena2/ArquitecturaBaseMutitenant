/** Crea o actualiza únicamente el plan elegido. Verificar y revisar el cierre son operaciones de lectura. */
import { mkdir, readFile, realpath, writeFile } from 'node:fs/promises';
import { statSync } from 'node:fs';
import { dirname, posix, relative, resolve, sep } from 'node:path';
import { pathToFileURL } from 'node:url';
import { esPlan } from '../comun/planes.mjs';
import { cabecera, catalogo, estado, evaluar, idTarea, plantilla, resumen, tablas, terminado } from './preguntas.mjs';

const registro = 'tests/ArquitecturaBaseMultitenant.ArchitectureTests/CommonPieces.txt';
const marca = /^> Premisas · 🔴 \d+ · 🟡 \d+$/m;
const fila = celdas=>'| '+celdas.join(' | ')+' |';

function respuestasDe(area, texto) {
  const respuestas = new Map();
  if (!area) return respuestas;
  for (const linea of texto.split(/\r?\n/)) {
    if (!linea.trim() || /^\s*#/.test(linea)) continue;
    const [pieza,quien,decision,...resto] = linea.split('|').map(s=>s.trim());
    if (quien!==area) continue;
    const detalle = resto.join('\\|');
    // Una misma área puede tener pantallas con y sin confirmación. El antecedente solo orienta.
    if (pieza==='vista') {
      respuestas.set(pieza,['','','Área · '+decision+' · '+detalle]);
      continue;
    }
    const kan = detalle.match(/\bKAN-\d+\b/)?.[0];
    if (decision==='sí') respuestas.set(pieza,['Sí','',detalle]);
    if (decision==='no') respuestas.set(pieza,['No',detalle,'']);
    if (decision==='pendiente') respuestas.set(pieza,['Después',kan ? kan+' · '+detalle : detalle,'']);
  }
  if (!respuestas.size) throw new Error('Área ausente de CommonPieces.txt · '+area);
  return respuestas;
}

function nueva(p,ruta,respuestas) {
  const fuente = posix.relative(posix.dirname(ruta),'docs/rules/'+p.fuentes[0]);
  const pregunta = (p.opcional?'☆ ':'★ ')+'['+p.titulo+']('+fuente+')';
  if (p.piezas.length>1) {
    const referencias = p.piezas.filter(pieza=>respuestas.has(pieza))
      .map(pieza=>[pieza,...respuestas.get(pieza)].filter(Boolean).join(' · '));
    return fila([pregunta,'','',referencias.join(' / '),'','']);
  }
  const [decision,motivo,ejemplo] = respuestas.get(p.piezas[0]) ?? ['','',''];
  return fila([pregunta,decision,motivo,ejemplo,'','']);
}

// Una tarea está en su propia fila. Mantener identificadores previos aunque se agreguen preguntas.
function numerar(texto,salto) {
  const datos = tablas(texto).flatMap(t=>t.datos);
  const ids = new Set(datos.map(f=>idTarea(f.celdas[2])));
  const lineas = texto.split(salto);
  let n = 0;
  for (const {linea,celdas} of datos) {
    const [,decision,motivo] = celdas;
    if (celdas.length!==6 || decision.toLowerCase()!=='sí' || !motivo || idTarea(motivo)) continue;
    do { n++; } while (ids.has('T'+n));
    celdas[2] = 'T'+n+' · '+motivo;
    lineas[linea-1] = fila(celdas);
  }
  return lineas.join(salto);
}

export function generar(texto,lista,{ruta,titulo,area,registro}) {
  if (terminado(texto)) throw new Error('No se modifica un plan cerrado ni un insumo');
  const salto = texto.includes('\r\n') ? '\r\n' : '\n';
  const respuestas = respuestasDe(area,registro);
  if (!texto) texto = '# '+titulo+salto+salto+'**Estado:** pendiente'+salto;
  const secciones = tablas(texto);
  const lineas = texto.split(salto);
  const faltantes = [];
  for (const paso of [...lista].reverse()) {
    const existente = secciones.find(s=>s.titulo===paso.titulo);
    const nuevas = paso.preguntas.filter(p=>!existente?.datos.some(d=>d.titulo===p.titulo))
      .map(p=>nueva(p,ruta,respuestas));
    if (!existente) {
      faltantes.unshift('## '+paso.titulo,'',cabecera,'|---|---|---|---|---|---|',...nuevas,'');
    } else if (existente.inicio && nuevas.length) {
      lineas.splice(existente.datos.at(-1)?.linea ?? existente.inicio+1,0,...nuevas);
    }
  }
  if (faltantes.length) lineas.push('',...faltantes);
  let plan = numerar(lineas.join(salto),salto);
  const cuenta = '> '+resumen(evaluar(plan,lista));
  if (marca.test(plan)) return plan.replace(marca,cuenta);
  const cab = plan.split(salto);
  cab.splice(1,0,'',cuenta);
  return cab.join(salto);
}

async function destino(raiz,plan) {
  const ruta = relative(raiz,resolve(raiz,plan)).split(sep).join('/');
  if (!esPlan(ruta)) throw new Error('Elegí docs/plans/<área>/plan.md en este repositorio');
  // Comprobar también el ancestro existente al crear una carpeta nueva.
  let parte = resolve(raiz,ruta);
  while (parte!==raiz) {
    try {
      if (await realpath(parte)!==parte) throw new Error('No se admiten enlaces en la ruta del plan');
      break;
    } catch (error) {
      if (error.code!=='ENOENT') throw error;
      parte = dirname(parte);
    }
  }
  return ruta;
}

export function existeArchivo(raiz,archivo) {
  const destino = archivo.replace(/^front\//,'../ArquitecturaBaseMutitenantFront/');
  return statSync(resolve(raiz,destino),{throwIfNoEntry:false})?.isFile();
}

export async function ejecutar(raiz,[plan,modo,titulo,...opciones],escribir=console.log) {
  const crear = modo==='--crear';
  const edita = crear || modo==='--actualizar';
  if (!crear && titulo) opciones.unshift(titulo);
  if (!plan || (crear && (!titulo?.trim() || /[\n\r]/.test(titulo))) ||
      (!edita && !['--verificar','--cierre'].includes(modo)) ||
      (opciones.length && (!edita || opciones.length!==2 || opciones[0]!=='--area')))
    throw new Error('Indicá la ruta del plan y --crear "Título", --actualizar, --verificar o --cierre');
  raiz = await realpath(raiz);
  const ruta = await destino(raiz,plan);
  const leer = r=>readFile(resolve(raiz,r),'utf8');
  const lista = catalogo(await leer(plantilla));
  const anterior = crear ? '' : await leer(ruta);
  let texto = anterior;
  if (edita) {
    const area = opciones[1];
    texto = generar(anterior,lista,{ruta,titulo,area,registro:area ? await leer(registro) : ''});
    if (crear) await mkdir(dirname(resolve(raiz,ruta)),{recursive:true});
    if (texto!==anterior) await writeFile(resolve(raiz,ruta),texto,{flag:crear?'wx':'w'});
  }
  const faltantes = [];
  const resultado = evaluar(texto,lista,modo==='--cierre' || estado(texto)==='cerrado',(archivo,linea)=>{
    if (!existeArchivo(raiz,archivo)) faltantes.push({linea,real:'no se encontró '+archivo});
  });
  resultado.errores.push(...faltantes);
  escribir(resumen(resultado)+' · '+ruta);
  for (const [tipo,filas] of [['🔴',resultado.errores],['🟡',resultado.avisos]])
    for (const f of filas) escribir(tipo+' '+ruta+':'+f.linea+' · '+f.real);
  return resultado.errores.length ? 2 : 0;
}

if (process.argv[1] && import.meta.url===pathToFileURL(process.argv[1]).href) {
  ejecutar(process.cwd(),process.argv.slice(2)).then(codigo=>{ process.exitCode=codigo; })
    .catch(error=>{ console.error(error.message); process.exitCode=1; });
}

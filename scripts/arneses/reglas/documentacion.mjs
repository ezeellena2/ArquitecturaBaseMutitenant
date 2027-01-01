import { esSpec } from '../comun/planes.mjs';
import { posix } from 'node:path';
import { git } from '../comun/git.mjs';
import { anclas, enlaces, filasDeTabla, secciones } from '../comun/markdown.mjs';
import { clase, ESTADOS_DE_PASO, lineaDeEstado, palabraDe } from '../estado-docs/clases.mjs';

export const esDocumento = ruta => /^docs\/.+\.mdx?$/.test(ruta);
const plantilla = ['Cómo se hace','Prohibido','Copiá de','Lo verifica','Detalle'];

// El dibujo de una ficha (con el renglón en negrita que lo presenta) no cuenta para el tope ni cambia la regla.
const sinDibujos = texto => texto.replace(/(?:^\r?\n)?(?:^\*\*[^\r\n]+:\*\*\r?\n\r?\n)?^```mermaid\r?\n[\s\S]*?^```(?:\r?\n|$)(?:\r?\n)?/gm,'');

function formato(archivo,texto) {
  const fallas = new Map();
  const falta = (clave,real,linea = 1,aviso = false) => fallas.set(clave,{linea,real,aviso});
  const tipo = clase(archivo);
  if (/^docs\/manual\/[^/]+\/(?!index\.mdx$)[^/]+\.mdx$/.test(archivo)) {
    const casos = secciones(texto).filter(s=>s.titulo === 'Para probar');
    if (casos.length !== 1 || !casos[0].lineas.some(l=>l.contenido.trim()))
      falta('caso','Agregá una sección «Para probar» con el caso y su resultado esperado.',casos[0]?.linea);
  } else if (tipo === 'de-paso' || tipo === 'vivo') {
    const estado = lineaDeEstado(texto);
    if (tipo === 'vivo') {
      if (estado) falta('vivo','Un documento vivo describe lo vigente. Revisá si corresponde declarar Estado.',estado.linea,true);
    } else if (!estado || !ESTADOS_DE_PASO.includes(palabraDe(estado)))
      falta(estado ? 'invalido' : 'sin-estado','Debajo del título indicá el estado del plan o insumo según la ficha de documentación.',estado?.linea);
    else if (palabraDe(estado) === 'insumo' && !estado.texto.includes('se retira cuando'))
      falta('retiro','Indicá cuándo se retira el insumo con «se retira cuando …».',estado.linea);
  }
  if (tipo === 'vivo' && archivo.startsWith('docs/rules/')) {
    const filas = sinDibujos(texto).replace(/\r?\n$/,'').split(/\r?\n/);
    if (filas.length > 60) falta('largo','La ficha admite hasta 60 líneas sin contar el dibujo. Pasá el detalle a una guía.',61);
    if (!filas[0].startsWith('# ')) falta('titulo','Empezá la ficha con un título de nivel 1.');
    if (!filas.some(l=>l.startsWith('**Regla:**'))) falta('regla','Agregá **Regla:** a la ficha.');
    const lista = filas.filter(l=>l.startsWith('## ')).map(l=>l.slice(3));
    if (lista.length !== plantilla.length || plantilla.some((s,i)=>s !== lista[i]))
      falta('secciones','Usá las secciones de la ficha en orden. '+plantilla.join(' · ')+'.');
  }
  return fallas;
}

// La plantilla deja las referencias y las pruebas a partir de «Copiá de».
function cambioDeRegla(antes, despues) {
  const criterios = texto => sinDibujos(texto ?? '').split(/^## Copiá de[ \t]*\r?$/m,1)[0]
    .replace(/^# .*\r?\n/,'').trim().replace(/\s+/g,' ');
  return criterios(antes) !== criterios(despues);
}

function primeraDiferencia(antes, despues) {
  if (!antes) return 1;
  const a = antes.split(/\r?\n/), b = despues.split(/\r?\n/);
  let i = 0;
  while (i < b.length && a[i] === b[i]) i++;
  return Math.min(i+1,b.length);
}

// Las referencias de una spec partida pueden vivir en otra página. Solo se mira
// el documento cambiado. El control de enlaces comprueba los destinos nuevos.
function tieneMatriz(texto) {
  if (enlaces(texto).some(e=>e.ruta && !e.ruta.includes('/guides/') &&
    /matriz/i.test(e.texto+' '+e.ruta+' '+e.ancla))) return true;
  // Una columna por tipo de operación, como la guía, o una por canal. La segunda no deja afuera la pantalla ni WhatsApp.
  const formas = [
    [/operación/i,/acceso|permiso/i,/acción|asistente/i,/lectura|reporte/i,/\bMCP\b/i,/prueba/i],
    [/operación/i,/quién|permiso/i,/^pantalla/i,/^asistente/i,/whatsapp/i,/\bMCP\b/i,/prueba/i],
  ];
  const filas = filasDeTabla(texto);
  return filas.some(({celdas,linea},i)=>{
    const datos = filas[i+1];
    return formas.some(columnas=>celdas.length >= columnas.length && columnas.every(p=>celdas.some(c=>p.test(c)))) &&
      datos?.linea === linea+2 && datos.celdas.length === celdas.length && datos.celdas.every(Boolean);
  });
}

function revisarEntregables(archivo,antes,despues,salida) {
  const ficha = /^docs\/features\/(?!README\.md$)[^/]+\.md$/.test(archivo);
  const spec = esSpec(archivo) || /^docs\/plans\/formularios\/(?!hoja-de-ruta\.md$|README\.md$|plantilla\.md$)[^/]+\.md$/.test(archivo);
  if (!ficha && !spec) return;
  const titulos = texto=>secciones(texto ?? '').map(s=>s.titulo);
  const previos = titulos(antes), actuales = titulos(despues);
  const linea = primeraDiferencia(antes,despues);
  const matriz = t=>/^Matriz por operación\b/i.test(t);
  let aplica;
  if (ficha) {
    // Las subpáginas pueden omitir ambas secciones. estado-docs controla el árbol completo.
    const seccionesFicha = ['Carpetas','Lo verifica'];
    const resumen = !archivo.includes('-') || [...previos,...actuales].some(t=>seccionesFicha.includes(t));
    aplica = lista=>lista.some(t=>seccionesFicha.includes(t) || matriz(t));
    const faltan = seccionesFicha.filter(t=>!actuales.includes(t) && (!antes || previos.includes(t)));
    if (resumen && faltan.length) salida.push({archivo,linea,tipo:'documentacion',aviso:true,
      real:'Revisá las secciones del resumen funcional. Completá '+faltan.join(' y ')+'.'});
  } else {
    const estado = lineaDeEstado(despues);
    if (!estado || !['pendiente','en curso'].includes(palabraDe(estado))) return;
    aplica = lista=>lista.some(t=>matriz(t) ||
      (!archivo.includes('-parte-') && /^(?:\d+\.\s*)?Acciones del asistente\b/i.test(t)));
  }
  const estaba = aplica(previos);
  if (!estaba && !aplica(actuales)) return;
  if ((!estaba || tieneMatriz(antes)) && !tieneMatriz(despues))
    salida.push({archivo,linea,tipo:'modulos',aviso:true,
      real:'Si describe un módulo, incluí o enlazá la matriz por operación con permisos, Asistente, reportes, MCP y pruebas. Justificá cada exclusión.'});
}

// Comparar los dos textos evita cobrar deudas previas al editar otro párrafo.
// La primera clasificación alcanza a las tablas que ya existían. Después, la deuda
// solo baja, aun al dividir una fila o intercambiar dos tablas en la misma familia.
function revisarCandidatas(archivo,antes,despues,salida) {
  if (archivo !== 'docs/plans/almacenamiento/10-almacenamiento-hibrido/inventario.md') return;
  const tablas = texto => filasDeTabla(texto).flatMap(({linea,celdas}) =>
    [...celdas[0].matchAll(/`(\w+\.\w+)`/g)].map(([,tabla])=>({tabla,linea,familia:celdas[4]})));
  const previas = new Set(tablas(antes ?? '').filter(f=>f.familia===undefined || f.familia.endsWith('?')).map(f=>f.tabla));
  for (const {tabla,linea,familia} of tablas(despues)) {
    if (familia?.endsWith('?') && !previas.has(tabla))
      salida.push({archivo,linea,tipo:'ciclo-de-vida',aviso:false,
        real:tabla+' no puede sumarse a la deuda anterior. Clasificá su crecimiento y verificá IGrowsWithoutBound.'});
  }
}

// Una sección eliminada se informa donde empieza la diferencia.
export function revisarDocumento(archivo,antes,despues) {
  const anteriores = antes == null ? new Map() : formato(archivo,antes);
  const salida = [];
  if (antes == null && /^docs\/plans\/(?!README\.md$|plantilla\.md$|plan-de-desarrollo\.md$)[^/]+\.md$/.test(archivo))
    salida.push({archivo,linea:1,tipo:'documentacion',aviso:false,real:'Ubicá el documento en docs/plans/<área>/ y enlazalo desde su índice.'});
  for (const [clave,h] of formato(archivo,despues)) {
    if (anteriores.has(clave)) continue;
    if (h.linea === 1) h.linea = primeraDiferencia(antes,despues);
    salida.push({archivo,tipo:'documentacion',...h});
  }
  if (/^docs\/rules\/(?!README\.md$)[^/]+\.md$/.test(archivo) &&
      !salida.some(h=>!h.aviso) && cambioDeRegla(antes,despues)) {
    salida.push({archivo,linea:primeraDiferencia(antes,despues),tipo:'tests',aviso:true,
      real:'Revisá qué test cubre la regla, completalo si falta cobertura y creá o actualizá el arnés del cambio. Indicá en «Lo verifica» qué controla y qué queda para revisión manual.'});
  }
  revisarCandidatas(archivo,antes,despues,salida);
  revisarEntregables(archivo,antes,despues,salida);
  const destino = e => e.ruta+'#'+e.ancla;
  const previos = new Set(enlaces(antes ?? '').map(destino));
  const nuevos = enlaces(despues).filter(e=>!previos.has(destino(e)));
  return {salida,nuevos};
}

// Solo se consulta la existencia de destinos explícitos. Sin leer el árbol de trabajo,
// descargar enlaces ni ejecutar Git por cada archivo.
export async function revisarDestinos(raiz,revision,documentos) {
  const pendientes = [], rutas = new Set();
  for (const {archivo,despues,nuevos} of documentos) {
    let titulos;
    for (const e of nuevos) {
      if (/^(?:[a-z]+:|\/)/i.test(e.ruta)) continue;
      const error = {archivo,linea:e.linea,tipo:'documentacion',aviso:false,real:'Revisá el enlace local y su destino en la versión preparada.'};
      let ruta, ancla;
      try {
        ruta = decodeURIComponent(e.ruta.split('?')[0]);
        ancla = decodeURIComponent(e.ancla);
      } catch {
        pendientes.push({error});
        continue;
      }
      const destino = ruta ? posix.join(posix.dirname(archivo),ruta) : archivo;
      if (destino === archivo) {
        if (ancla && archivo.endsWith('.md') && !(titulos ??= anclas(despues)).has(ancla))
          pendientes.push({error});
      } else if (!destino.startsWith('../') && !/[\0\r\n]/.test(destino) && posix.extname(destino)) {
        rutas.add(destino);
        pendientes.push({error,destino});
      }
    }
  }
  const lista = [...rutas], existen = new Set();
  const comando = revision ? ['ls-tree','-z','--name-only',revision] : ['ls-files','-z'];
  for (let i = 0; i < lista.length; i += 80) {
    const encontrados = await git(raiz,['--literal-pathspecs',...comando,'--',...lista.slice(i,i+80)]);
    for (const ruta of encontrados.split('\0')) existen.add(ruta);
  }
  return pendientes.filter(p=>!existen.has(p.destino)).map(p=>p.error);
}

/** El orden y las preguntas se mantienen en la plantilla. El mismo lector sirve para crear, revisar y cerrar. */
import { filasDeTabla, secciones, enlaces } from '../comun/markdown.mjs';
import { lineaDeEstado, palabraDe } from '../estado-docs/clases.mjs';

export const plantilla = 'docs/plans/plantilla.md';
export const piezas = 'docs/rules/integrarse-con-lo-comun.md';
export const cierre = 'docs/guides/condicion-de-cierre.md';
export const ciclo = 'Crecimiento e históricos a diez años';
export const cabecera = '| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |';
const limpiar = s => s.replace(/[*\x60]/g,'').trim();
const separar = (s,por) => s === '—' ? [] : s.split(por).map(limpiar);
export const estado = texto => {
  const linea = lineaDeEstado(texto);
  return linea ? palabraDe(linea) : '';
};
export const adoptado = texto => /^> Premisas · |^## 1\. Qué es\r?$/m.test(texto ?? '');
// El hito del coordinador puede cubrir solo la primera entrega. Cada revisión tiene su propio Estado.
export const terminado = texto => ['cerrado','insumo'].includes(estado(texto));

export function catalogo(texto) {
  const seccion = secciones(texto).find(s=>s.titulo==='Premisas ✓');
  const filas = filasDeTabla(seccion?.lineas.map(l=>l.contenido).join('\n') ?? '');
  const pasos = [], nombres = new Set();
  for (const {celdas:[paso,titulo,nivel,fichas,comunes,reglas]} of filas.slice(1)) {
    if (pasos.at(-1)?.titulo !== paso) pasos.push({titulo:paso,preguntas:[]});
    const fuentes = enlaces(fichas ?? '').map(e=>e.ruta.replace(/^\.\.\/rules\//,''));
    if (!paso.startsWith(pasos.length+'. ') || !titulo || nombres.has(titulo) ||
        !['🔴','🟡'].includes(nivel) || !fuentes.length || !comunes || !reglas)
      throw new Error('Premisas · revisá la plantilla en ' + paso + ' · ' + titulo);
    nombres.add(titulo);
    pasos.at(-1).preguntas.push({titulo, opcional:nivel==='🟡', fuentes,
      piezas:separar(comunes,','), cierre:separar(reglas,'·')});
  }
  if (pasos.length!==10) throw new Error('Premisas · se esperan diez pasos en la plantilla');
  return pasos;
}

/** Compara nombres, sin congelar la cantidad de fichas, piezas o reglas. */
export function cobertura(lista, archivos, comun, guia) {
  const preguntas = lista.flatMap(p=>p.preguntas);
  const errores = [];
  function comparar(campo, valores) {
    const declaradas = new Set(preguntas.flatMap(p=>p[campo]));
    for (const valor of valores) if (!declaradas.delete(valor)) errores.push(campo+' · falta '+valor);
    for (const valor of declaradas) errores.push(campo+' · referencia desconocida '+valor);
  }
  comparar('fuentes', archivos.filter(a=>a.endsWith('.md') && a!=='README.md'));
  const tabla = comun.split(/^### Preguntate\s*$/m)[1]?.split(/^#/m)[0] ?? '';
  comparar('piezas', filasDeTabla(tabla).slice(1).map(f=>limpiar(f.celdas[1])));
  comparar('cierre', filasDeTabla(guia.split(/^## /m)[0]).slice(1).map(f=>limpiar(f.celdas[0])));
  return errores;
}

export function tablas(texto) {
  const filas = filasDeTabla(texto);
  return secciones(texto).map(s=>{
    const propias = filas.filter(f=>f.linea>s.linea && f.linea<=s.linea+s.lineas.length);
    const inicio = propias.findIndex(f=>'| '+f.celdas.join(' | ')+' |'===cabecera);
    const datos = [];
    if (inicio>=0) {
      let siguiente = propias[inicio].linea+2;
      for (const f of propias.slice(inicio+1)) {
        if (f.linea!==siguiente++) break;
        const titulo = limpiar(f.celdas[0]).replace(/^[★☆]\s*/, '').replace(/^\[([^\]]+)\]\(.+\)$/,'$1');
        datos.push({...f,titulo});
      }
    }
    return {titulo:s.titulo,linea:s.linea,inicio:propias[inicio]?.linea,datos};
  });
}

const falta = s=>!s || !/[\p{L}\d]/u.test(s) || /^(?:pendiente|falta|sí|no|después|n\/?a|tbd|por definir|ok|todo)$/i.test(limpiar(s));
const tarea = /^([\w-]*\d[\w-]*) · (.+)$/;
export function idTarea(s) { return tarea.exec(s)?.[1]; }

const esRuta = ruta => /^(?:[\w.-]+\/)*[\w.-]+\.\w+$/.test(ruta) &&
  !ruta.split('/').some(parte=>parte==='..' || parte==='.');
const esPrueba = ruta => /^(?:tests\/.*\.cs|.+\.(?:test|spec)\.[cm]?[jt]sx?|scripts\/carga\/escenarios\/[\w-]+\.js|docs\/guides\/.+\.md)$/.test(ruta.replace(/^front\//,''));

// Solo controla la forma. El revisor contrasta estimaciones, consultas y mediciones con la implementación.
const vago = s=>falta(s) || /^(?:no aplica|no corresponde|motivo concreto|sin definir|a definir|solo lectura|se (?:resolverá|verá|definirá) (?:en el futuro|después|más adelante))[.!]?$/i.test(limpiar(s));
function validarCiclo(valor,motivo,prueba,evidencia,cerrar) {
  if (valor==='no') {
    const razon = /^No genera ni consulta datos crecientes · (.+)$/i.exec(motivo)?.[1];
    if (vago(razon)) return 'indicá No genera ni consulta datos crecientes · motivo concreto';
    if (cerrar && vago(/^Revisado · (.+)$/i.exec(evidencia)?.[1])) return 'revalidá la exclusión y justificala';
    return;
  }
  if (valor!=='sí') return 'evaluá el ciclo ahora con Sí o justificá No';
  const partes = motivo.split(' · ').slice(1);
  const campos = ['Crecimiento','Escala','Operación','Historia','Índices','Retención','Aislamiento'];
  const faltan = campos.filter(c=>!partes.some(p=>p.startsWith(c+' ') && !vago(p.slice(c.length+1))));
  if (faltan.length) return 'completá '+faltan.join(' · ');
  const crecimiento = partes.find(p=>p.startsWith('Crecimiento '));
  if (!/\bi?limitad[oa]s?\b/i.test(crecimiento) || !/\d\s*(?:[kmgt]?i?b|bytes?)\b/i.test(crecimiento))
    return 'indicá crecimiento limitado o ilimitado y tamaño aproximado en bytes por registro';
  if (!/\b(?:10|diez) años\b/i.test(partes.find(p=>p.startsWith('Escala '))))
    return 'proyectá la escala a diez años';
  if (vago(/^Volumen (.+)$/i.exec(prueba)?.[1])) return 'indicá Volumen y la prueba con su resultado esperado';
  if (cerrar) {
    const [,,caso,...resultado] = evidencia.split(' · ');
    if (/^(?:front\/)?docs\//.test(caso) || vago(resultado.join(' · ')))
      return 'contrastá el cambio con la prueba automatizada de volumen y su resultado observado';
  }
}

function validar({titulo,celdas:[,decision,motivo,ejemplo,prueba,evidencia]}, ids, cerrar) {
  const valor = decision.toLowerCase();
  if (titulo===ciclo) {
    const problema = validarCiclo(valor,motivo,prueba,evidencia,cerrar);
    if (problema) return problema;
  }
  if (valor==='no') {
    if (falta(motivo)) return 'explicá por qué no corresponde';
    if (cerrar && falta(/^Revisado · (.+)$/i.exec(evidencia)?.[1])) return 'revalidá la exclusión y justificala';
    return;
  }
  if (!['sí','después'].includes(valor)) return 'respondé Sí, No o Después';
  const id = idTarea(motivo);
  if (!id || falta(tarea.exec(motivo)[2])) return 'falta tarea con identificador y descripción';
  if (valor==='después') {
    if (cerrar && evidencia!=='Derivado · '+id) return 'confirmá dónde sigue la tarea '+id;
    return;
  }
  if (ids.has(id)) return 'tarea repetida '+id;
  ids.add(id);
  if (ejemplo.startsWith('Área · ') || !/\.[a-z0-9]+\b/i.test(ejemplo)) return 'falta un archivo de ejemplo';
  if (falta(prueba)) return 'falta la prueba y su resultado esperado';
  if (cerrar) {
    const [marca,archivo,caso,...resultado] = evidencia.split(' · ');
    if (marca!=='Hecho' || !esRuta(archivo) || !esRuta(caso) || !esPrueba(caso) || archivo===caso || falta(resultado.join(' · ')))
      return 'indicá Hecho · archivo · archivo de prueba · caso y resultado observado';
  }
}

export function evaluar(texto,lista,cerrar=false, destino=()=>{}, admitirAnterior=false) {
  const errores = [], avisos = [], ids = new Set();
  const secciones = tablas(texto);
  let ultima = 0;
  for (const paso of lista) {
    const partes = secciones.filter(s=>s.titulo===paso.titulo);
    const parte = partes[0];
    if (partes.length!==1 || !parte.inicio || parte.linea<=ultima) {
      errores.push({linea:parte?.linea ?? 1, real:paso.titulo+' · revisá el título, el orden y la tabla'});
      continue;
    }
    ultima = parte.linea;
    const porNombre = new Map();
    for (const dato of parte.datos) {
      if (porNombre.has(dato.titulo) || !paso.preguntas.some(p=>p.titulo===dato.titulo))
        errores.push({linea:dato.linea,real:dato.titulo+' · pregunta repetida o desconocida'});
      porNombre.set(dato.titulo,dato);
    }
    for (const p of paso.preguntas) {
      const fila = porNombre.get(p.titulo);
      const informar = (destino,detalle)=>destino.push({linea:fila?.linea ?? parte.linea,real:p.titulo+' · '+detalle});
      if (!fila && p.titulo===ciclo && admitirAnterior && !cerrar)
        informar(avisos,'antes de retomar usá --actualizar y completá la evaluación');
      else if (!fila || (!fila.celdas[1] && fila.celdas.slice(2).every(falta))) informar(p.opcional?avisos:errores,'sin respuesta');
      else if (fila.celdas.length!==6) informar(errores,'se esperan seis columnas');
      else {
        const problema = validar(fila,ids,cerrar);
        if (problema) informar(errores,problema);
        else if (cerrar && fila.celdas[1].toLowerCase()==='sí')
          for (const archivo of fila.celdas[5].split(' · ').slice(1,3)) destino(archivo,fila.linea);
      }
    }
  }
  return {errores,avisos};
}

export const resumen = ({errores,avisos})=>'Premisas · 🔴 '+errores.length+' · 🟡 '+avisos.length;

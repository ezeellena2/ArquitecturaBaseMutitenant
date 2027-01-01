import { posix } from 'node:path';
import { esPlan, esSpec, referencias } from '../../comun/planes.mjs';

export const nombre = 'escenarios';

const vacio = valor=>!valor || /^(?:—|-|pendiente)$/i.test(valor);
const claveCaso = /^([A-Z][A-Z0-9]*-\d+[A-Z]*)\b/;

// B del back, F del front, K del contrato y S del cierre. Un plan puede separar además por entrega, con A, H, O, P, R o W: esas
// letras cuentan solo si el plan las usa, porque en otro nombran hallazgos o decisiones.
const SIEMPRE = ['B','F','K','S'];
const LETRAS = '[ABFHKOPRSW]';
const tareaEnFila = new RegExp(`^(?:\\p{L}+\\s*·\\s*)?(${LETRAS}\\d+[a-z]?)\\b`,'u');
const tareaEnTitulo = new RegExp(`^#{2,4} (${LETRAS}\\d+[a-z]?)\\b`);
const tareasCitadas = new RegExp(`\\b(${LETRAS})(\\d+)([a-z]?)(?:\\s*[–-]\\s*(${LETRAS})?(\\d+))?\\b`,'g');

function tareasDelPlan(markdown, texto) {
  const tareas = new Set();
  for (const {celdas} of markdown.filasDeTabla(texto)) {
    const id = celdas[0].match(tareaEnFila)?.[1];
    const grupo = celdas[0].match(/^S(\d+)–S(\d+)$/);
    if (grupo && Number(grupo[2]) <= 999) {
      for (let n=Number(grupo[1]); n<=Number(grupo[2]); n++) tareas.add('S'+n);
    }
    if (id) {
      tareas.add(id);
      tareas.add(id.replace(/[a-z]$/, ''));
    }
  }
  for (const l of markdown.lineas(texto)) {
    const id = !l.codigo && l.contenido.match(tareaEnTitulo)?.[1];
    if (id) tareas.add(id);
  }
  return tareas;
}

function comprobarTareas(texto, tareas, avisar) {
  const letras = new Set([...SIEMPRE, ...[...tareas].map(id=>id[0])]);
  const grupos = [...texto.matchAll(tareasCitadas)].filter(([,letra])=>letras.has(letra));
  if (!grupos.length) avisar('sin tareas responsables');
  for (const [grupo, letra, inicio, sufijo, finLetra, fin] of grupos) {
    const desde = Number(inicio), hasta = Number(fin ?? inicio);
    if (!Number.isSafeInteger(hasta) || (finLetra && finLetra !== letra) || hasta < desde ||
        hasta - desde > tareas.size || (sufijo && fin)) {
      avisar('rango de tareas inválido '+grupo);
      continue;
    }
    for (let n=desde; n<=hasta; n++) {
      const id = letra+String(n).padStart(inicio.startsWith('0') ? inicio.length : 1,'0')+sufijo;
      if (!tareas.has(id)) avisar('falta la tarea '+id);
    }
  }
}

// Solo se interpreta la sección de contrato. Los ejemplos de la plantilla quedan fuera.
function casosDe(markdown, archivo, texto, avisar) {
  const casos = [];
  let dentro = false, actual;
  for (const {n, contenido, codigo} of markdown.lineas(texto)) {
    if (codigo) continue;
    if (/^#{1,2} /.test(contenido)) {
      dentro = /^## Aceptación de contrato\s*$/.test(contenido);
      actual = undefined;
    }
    if (!dentro) continue;
    if (/^### /.test(contenido)) {
      const id = contenido.slice(4).match(claveCaso)?.[1];
      if (!id) avisar(archivo,n,'Falta el identificador del caso de aceptación');
      actual = id && {id, archivo, ancla:markdown.slug(contenido.slice(4)), linea:n, prueba:'', resultado:'', combinada:''};
      if (actual) casos.push(actual);
    } else if (actual) {
      const cambio = contenido.match(/^\*\*Cambio\.\*\*\s*(.*)$/);
      if (cambio && !/^(Agregado|Modificado|Retirado)\.?$/i.test(cambio[1].trim()))
        avisar(archivo,n,actual.id+' · tipo de cambio desconocido');
      const campo = contenido.match(/^\*\*(Prueba|Resultado exigido|Prueba y resultado exigido)\.\*\*\s*(.*)$/);
      if (campo) {
        const clave = campo[1]==='Prueba' ? 'prueba' : campo[1]==='Resultado exigido' ? 'resultado' : 'combinada';
        actual[clave] = campo[2].trim();
      }
    }
  }
  return casos;
}

function revisarContrato(ctx, plan, texto, casos, tareas, avisar) {
  const ids = new Map(), filas = new Set();
  for (const caso of casos) {
    const {id, archivo, linea, prueba, resultado, combinada} = caso;
    if (ids.has(id)) avisar(archivo,linea,id+' repetido en la misma etapa');
    ids.set(id,caso);
    if (vacio(prueba) && vacio(combinada)) avisar(archivo,linea,id+' sin prueba');
    if (vacio(resultado) && vacio(combinada)) avisar(archivo,linea,id+' sin resultado exigido');
  }
  const notificaciones = plan.startsWith('docs/plans/notificaciones/etapas/');
  for (const {linea,celdas} of ctx.markdown.filasDeTabla(texto)) {
    const enlace = ctx.markdown.enlaces(celdas[0])[0];
    const id = (enlace?.texto ?? celdas[0]).match(claveCaso)?.[1];
    if (!id || !(ids.has(id) || enlace?.ancla==='aceptación-de-contrato' || (notificaciones && id.startsWith('AV-')))) continue;
    const caso = ids.get(id);
    const aviso = razon=>avisar(plan,linea,id+' · '+razon);
    if (!caso) aviso('fila sin caso en la spec');
    else if (!enlace || posix.join(posix.dirname(plan),enlace.ruta)!==caso.archivo ||
             (enlace.ancla && !['aceptación-de-contrato',caso.ancla].includes(enlace.ancla)))
      aviso('destino distinto de '+caso.archivo);
    if (filas.has(id)) aviso('fila repetida');
    filas.add(id);
    comprobarTareas(celdas[1] ?? '',tareas,aviso);
  }
  if (notificaciones && !casos.length) avisar(plan,1,'Etapa de Notificaciones sin casos de aceptación');
  for (const {archivo,linea,id} of ids.values())
    if (!filas.has(id)) avisar(archivo,linea,id+' sin fila de tareas en '+plan);
}

// Las tablas existentes tienen encabezados propios. No exigir el formato nuevo a texto libre.
function revisarTablas(ctx, plan, texto, avisar) {
  let columna = -1, anterior = -1, titulo, total = 0;
  const lineas = texto.split(/\r?\n/);
  for (const {linea,celdas} of ctx.markdown.filasDeTabla(texto)) {
    const separador = /^\s*\|[\s:|-]+\|\s*$/.test(lineas[linea] ?? '');
    if (separador || linea!==anterior+1) {
      columna = separador && /^(Tarea\b|Estado y tarea|Paso$|ID$|Prueba$|Entrega$)/i.test(celdas[0])
        ? celdas.findIndex((c,i)=>i>0 && /prueba|aceptación|salida comprobable|resultado exigido/i.test(c)) : -1;
      titulo = celdas[columna];
      anterior = linea+1;
      continue;
    }
    anterior = linea;
    if (columna<0) continue;
    const id = celdas[0].split(' · ')[0];
    if (vacio(celdas[0]) || vacio(celdas[columna]))
      avisar(plan,linea,(id || 'Fila sin ID')+' · completar '+titulo);
    else total++;
  }
  return total;
}

const trabajos = 'docs/plans/trabajos-de-fondo/';
const plataforma = trabajos+'10-tareas-de-plataforma/plan.md';

async function revisarJobs(ctx, plan, texto, avisar) {
  if (plan===plataforma) {
    const contrato = trabajos+'10-tareas-de-plataforma/spec.md';
    if (!referencias(texto,plan).includes(contrato) || !ctx.archivos.existe(contrato))
      avisar(plan,1,'JP2 · falta su especificación');
    const pasos = new Set(ctx.markdown.filasDeTabla(texto).map(f=>f.celdas[0].split(' · ')[0]));
    if (!pasos.has('JP6')) avisar(plan,1,'JP6 · falta la fila de pruebas');
  }
  if (plan!==trabajos+'10-mensajeria/plan.md') return;
  const anclas = ctx.archivos.existe(plataforma) ? ctx.markdown.anclas(await ctx.leer(plataforma)) : new Set();
  for (const {linea,ruta,ancla} of ctx.markdown.enlaces(texto)) {
    if (ancla.startsWith('jp4--job-') && (posix.join(posix.dirname(plan),ruta)!==plataforma || !anclas.has(ancla)))
      avisar(plan,linea,'El calendario apunta a un trabajo inexistente · '+ancla);
  }
}

// Los rangos se leen del plan, sin otro inventario de claves.
function comprobarSerie(texto, patron, presentes, avisar) {
  for (const [,prefijo,a,b] of texto.matchAll(patron)) {
    const desde = Number(a), hasta = Number(b);
    if (!Number.isSafeInteger(hasta) || hasta<desde || hasta-desde>presentes.size+1) {
      avisar('Revisar el rango '+prefijo+a+'–'+b+' y sus casos');
      continue;
    }
    for (let i=desde; i<=hasta; i++) {
      const id = prefijo+String(i).padStart(a.length,'0');
      if (!presentes.has(id)) avisar(id+' · falta el caso declarado');
    }
  }
}

async function revisarMatriz(ctx,plan,texto,tareas,avisar) {
  const ids = new Set();
  const soporte = plan==='docs/plans/soporte/plan.md';
  const archivo = soporte ? 'docs/plans/soporte/spec-parte-contratos-y-pruebas.md' : 'docs/features/modulos-operacion.md';
  if (!ctx.archivos.existe(archivo)) {
    avisar(plan,1,'Falta '+archivo);
    return 0;
  }
  const matriz = await ctx.leer(archivo);
  const fila = (id,linea,responsables)=>{
    const aviso = mensaje=>avisar(archivo,linea,id+' · '+mensaje);
    if (ids.has(id)) aviso('caso repetido');
    ids.add(id);
    comprobarTareas(responsables,tareas,aviso);
  };
  if (soporte) {
    for (const {n,contenido,codigo} of ctx.markdown.lineas(matriz)) {
      const id = !codigo && contenido.match(/^### ([HX]\d+) · /)?.[1];
      if (id) fila(id,n,contenido);
    }
    comprobarSerie(texto.split(/\r?\n/).find(l=>l.startsWith('**Spec:')) ?? '',
      /\b([HX])(\d+)[–-]\1(\d+)\b/g,ids,m=>avisar(plan,1,m));
  } else {
    for (const {linea,celdas:[id,responsables,resultado]} of ctx.markdown.filasDeTabla(matriz)) {
      if (!/^MS-\d+$/.test(id)) continue;
      fila(id,linea,responsables ?? '');
      if (vacio(resultado)) avisar(archivo,linea,id+' · falta el resultado');
    }
    comprobarSerie(texto,/\b(MS-)(\d+)[–-](?:MS-)?(\d+)\b/g,ids,m=>avisar(plan,1,m));
  }
  if (!ids.size) avisar(archivo,1,'No se encontraron casos en la matriz');
  return ids.size;
}

// Durante la adopción, informar sin bloquear la entrega ni inferir implementación.
export async function detectar(ctx) {
  let avisos = 0, total = 0, matrices = 0, filas = 0;
  const avisar = (archivo,linea,mensaje)=>{
    avisos++;
    ctx.avisar?.(archivo+':'+linea+' · '+mensaje);
  };
  const archivos = ctx.archivos.archivos;
  const specs = archivos.filter(esSpec);
  for (const plan of archivos.filter(esPlan).sort()) {
    const texto = await ctx.leer(plan);
    const tareas = tareasDelPlan(ctx.markdown,texto);
    const casos = [];
    for (const archivo of specs.filter(s=>posix.dirname(s)===posix.dirname(plan)))
      casos.push(...casosDe(ctx.markdown,archivo,await ctx.leer(archivo),avisar));
    revisarContrato(ctx,plan,texto,casos,tareas,avisar);
    total += casos.length;
    filas += revisarTablas(ctx,plan,texto,avisar);
    if (plan.startsWith(trabajos)) await revisarJobs(ctx,plan,texto,avisar);
    if (['docs/plans/soporte/plan.md','docs/plans/modulos-y-suscripciones/plan.md'].includes(plan))
      matrices += await revisarMatriz(ctx,plan,texto,tareas,avisar);
  }
  const cantidad = (n, unidad)=>n+' '+unidad+(n===1?'':'s');
  ctx.avisar?.('Aceptación · '+cantidad(total,'caso')+' de contrato · '+cantidad(matrices,'caso')+
    ' de matrices · '+cantidad(filas,'fila')+' de pruebas '+(filas===1?'completada':'completadas')+
    ' · '+cantidad(avisos,'aviso')+'. Solo documentación.');
  return [];
}

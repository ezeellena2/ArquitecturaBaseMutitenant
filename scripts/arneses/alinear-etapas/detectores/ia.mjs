import { readFile } from 'node:fs/promises';
import { join } from 'node:path';
import { posix } from 'node:path';
import { carpeta } from '../../comun/planes.mjs';
import { contrastar } from './programa.mjs';
import { revisarEnlaces } from './enlaces.mjs';
import { revisarSecciones } from './secciones.mjs';

export const nombre = 'ia';
const patron = /^docs\/plans\/inteligencia-artificial\/etapas\/(ia-p([0-7])-[\w-]+)\/plan\.md$/;
const estudio = 'docs/design/estudio/IA-Empresas/';

function tabla(ctx, texto, titulo) {
  const seccion = ctx.markdown.secciones(texto).find(s=>s.titulo.startsWith(titulo));
  if (!seccion) return [];
  return ctx.markdown.filasDeTabla(seccion.lineas.map(l=>l.contenido).join('\n'))
    .map(f=>({...f,linea:f.linea+seccion.linea}));
}

// Las propuestas tienen matriz y pruebas antes de recibir una clave ejecutable del coordinador.
export async function detectar(ctx, leerFront = ruta=>readFile(join(ctx.hermano.raiz,ruta),'utf8')) {
  const archivos = ctx.archivos.archivos;
  const maestro = archivos.find(a=>a==='docs/plans/inteligencia-artificial/plan-maestro.md');
  const planes = archivos.filter(a=>patron.test(a));
  if (!maestro && !planes.length) return [];
  const errores = [];
  function avisar(archivo,linea,tipo,clave,real) {
    errores.push(ctx.crear({archivo,linea,tipo,clave,real,accion:'humano'}));
  }
  if (!maestro) {
    avisar(planes[0],1,'ia-maestro','indice','Falta el plan maestro de IA');
    return errores;
  }
  const indice = await ctx.leer(maestro);
  const filas = ctx.markdown.filasDeTabla(indice);
  const docs = new Set([maestro,...planes]);
  const etapas = [];
  const sinFila = new Set(planes);
  let operaciones = 0;
  for (let i=0;i<8;i++) {
    const id = 'P'+i;
    const candidatas = filas.filter(f=>f.celdas[0].startsWith('['+id+' '));
    const fila = candidatas[0];
    const resolver = celda => posix.join(posix.dirname(maestro),celda?.match(/\(([^)]+)\)/)?.[1] ?? '');
    const ruta = resolver(fila?.celdas[0]);
    const spec = ruta.match(patron)?.[1];
    if (candidatas.length!==1 || !spec?.startsWith('ia-p'+i+'-') || resolver(fila.celdas[1])!==carpeta(spec)+'/spec.md') {
      avisar(maestro,fila?.linea ?? 1,'ia-indice',id,'Revisar el par de plan y spec de '+id);
      continue;
    }
    sinFila.delete(ruta);
    errores.push(...await contrastar(ctx,[{id,plan:spec,spec}],'',maestro));
    const principal = carpeta(spec)+'/spec.md';
    for (const archivo of archivos.filter(a=>a===principal || (a.startsWith(carpeta(spec)+'/spec-parte-') && a.endsWith('.md')))) {
      docs.add(archivo);
      etapas.push({id,archivo,texto:await ctx.leer(archivo)});
    }
    if (!ctx.archivos.existe(ruta) || !ctx.archivos.existe(principal)) continue;
    const tareas = new Set(tabla(ctx,await ctx.leer(ruta),'Tareas').filter(f=>f.celdas.length===4 && f.celdas[0]!=='ID').map(f=>f.celdas[0]));
    const matriz = tabla(ctx,await ctx.leer(principal),'Acciones del asistente').slice(1);
    if (!matriz.length) avisar(principal,1,'ia-matriz',id,'Faltan operaciones con tarea y prueba');
    for (const {linea,celdas} of matriz) {
      const [tarea,...prueba] = (celdas[5] ?? '').split('·');
      if (celdas.length!==6 || !celdas.every(Boolean) || !tareas.has(tarea.trim()) || !prueba.join('').trim())
        avisar(principal,linea,'ia-tarea',id+':'+celdas[0],'Completar la fila con una tarea de '+id+' y su prueba');
      operaciones++;
    }
  }
  for (const ruta of sinFila) avisar(maestro,1,'ia-indice',ruta,'Propuesta fuera del índice de IA '+ruta);
  errores.push(...revisarSecciones(ctx,etapas),...await revisarEnlaces(ctx,docs));
  ctx.avisar?.('IA · '+planes.length+' propuestas · '+etapas.length+' specs y partes · '+operaciones+' operaciones. Sin habilitar etapas.');
  if (!ctx.hermano) ctx.avisar?.('IA · sin front, tableros y guías sin verificar');
  else await revisarGuias(ctx,filas,leerFront,(...args)=>avisar(maestro,...args));
  return errores;
}

async function revisarGuias(ctx,filas,leer,avisar) {
  const guias = filas.filter(f=>f.celdas.length===5 && /^[a-z]+$/.test(f.celdas[0]) && /^P\d/.test(f.celdas[1]));
  if (!guias.length) avisar(1,'ia-inventario','guias','Falta el inventario de diseño');
  const declaradas = new Set(guias.map(f=>f.celdas[0]));
  for (const ruta of ctx.hermano.archivos ?? []) {
    const familia = ruta.match(/^docs\/design\/recorridos\/ia-([\w-]+)-(?:escritorio|telefono)\.json$/)?.[1];
    if (familia && !declaradas.has(familia)) avisar(1,'ia-inventario',ruta,'Falta incorporar '+ruta+' al inventario');
  }
  let total = 0;
  for (const {linea,celdas:[guia,,pares,pasos,sufijos]} of guias) {
    let cantidad = 0;
    const nombres = new Set(sufijos.split(',').map(s=>s.trim()));
    if (nombres.size!==Number(pares)) avisar(linea,'ia-pares',guia,'Revisar cantidad de pares en '+guia);
    for (const [ancho,prefijo] of [['escritorio','IA-'],['telefono','M-IA-']]) {
      const ruta = 'docs/design/recorridos/ia-'+guia+'-'+ancho+'.json';
      let lista;
      try { if (ctx.hermano.existe(ruta)) lista=JSON.parse(await leer(ruta)).pasos; }
      catch { /* Informar la guía y continuar con las demás. */ }
      if (!Array.isArray(lista)) {
        avisar(linea,'ia-guia',ruta,'Falta la guía o es ilegible '+ruta);
        continue;
      }
      cantidad+=lista.length;
      const tableros = new Set(lista.map(p=>p?.tablero));
      for (const sufijo of nombres) {
        const id = prefijo+sufijo, archivo = estudio+id+'.dc.html';
        if (!tableros.delete(id)) avisar(linea,'ia-guia',ruta+id,'Falta '+id+' en '+ruta);
        if (!ctx.hermano.existe(archivo)) {
          avisar(linea,'ia-tablero',id,'Falta el tablero '+id);
          continue;
        }
        let opciones;
        try { opciones=JSON.parse((await leer(archivo)).match(/data-props='([^']+)'/)?.[1]).estado.options; }
        catch { /* Tratar los metadatos ilegibles como estado sin respaldo. */ }
        if (!Array.isArray(opciones) || lista.some(p=>p?.tablero===id && !opciones.includes(p.tweaks?.estado)))
          avisar(linea,'ia-estado',id,'Revisar estados de '+id+' en '+ruta);
      }
      if (tableros.size) avisar(linea,'ia-guia',ruta,'Tableros fuera del inventario de '+ruta+': '+[...tableros].join(', '));
    }
    if (cantidad!==Number(pasos)) avisar(linea,'ia-pasos',guia,'Revisar pasos de '+guia);
    total+=cantidad;
  }
  ctx.avisar?.('IA · '+guias.length+' familias en escritorio y teléfono · '+total+' pasos leídos');
}

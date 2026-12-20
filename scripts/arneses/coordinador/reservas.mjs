import { basename, join } from 'node:path';
import { readdir } from 'node:fs/promises';
import { createHash } from 'node:crypto';
import { leer } from './entrega.mjs';
import { sumarContenido } from './devolucion.mjs';
import { areas } from '../../docs-site/impacto.mjs';

const normal = p => p.replaceAll('\\','/').normalize('NFC').toLowerCase();
const identificador = /^KAN-[1-9]\d*$/;
export const rutaReserva = (dir,key) => join(dir,key+'.activo.json');

export async function reservas(dir) {
  const lista = new Map();
  for (const nombre of await readdir(dir).catch(e=>{if (e.code==='ENOENT') return []; throw e;})) {
    if (!/^(KAN-\d+\.)?activo\.json$/.test(nombre)) continue;
    const estado = join(dir,nombre);
    const r = await leer(estado);
    if (!r) continue; // Se liberó mientras se leía el directorio.
    if (!identificador.test(r.key) || lista.has(r.key) || !r.rutas?.length ||
        (nombre!=='activo.json' && estado!==rutaReserva(dir,r.key)))
      throw new Error('Reserva local inválida o duplicada en '+nombre);
    lista.set(r.key,{estado,reserva:r});
  }
  return lista;
}

// Una modificación transversal requiere su propio turno, incluso si cambia otro archivo.
const transversal = r => /^(back|front)\/(src|docs)\/(.*\/)?(migrations|contracts)\//i.test(r) ||
  /\/(appsettings[^/]*\.json|package(-lock)?\.json|tsconfig[^/]*\.json|global\.json|nuget\.config|\.gitattributes|[^/]+\.(slnx?|props|targets|csproj))$/i.test(r);

// Una etapa puede compartir nombres genéricos con otra. La ruta exacta sigue reservada.
// Una mención explícita sin ruta sigue siendo ambigua y requiere revisión.
function porNombre(ruta) {
  const r = normal(ruta);
  return !/^back\/docs\/plans\/.+\/(?:plan|spec(?:-parte-[\w-]+)?|readme)\.md$/.test(r);
}

export function cruce(a,b) {
  const ocupadas = new Set(b.rutas.map(normal));
  const comun = a.rutas.find(r=>ocupadas.has(normal(r)));
  if (comun) return comun;
  if (a.bloqueos.includes(b.key) || b.bloqueos.includes(a.key)) return 'dependencia de Jira';
  const compartida = [...a.rutas,...b.rutas].find(transversal);
  if (compartida) return 'cambio compartido en '+compartida;
  const nombres = rutas => rutas.map(r=>basename(normal(r)));
  const todas = new Set([...b.archivos,...nombres(b.rutas)]);
  const menciones = new Set([...b.archivos,...nombres(b.rutas.filter(porNombre))]);
  const nombre = a.archivos.find(n=>todas.has(n)) ??
    nombres(a.rutas.filter(porNombre)).find(n=>todas.has(n)) ?? nombres(a.rutas).find(n=>menciones.has(n));
  if (nombre) return 'archivo mencionado en común '+nombre;
}

export function incompatibles(cola,t,rutas,activas) {
  const motivos = [];
  for (const {reserva:r} of activas.values()) {
    if (r.key===t.key) continue;
    const otro = cola.todos.find(v=>v.key===r.key);
    const motivo = otro ? cruce({...t,rutas},{...otro,rutas:r.rutas}) : 'falta en el corte';
    if (motivo) motivos.push('Reserva local '+r.key+' · '+motivo);
  }
  return motivos;
}

// Un vecino liberado solo explica cambios nuevos si sigue en disco su entrega exacta.
// Un abandono, un archivo adicional o una edición posterior no autorizan a ignorarlos.
export async function ajenas(dir,local,propia,activas,contenido) {
  const otras = new Set(), reclamadas = new Set();
  for (const {reserva:r} of activas.values())
    if (r.key!==propia.key) for (const p of r.rutas) {
      otras.add(p);
      reclamadas.add(normal(p));
    }
  const nuevas = local.rutas.filter(p=>!propia.rutas.includes(p) && !propia.previas.includes(p) && !otras.has(p));
  if (nuevas.length) {
    for (const nombre of await readdir(dir)) {
      const key = /^(KAN-\d+)\.(?:entrega|devuelta)\.json$/.exec(nombre)?.[1];
      if (!key || key===propia.key || activas.has(key)) continue;
      const e = await leer(join(dir,nombre));
      if (e?.key!==key) continue;
      const rutas = e.cambios ?? Object.entries(e.archivos).flatMap(([repo,archivos])=>
        Object.keys(archivos).map(p=>repo+'/'+p));
      for (const r of [...rutas,...(e.rutas ?? [])]) reclamadas.add(normal(r));
      if (!nuevas.some(p=>rutas.includes(p)) || !rutas.every(p=>local.rutas.includes(p))) continue;
      const hash = createHash('sha256');
      for (const r of rutas.sort()) sumarContenido(hash,r,contenido(r));
      if (hash.digest('hex')===(e.verde?.huella ?? e.huella)) for (const r of rutas) otras.add(r);
    }
  }
  return {ajenas:otras,reclamadas};
}

// En la preselección separar incluso las áreas que podrían compartir manual o pruebas.
// Al reservar mandan las rutas efectivas, no el nombre del área.
function zonas(rutas) {
  return new Set([...areas(rutas),...rutas.map(r=>normal(r.slice(0,r.lastIndexOf('/'))))]);
}

export function planificar(cola,indice,activas,fecha,claves=[],devoluciones=[]) {
  if (claves.some(k=>!identificador.test(k) || !cola.todos.some(t=>t.key===k)))
    throw new Error('Indicá claves KAN del corte abierto.');
  const catalogo = new Map();
  for (const r of indice) {
    const n = normal(basename(r));
    if (!catalogo.has(n)) catalogo.set(n,[]);
    catalogo.get(n).push(r);
  }
  const grupos = [], revisar = [], esperar = [], devueltas = [];
  const ocupadas = zonas([...activas.values()].flatMap(x=>x.reserva.rutas));
  const seleccion = claves.length ? cola.todos.filter(t=>claves.includes(t.key)) : cola.pendientes;
  for (const t of seleccion) {
    if (activas.has(t.key)) continue;
    if (t.etapas?.length) {
      esperar.push(t.key+' · Espera etapas '+t.etapas.join(', '));
      continue;
    }
    const vuelta = devoluciones.find(x=>x.key===t.key);
    if (vuelta) {
      const motivos = incompatibles(cola,t,vuelta.rutas,activas);
      devueltas.push('preparar '+t.key+' --devolucion='+vuelta.vuelta+' · '+
        (motivos.join(', ') || 'sin cruce de rutas con reservas activas')+' · comprobar vigencia antes de iniciar');
      continue;
    }
    const rutas = t.archivos.flatMap(n=>catalogo.get(n) ?? []);
    const comunes = zonas(rutas);
    const zona = [...comunes].find(z=>ocupadas.has(z));
    const bloqueos = [...t.bloqueos,...t.ocupados,...t.cambios,t.decision && 'decisión pendiente',
      t.commit,t.prs.length && 'PR abierto',...incompatibles(cola,t,rutas,activas)].filter(Boolean);
    if (!cola.listos.includes(t) || bloqueos.length) {
      esperar.push(t.key+' · '+(bloqueos.join(', ') || t.estado));
      continue;
    }
    const faltan = t.archivos.filter(n=>catalogo.get(n)?.length!==1);
    if (!rutas.length || faltan.length || rutas.some(transversal)) {
      revisar.push(t.key+' · '+(faltan.length ? 'nombre ausente o ambiguo '+faltan.join(', ') :
        rutas.length ? 'cambio compartido' : 'sin rutas'));
      continue;
    }
    if (zona) {
      revisar.push(t.key+' · posible cruce con reserva en '+zona);
      continue;
    }
    const candidato = {...t,rutas,comunes};
    let grupo = grupos.find(g=>g.every(x=>!cruce(candidato,x) && ![...comunes].some(z=>x.comunes.has(z))));
    if (!grupo) grupos.push(grupo=[]);
    grupo.push(candidato);
  }
  return ['# Paralelos · '+fecha,'Selección '+seleccion.length+' · reservas '+(Array.from(activas.keys()).join(', ') || 'ninguna'),
    'Estimación por archivos de Jira, carpetas y áreas de QA. Confirmá código, pruebas, manual y dependencias con preparar antes de iniciar.',
    '','## Devoluciones ('+devueltas.length+')',...devueltas.map(x=>'- '+x),
    ...grupos.flatMap((g,i)=>['','## Grupo '+(i+1)+' · '+g.map(t=>t.key).join(', '),
      ...g.map(t=>'- '+t.key+' · '+t.titulo.replace(/[\r\n]/g,' ').replace(/[\\|\[\]<>*_!]/g,'\\$&')+' · '+t.rutas.join(', '))]),
    '','## Precisar alcance ('+revisar.length+')',...revisar.map(x=>'- '+x),
    '','## Esperar o revisar ('+esperar.length+')',...esperar.map(x=>'- '+x)].join('\n');
}

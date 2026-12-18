import { readdir, stat, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { git } from '../../comun/git.mjs';
import { OWNER, REPOS, STATUS } from '../../../../.github/bot/config.mjs';
import { ordenar } from '../cola.mjs';
import { avisoPausa } from '../programa.mjs';
import { sitio } from '../fuentes.mjs';

export const nombre = 'cola';
const dir = '.local/arneses/coordinador';
const archivo = dir + '/entrada.json';

async function regresiones(ctx) {
  const carpeta = '.local/arneses/regresiones';
  let archivos;
  try { archivos = await readdir(join(ctx.raiz, carpeta)); }
  catch (e) { if (e.code === 'ENOENT') return {}; throw e; }
  const ultimo = archivos.filter(a => /^\d{8}-\d{4}\.json$/.test(a)).sort().at(-1);
  if (!ultimo) return {};
  const ruta = carpeta + '/' + ultimo;
  const { mtimeMs } = await stat(join(ctx.raiz, ruta));
  if (Math.abs(Date.now() - mtimeMs) > 24 * 3600_000) return {};
  const datos = JSON.parse(await ctx.leer(ruta));
  if (datos.arnes !== 'regresiones' || datos.modo !== 'detectar') return {};
  const fallos = datos.hallazgos.filter(h => h.tipo === 'regresión')
    .map(h => h.real.match(/^KAN-\d+/)?.[0]).filter(Boolean);
  return { fallos, enlace:'../regresiones/' + ultimo.replace(/json$/, 'md') };
}

export async function inspeccionar(raices) {
  const cambios = [], historial = [], cortes = [], rutas = [], bases = {}, estados = new Map();
  for (const repo of Object.keys(REPOS)) {
    const raiz = raices[repo];
    if (!raiz) throw new Error('Falta el repo ' + repo);
    const estado = await git(raiz, ['--no-optional-locks','status','--porcelain=v1','-z','--no-renames','-uall']);
    const entradas = estado.split('\0').filter(Boolean);
    for (const s of entradas) estados.set(repo+'/'+s.slice(3),s.slice(0,2));
    const archivos = entradas.map(s => s.slice(3));
    cambios.push(...archivos);
    rutas.push(...archivos.map(r => repo + '/' + r));
    const log = await git(raiz, ['log','-n','200','--format=%H %s']);
    bases[repo] = log.split(' ')[0];
    cortes.push(repo + ' ' + bases[repo].slice(0,10));
    historial.push(...log.trim().split(/\r?\n/).map(l => repo + '/' + l.replace(/^([0-9a-f]{10})[0-9a-f]+ /,'$1 ')));
  }
  return { cambios, historial, cortes, rutas, bases, estados };
}

const ticket = k => '[' + k + '](' + sitio + '/browse/' + k + ')';
const enlace = p => '[' + p.repo + '#' + p.number + '](https://github.com/' + OWNER +
  '/' + REPOS[p.repo] + '/pull/' + p.number + ')';
const limpiar = s => s.replace(/[\r\n]+/g,' ').replace(/[\\|\[\]<>*_!]/g, '\\$&');

function fila(t) {
  const pistas = [
    t.fallos && 'Casos fallidos en el último informe local (' + t.fallos + ')',
    ...t.prs.map(enlace), t.decision && 'Decisión pendiente',
    t.bloqueos.length && 'Bloquean ' + t.bloqueos.map(ticket).join(', '),
    t.etapas?.length && 'Espera etapas ' + t.etapas.join(', '),
    t.commit && 'Mención en ' + t.commit,
    t.cambios.length && 'Cambio local en ' + t.cambios.map(limpiar).join(', '),
    t.ocupados.length && 'En trabajo con archivo común ' + t.ocupados.map(ticket).join(', '),
    !t.archivos.length && 'Sin archivos identificados',
  ].filter(Boolean);
  return '| ' + ticket(t.key) + ' | ' + (t.error ? 'Error · ' : '') + limpiar(t.prioridad) +
    ' | ' + limpiar(t.titulo) + ' | ' + (pistas.join(' · ') || '—') +
    ' | ' + (t.vecinos.map(ticket).join(', ') || '—') + ' |';
}

export function informe(r, fecha, cortes, referencia) {
  const lineas = ['# Cola de KAN', '', 'Corte importado el ' + fecha + ' · ' + cortes.join(' · '), '',
    r.todos.length + ' tickets sin épicas · ' + r.pendientes.length + ' por hacer · ' +
    r.revision.length + ' en revisión · ' + r.prs.length + ' PR abiertos.', '',
    avisoPausa() || 'Ejecutá `node scripts/arneses/coordinador/ticket.mjs paralelos` para repartir candidatos. Confirmá estado en Jira, alcance, pruebas y reserva por chat.', ''];
  if (r.antiguo) lineas.push('**Actualizá el corte antes de elegir. La fecha queda fuera de las últimas 24 horas.**', '');
  if (referencia) lineas.push('[Informe de regresiones usado para desempatar](' + referencia +
    '). Confirmá la versión probada antes de programar.', '');
  function seccion(titulo, lista) {
    if (!lista.length) return;
    lineas.push('## ' + titulo + ' (' + lista.length + ')', '',
      '| Jira | Prioridad | Trabajo | Evidencia o motivo para esperar | Archivo en común con |',
      '|---|---|---|---|---|', ...lista.map(fila), '');
  }
  seccion('En revisión sin clave en un título de PR abierto', r.revisar);
  seccion('Candidatos para comparar antes de reservar', r.listos);
  seccion('Por hacer que requieren comprobación', r.pendientes.filter(t => !r.listos.includes(t)));
  seccion('En revisión con PR', r.revision.filter(t => t.prs.length));
  for (const estado of new Set(r.todos.map(t => t.estado))) {
    if (![STATUS.todo, STATUS.inReview].includes(estado))
      seccion(estado, r.todos.filter(t => t.estado === estado));
  }
  lineas.push('## PR abiertos por título', '', ...r.prs.map(p => '- ' + enlace(p) + ' ' + limpiar(p.title)));
  return lineas.join('\n') + '\n';
}

export async function detectar(ctx) {
  if (!ctx.opciones.detectar) throw new Error('Usá coordinador --detectar.');
  const datos = JSON.parse(await ctx.leer(archivo));
  const local = await inspeccionar(ctx.raices);
  const evidencia = await regresiones(ctx);
  const r = ordenar(datos, { ...local, fallos:evidencia.fallos });
  if (avisoPausa()) ctx.avisar(avisoPausa());
  const ruta = join(ctx.raiz, dir, 'cola.md');
  await writeFile(ruta, informe(r, datos.fecha, local.cortes, evidencia.enlace));
  ctx.avisar(datos.fecha + ' · ' + r.todos.length + ' sin épicas · ' + r.pendientes.length +
    ' por hacer · ' + r.pendientes.filter(t => t.bloqueos.length).length + ' con bloqueos abiertos · ' +
    r.revision.length + ' en revisión · ' + r.revisar.length + ' sin PR por título.');
  ctx.avisar(r.pendientes.filter(t=>t.etapas.length).length+' con requisitos de etapa pendientes. '+
    r.listos.length + ' candidatos. Primeros por tipo y prioridad ' + r.listos.slice(0,5).map(t => t.key).join(', '));
  ctx.avisar('Cola completa en ' + ruta);
  if (r.antiguo) return [ctx.crear({archivo, tipo:'fecha', clave:'corte', accion:'humano',
    real:'Actualizá el corte antes de tomar trabajo.'})];
  return r.revisar.map(t => ctx.crear({archivo, tipo:'revisión', clave:t.key, accion:'humano',
    real:t.key + ' sin PR abierto por título. Comprobá ambos repos y su prueba.'}));
}

import { basename } from 'node:path';
import { faltanParaTicket } from './programa.mjs';
import { STATUS, STATUS_IDS, ISSUE_TYPES, ISSUE_TYPE_IDS, REPOS } from '../../../.github/bot/config.mjs';

const estados = new Map(Object.entries(STATUS_IDS).map(([nombre, id]) => [id, nombre]));
const prioridades = ['Highest', 'High', 'Medium', 'Low', 'Lowest'];
const idValido = k => /^KAN-[1-9]\d*$/.test(k);
const texto = s => typeof s === 'string' && s.trim() !== '';
const unicos = lista => [...new Set(lista)];

export function claves(titulo) {
  const ids = new Set();
  for (const [grupo] of titulo.matchAll(/\bKAN-\d+\b(?:\s*(?:(?:,|\by\b|\ba\b|[–…]|\.\.)\s*(?:KAN-)?|-\s*KAN-)\d+\b)*/gi)) {
    let anterior;
    for (const [, salto, valor] of grupo.matchAll(/(a|[-–…]|\.\.)?\s*(?:KAN-)?(\d+)/gi)) {
      const n = Number(valor);
      const inicio = salto ? anterior : n;
      if (!Number.isSafeInteger(n) || n < inicio || n - inicio > 500) throw new Error('Rango de KAN inválido.');
      for (let i = inicio; i <= n; i++) ids.add('KAN-' + i);
      anterior = n;
    }
  }
  return [...ids];
}

function validarPR(p) {
  if (!Object.hasOwn(REPOS, p.repo) || !Number.isSafeInteger(p.number) || p.number < 1 || !texto(p.title))
    throw new Error('PR inválido.');
  return { repo:p.repo, number:p.number, title:p.title, claves:claves(p.title) };
}

export function preparar(issues, prs) {
  const tickets = [];
  const vistos = new Set();
  for (const {key, fields:f} of issues) {
    if (!idValido(key) || vistos.has(key) || !texto(f?.summary) || !texto(f.status?.id) ||
        !Array.isArray(f.issuelinks) || !f.issuetype) throw new Error('Faltan datos de Jira o hay tickets duplicados.');
    vistos.add(key);
    const estado = estados.get(f.status.id) ?? 'Desconocido';
    if (f.issuetype.hierarchyLevel > 0 || f.issuetype.name === 'Epic' || estado === STATUS.done) continue;
    if (!texto(f.issuetype.id) || !texto(f.priority?.name) || !Object.hasOwn(f,'description'))
      throw new Error('Ticket incompleto ' + key);
    const bloqueos = f.issuelinks.filter(l => l.type.name === 'Blocks' && l.inwardIssue &&
      l.inwardIssue.fields?.status?.statusCategory?.key !== 'done').map(l => l.inwardIssue.key);
    const descripcion = typeof f.description === 'string' ? f.description : JSON.stringify(f.description);
    const archivos = descripcion.match(/\b[\w.-]+\.(?:cs|tsx?|mjs|csproj|resx)\b/gi) ?? [];
    tickets.push({ key, titulo:f.summary, estado, prioridad:f.priority.name,
      error:f.issuetype.id === ISSUE_TYPE_IDS[ISSUE_TYPES.bug], decision:f.parent?.key === 'KAN-11',
      bloqueos:unicos(bloqueos), archivos:unicos(archivos.map(a => a.toLowerCase())) });
  }
  const datos = { version:1, fecha:new Date().toISOString(), tickets, prs:prs.map(validarPR) };
  validar(datos);
  return datos;
}

function validar({ version, fecha, tickets, prs }) {
  if (version !== 1 || !Number.isFinite(Date.parse(fecha)) || !Array.isArray(tickets) || !Array.isArray(prs) ||
      unicos(tickets.map(t => t.key)).length !== tickets.length ||
      unicos(prs.map(p => p.repo + '/' + p.number)).length !== prs.length ||
      tickets.some(t => !idValido(t.key) || !texto(t.titulo) || !texto(t.estado) || !texto(t.prioridad) ||
        typeof t.error !== 'boolean' || typeof t.decision !== 'boolean' || !Array.isArray(t.bloqueos) ||
        !t.bloqueos.every(texto) || !Array.isArray(t.archivos) || !t.archivos.every(texto)))
    throw new Error('Corte incompleto. Volvé a actualizar el coordinador.');
}

function comparar(a,b) {
  return Number(b.error) - Number(a.error) || prioridades.indexOf(a.prioridad) - prioridades.indexOf(b.prioridad) ||
    b.fallos - a.fallos || Number(a.key.slice(4)) - Number(b.key.slice(4));
}

export function ordenar(datos, { cambios = [], historial = [], fallos = [] } = {}) {
  validar(datos);
  const antiguo = Math.abs(Date.now() - Date.parse(datos.fecha)) > 24 * 3600_000;
  const prs = datos.prs.map(validarPR);
  const editados = new Set(cambios.map(r => basename(r).toLowerCase()));
  const menciones = new Map();
  for (const linea of historial) {
    for (const key of claves(linea)) if (!menciones.has(key)) menciones.set(key, linea.split(' ')[0]);
  }
  const todos = datos.tickets.map(t => ({ ...t, etapas:faltanParaTicket(t.key), prs:prs.filter(p => p.claves.includes(t.key)),
    fallos:fallos.filter(k => k === t.key).length,
    commit:menciones.get(t.key), cambios:t.archivos.filter(a => editados.has(a)) })).sort(comparar);
  for (const t of todos) {
    const vecinos = todos.filter(v => v !== t && v.archivos.some(a => t.archivos.includes(a)));
    t.vecinos = vecinos.map(v => v.key);
    t.ocupados = vecinos.filter(v => v.estado !== STATUS.todo || v.prs.length).map(v => v.key);
  }
  const pendientes = todos.filter(t => t.estado === STATUS.todo);
  const listos = antiguo ? [] : pendientes.filter(t => !t.decision && !t.etapas.length && !t.bloqueos.length && !t.prs.length &&
    !t.commit && !t.cambios.length && !t.ocupados.length);
  const revision = todos.filter(t => t.estado === STATUS.inReview);
  return { todos, pendientes, listos, revision, revisar:revision.filter(t => !t.prs.length), antiguo, prs };
}

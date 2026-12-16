import { auditCatalog } from '../docs-site/build.mjs';
import { createHash } from 'node:crypto';
import { aplicarLimites, contrastar, controlesConLimites, perfilLimites } from './limites.mjs';

const prioridad = ['falla','pendiente','reserva','cumple','excluido'];
const areas = auditCatalog().map(([titulo,...items]) => ({
  id: titulo.slice(0,3), nombre: titulo.slice(6),
  controles: items.map((nombre,i) => ({id: titulo.slice(0,3)+'.'+(i+1), nombre}))
}));
const ids = new Set(areas.flatMap(a => a.controles.map(c => c.id)));
export const catalogo = createHash('sha256').update(JSON.stringify(areas)).digest('hex');

export function validarRevision(corte, revision) {
  if (!['back','front','perfil','catalogo','horizonte'].every(k => revision[k] === corte[k])
    || !Array.isArray(revision.casos)) throw new Error('La revisión no corresponde al corte.');
  return revision.casos;
}

export function resumir(estados) {
  const aplicables = estados.filter(e => e !== 'excluido').length;
  const evaluados = estados.filter(e => e !== 'excluido' && e !== 'pendiente').length;
  const cumplen = estados.filter(e => e === 'cumple').length;
  return { aplicables, evaluados, cumplen, avance: aplicables ? 100*evaluados/aplicables : null,
    cumplimiento: evaluados ? 100*cumplen/aplicables : null };
}

function validar(c) {
  if (!ids.has(c.id) || !prioridad.includes(c.estado)
    || (c.siguiente !== undefined && (c.estado !== 'pendiente' || typeof c.siguiente !== 'string'
      || !c.siguiente.trim() || c.siguiente.length > 1000))
    || ![c.motivo,c.fuente].every(x => typeof x === 'string' && x.trim() && x.length <= 1000)
    || (c.gravedad && !['Crítica','Alta','Media','Baja'].includes(c.gravedad))) {
    throw new Error('Control, estado o evidencia inválida.');
  }
}

function resumenControles(grupo) {
  const resultado = resumir(grupo.map(c => c.estado));
  const revisados = grupo.filter(c => c.revisado).length;
  return {...resultado, revisados, revision:resultado.aplicables ? 100*revisados/resultado.aplicables : null};
}

export function evaluar(corte, casos, tickets = {}) {
  casos.forEach(validar);
  casos = aplicarLimites(casos);
  if (!tickets || typeof tickets !== 'object' || Array.isArray(tickets)
    || Object.entries(tickets).some(([id,claves]) => !ids.has(id) || !Array.isArray(claves)
      || claves.some(k => typeof k !== 'string' || !/^KAN-[1-9]\d*$/.test(k))))
    throw new Error('Referencias de Jira inválidas.');
  const controles = areas.flatMap(a => a.controles).map(control => {
    const pruebas = casos.filter(c => c.id === control.id);
    const estado = prioridad.find(e => pruebas.some(p => p.estado === e)) ?? 'pendiente';
    const revisado = estado !== 'excluido' && (estado !== 'pendiente' || pruebas.some(p => p.siguiente));
    const criterios=controlesConLimites.includes(control.id) && estado!=='excluido'
      ? pruebas.find(p=>p.valores)?.criterios ?? contrastar(control.id,{}).criterios : undefined;
    return { ...control, estado, pruebas, revisado, criterios, tickets:[...new Set(tickets[control.id])] };
  });
  const lista = areas.map(({id,nombre}) => {
    const grupo = controles.filter(c => c.id.startsWith(id+'.'));
    const bloqueado = grupo.some(c => c.pruebas.some(p => p.estado === 'falla' && p.gravedad === 'Crítica'));
    return {id,nombre,bloqueado,...resumenControles(grupo)};
  });
  const orden = ['Crítica','Alta','Media','Baja'];
  const unicos = new Map();
  for (const c of controles) {
    for (const p of c.pruebas.filter(x => ['falla','reserva'].includes(x.estado))) {
      const clave = c.id+'|'+p.motivo;
      const gravedad = p.gravedad ?? 'Media';
      const previo = unicos.get(clave);
      if (previo && orden.indexOf(previo.gravedad) <= orden.indexOf(gravedad)) continue;
      unicos.set(clave, { id:c.id, nombre:c.nombre, gravedad, motivo:p.motivo, tickets:c.tickets,
        propuesta:p.propuesta ?? 'Revisar la causa y repetir el caso afectado.', fuente:p.fuente });
    }
  }
  const hallazgos = [...unicos.values()].sort((a,b)=>orden.indexOf(a.gravedad)-orden.indexOf(b.gravedad));
  return {corte, perfilLimites, areas:lista, controles, hallazgos, bloqueado:lista.some(a => a.bloqueado),
    total:resumenControles(controles)};
}

function base(informe,id) {
  return informe.controles.filter(c => c.id.startsWith(id+'.') && c.estado !== 'pendiente')
    .map(c => c.id + (c.estado === 'excluido' ? '-excluido' : ''));
}

export function comparar(actual, anterior) {
  const compatible = anterior && anterior.perfilLimites===actual.perfilLimites &&
    ['horizonte','perfil','catalogo'].every(k => anterior.corte[k] === actual.corte[k]);
  return actual.areas.map(a => {
    const previa = compatible && anterior.areas.find(p => p.id === a.id);
    if (!previa || previa.cumplimiento === null || a.cumplimiento === null ||
      base(actual,a.id).join() !== base(anterior,a.id).join()) return null;
    return a.cumplimiento - previa.cumplimiento;
  });
}

/** Lo que comparten los detectores: de qué clase es cada documento y cómo se lee su estado. Solo lee. */
import { porSpec, porPlan } from '../coordinador/programa.mjs';

export const PLAN = 'docs/plans/plan-de-desarrollo.md';
// «Unas 4.000 palabras como mucho» (AGENTS.md y la plantilla de specs).
export const TOPE_DE_PALABRAS = 4500;
export const ESTADOS_DE_PASO = ['pendiente', 'en curso', 'cerrado', 'insumo'];

const INDICE = /^docs\/(?:.+\/)?(?:README|plantilla)\.md$/;
const VIVO = /^docs\/(?:rules|architecture|features|guides|operations|despliegue)\/[^/]+\.md$/;
const DECISION = /^docs\/decisions\/\d{4}-[^/]+\.md$/;
const DE_PASO = /^docs\/(?:plans\/.+|backlog)\.md$/;
// El resultado de una revisión de arquitectura (ADR 0059): vale para los commits que nombra y no se reescribe.
const REGISTRO = /^docs\/reviews\/\d{4}-\d\d-\d\d-[^/]+\.md$/;
const SPEC = /^docs\/plans\/formularios\/(\d\d)-(?!texto-diseno)/;
const PLAN_DE_ETAPA = /^docs\/plans\/\d{4}-\d\d-\d\d-etapa-(\d+)-/;

/** La clase sale de la carpeta: `indice`, `vivo`, `decision`, `de-paso`, `registro`, o null si no tiene lugar. */
export function clase(archivo) {
  if (INDICE.test(archivo)) return 'indice';
  if (VIVO.test(archivo)) return 'vivo';
  if (DECISION.test(archivo)) return 'decision';
  if (DE_PASO.test(archivo)) return 'de-paso';
  if (REGISTRO.test(archivo)) return 'registro';
  return null;
}

export const documentos = (ctx) => ctx.archivos.archivos.filter((a) => /^docs\/.+\.md$/.test(a));

/** La línea `**Estado:** …` de las primeras líneas. Las decisiones viejas la escriben sin negrita. */
export function lineaDeEstado(texto) {
  const lineas = texto.split(/\r?\n/).slice(0, 10);
  for (let i = 0; i < lineas.length; i += 1) {
    const m = lineas[i].match(/^(?:\*\*)?Estado:(?:\*\*)?\s+\**(.+)$/);
    if (m) return { linea: i + 1, texto: m[1] };
  }
  return null;
}

/** La palabra del estado: lo que va antes del primer « · ». */
export const palabraDe = (estado) => estado.texto.split(' · ')[0].trim().replace(/\.$/, '');

/** Las etapas históricas conservan el número. Las nuevas usan la clave del programa. */
export function etapaDe(archivo) {
  const m = archivo.match(SPEC) ?? archivo.match(PLAN_DE_ETAPA) ??
    archivo.match(/^docs\/plans\/[^/]+\/(?:etapas\/)?(\d\d)-[\w-]+\/(?:plan|spec(?:-parte-[\w-]+)?)\.md$/);
  if (m) return Number(m[1]);
  return porSpec(archivo)?.id ?? (archivo.startsWith('docs/plans/') ? porPlan(archivo)?.id : null) ?? null;
}

/**
 * La tabla del plan de desarrollo: número → { linea, cerrada }. Desde los dos hitos (2026-11-27), una etapa con el
 * código listo o verificada cuenta como cerrada: su código ya está, y lo marcado con ella se exige.
 */
export async function leerEtapas(ctx) {
  const etapas = new Map();
  if (!ctx.archivos.existe(PLAN)) return etapas;
  for (const { linea, celdas } of ctx.markdown.filasDeTabla(await ctx.leer(PLAN))) {
    const m = celdas[0]?.match(/^(\d{1,2}) · /);
    if (m) etapas.set(Number(m[1]), { linea, cerrada: /^(cerrada|código listo|verificada)/i.test(celdas[1] ?? '') });
  }
  return etapas;
}

/** «a, b y c». */
export function enPalabras(lista) {
  if (lista.length < 2) return lista.join('');
  return `${lista.slice(0, -1).join(', ')} y ${lista.at(-1)}`;
}

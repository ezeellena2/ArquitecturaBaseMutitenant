// Qué corre el CI en cada caso. Lo decide el trabajo «alcance» antes que los demás (docs/architecture/backend-hosting.md):
//   manual     solo páginas y fotos del manual, sobre un main en verde: reglas, dependencias y el sitio.
//   cambio     un PR, o una subida a main que nadie probó: lo más cercano al cambio, en unos diez minutos. El resto espera
//              la pasada completa. Con main en rojo no se recorta: se vuelve a probar todo desde el último verde.
//   repetido   una subida a main con el mismo contenido que ya pasó en su PR: nada.
//   completo   de noche y a mano: todo. También si no se puede saber qué cambió.
//   hecho      de noche, si main no cambió desde la última pasada completa en verde: nada.
import { appendFileSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { avisoAbierto } from '../../tocado/aviso-main.mjs';
import { cambiosDesde, git } from '../../tocado/cambios.mjs';
import { leerClases } from '../../tocado/clases.mjs';
import { clienteDe, corridaQueLoProbo, mainEnVerde, pasadaCompletaDe } from '../../tocado/github.mjs';
import { MEDICION, armarPartes } from '../../tocado/partes.mjs';
import { paraSubir, seleccionar } from '../../tocado/seleccion.mjs';

const SHA = /^(?!0{40})[0-9a-f]{40}$/;

// --raw -z sin renombres: tanto una baja como un alta deben pertenecer al manual.
// Un enlace, modo ejecutable o formato inesperado requiere la verificación del cambio.
export function soloManual(diff) {
  const campos = diff.split('\0');
  if (campos.pop() !== '' || !campos.length || campos.length % 2) return false;
  for (let i = 0; i < campos.length; i += 2) {
    const cabecera = /^:(100644|000000) (100644|000000) [a-f0-9]+ [a-f0-9]+ ([AMD])$/.exec(campos[i]);
    if (!cabecera || !/^docs\/manual\/(?:[a-z0-9-]+\/)+[a-z0-9-]+\.(?:mdx|jpg)$/.test(campos[i + 1])) return false;
    const [, antes, despues, tipo] = cabecera;
    if ((antes === '000000') !== (tipo === 'A') || (despues === '000000') !== (tipo === 'D')) return false;
  }
  return true;
}

/**
 * @param ctx { evento, repo, sha, arbol, antes, padre } de la corrida: `antes` es la punta anterior de main y `padre`, el
 * primer padre del merge que GitHub arma para el PR.
 * @param git { diff(base), esAncestro(base) } @param api el cliente de github.mjs
 * @returns { tipo, base, motivo, enlace, corto } donde `corto` pide solo lo más cercano al cambio
 */
export async function decidir(ctx, { diff, esAncestro }, api) {
  const intentar = async (consulta) => {
    try { return await consulta(); } catch (e) { console.error(`No se pudo consultar GitHub: ${e.message}`); return null; }
  };
  if (ctx.evento === 'schedule') {
    const enlace = await intentar(() => pasadaCompletaDe(api, ctx.sha));
    return enlace ? { tipo: 'hecho', motivo: 'main no cambió desde la última pasada completa en verde', enlace }
      : { tipo: 'completo', motivo: 'pasada de la noche' };
  }
  if (!['push', 'pull_request'].includes(ctx.evento)) return { tipo: 'completo', motivo: 'pasada completa pedida a mano' };

  let base = ctx.evento === 'pull_request' ? ctx.padre : ctx.antes;
  let motivo = ctx.evento === 'pull_request' ? 'lo que cambia el PR' : 'lo que cambió desde la subida anterior a main';
  let rojo = null;
  if (ctx.evento === 'push') {
    // Con main en rojo se prueba todo lo que cambió desde el último verde. Si no se puede saber, no se saltea nada.
    let sinRespuesta = false;
    try { rojo = await avisoAbierto(api); } catch (e) { console.error(`No se pudo leer el aviso de main en rojo: ${e.message}`); sinRespuesta = true; }
    if (rojo?.base) {
      if (!await intentar(() => esAncestro(rojo.base))) return { tipo: 'completo', motivo: 'main está en rojo y no se encontró su último verde' };
      base = rojo.base;
      motivo = `main está en rojo: lo que cambió desde el último verde, ${base.slice(0, 9)}`;
    } else if (!sinRespuesta) {
      const enlace = await intentar(() => corridaQueLoProbo(api, ctx.repo, ctx.arbol));
      if (enlace) return { tipo: 'repetido', motivo: 'el mismo contenido ya pasó en el PR', enlace };
    }
  }
  if (!SHA.test(base ?? '')) return { tipo: 'completo', motivo: 'no se sabe contra qué comparar' };
  let cambio;
  try { cambio = await diff(base); } catch (e) { return { tipo: 'completo', motivo: `no se pudo comparar con ${base.slice(0, 9)}: ${e.message.split('\n')[0]}` }; }
  if (!rojo?.base && soloManual(cambio) && await intentar(() => mainEnVerde(api, base))) return { tipo: 'manual', base, motivo: 'solo cambia el manual' };
  return { tipo: 'cambio', base, motivo, corto: !rojo?.base };
}

/** Los .cs a los que se les mira el formato: '' es toda la solución y 'nada', ninguno. */
export function formatoDe(tipo, cambios) {
  if (tipo !== 'cambio' || cambios.some((c) => /(?:^|\/)\.editorconfig$/.test(c.ruta))) return '';
  const rutas = cambios.filter((c) => c.ruta.endsWith('.cs') && c.estado !== 'D').map((c) => c.ruta);
  // Pasados unos cientos, mirar la solución entera tarda lo mismo.
  if (rutas.length > 400) return '';
  return rutas.join('\n') || 'nada';
}

const NOMBRES = {
  manual: 'solo el manual', cambio: 'lo que toca el cambio', repetido: 'nada, ya se probó', completo: 'todo', hecho: 'nada, ya se probó',
};

const detalle = (titulo, filas) => ['', `<details><summary>${titulo}</summary>`, '', ...filas.sort().map((f) => `- ${f}`), '', '</details>'];

export function resumenDe({ tipo, motivo, enlace }, seleccion, partes, quedan = []) {
  const lineas = ['### Qué se prueba', '', `**${NOMBRES[tipo]}**: ${motivo}.${enlace ? ` [Ver esa corrida](${enlace}).` : ''}`];
  if (!['cambio', 'completo'].includes(tipo)) return lineas.join('\n');
  if (seleccion?.motivoTodo && !quedan.length) lineas.push('', `Corre toda la integración. ${seleccion.motivoTodo}.`);
  if (!partes.length) return [...lineas, '', 'El cambio no pide pruebas de integración.'].join('\n');
  lineas.push('', '| Trabajo | Clases | Segundos sumados |', '|---|---:|---:|', ...partes.map((p) => `| ${p.parte} de ${p.de} | ${p.clases} | ${Math.round(p.segundos)} |`));
  if (seleccion && (quedan.length || !seleccion.todo)) {
    const afuera = new Set(quedan.map((c) => c.nombre));
    lineas.push(...detalle('Por qué corre cada clase', [...seleccion.clases].filter(([n]) => !afuera.has(n)).map(([n, m]) => `\`${n}\`: ${m.motivo}`)));
  }
  if (quedan.length) {
    lineas.push('', `${quedan.length} ${quedan.length === 1 ? 'clase queda' : 'clases quedan'} para la pasada completa, de noche o al cerrar un grupo de PR.`,
      ...detalle('Cuáles quedan', quedan.map((c) => `\`${c.nombre}\``)));
  }
  return lineas.join('\n');
}

/** Deja la decisión lista para los otros trabajos. */
export function armar(raiz, decision) {
  if (!['cambio', 'completo'].includes(decision.tipo)) return { ...decision, partes: [], formato: '' };
  const indice = leerClases(raiz);
  const duraciones = JSON.parse(readFileSync(join(raiz, MEDICION), 'utf8'));
  if (decision.tipo === 'completo') {
    return { ...decision, partes: armarPartes([...indice.clases.keys()], duraciones, indice, { todo: true }), formato: '' };
  }
  const cambios = cambiosDesde(raiz, decision.base, 'HEAD');
  const seleccion = seleccionar(cambios, indice, duraciones);
  const { corre, quedan } = decision.corto ? paraSubir(seleccion, duraciones) : { corre: [...seleccion.clases.keys()].map((nombre) => ({ nombre })), quedan: [] };
  const partes = armarPartes(corre.map((c) => c.nombre), duraciones, indice, { todo: seleccion.todo && !quedan.length });
  return { ...decision, seleccion, quedan, formato: formatoDe(decision.tipo, cambios), partes };
}

const escribirSalida = (nombre, valor) => {
  const fin = `FIN_${nombre}_${process.pid}`;
  appendFileSync(process.env.GITHUB_OUTPUT, `${nombre}<<${fin}\n${valor}\n${fin}\n`);
};

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const raiz = process.cwd();
  const e = process.env;
  const api = clienteDe(e.GITHUB_REPOSITORY, e.GH_TOKEN);
  const arbol = git(raiz, 'rev-parse', 'HEAD^{tree}').trim();
  // El checkout del CI trae dos commits: la base de una comparación más larga se baja aparte.
  const traer = (sha) => {
    try { git(raiz, 'cat-file', '-e', `${sha}^{commit}`); } catch { git(raiz, 'fetch', '-q', '--no-tags', '--depth=1', 'origin', sha); }
  };
  const padres = git(raiz, 'rev-list', '--parents', '-n1', 'HEAD').trim().split(' ').slice(1);
  const resultado = armar(raiz, await decidir({
    evento: e.GITHUB_EVENT_NAME, repo: e.GITHUB_REPOSITORY, sha: e.GITHUB_SHA, arbol, antes: e.ANTES,
    padre: padres.length === 2 ? padres[0] : e.BASE_DEL_PR,
  }, {
    diff: (base) => { traer(base); return git(raiz, 'diff', '--raw', '-z', '--no-renames', '--no-ext-diff', '--ignore-submodules=none', base, 'HEAD', '--'); },
    esAncestro: async (base) => ['ahead', 'identical'].includes((await api(`compare/${base}...${e.GITHUB_SHA}`)).status),
  }, api));
  escribirSalida('tipo', resultado.tipo);
  escribirSalida('base', resultado.base ?? '');
  escribirSalida('arbol', arbol);
  escribirSalida('formato', resultado.formato);
  escribirSalida('partes', JSON.stringify(resultado.partes));
  escribirSalida('cuantas', String(resultado.partes.length));
  const resumen = resumenDe(resultado, resultado.seleccion, resultado.partes, resultado.quedan);
  appendFileSync(e.GITHUB_STEP_SUMMARY, `${resumen}\n`);
  console.log(resumen);
}

// El aviso «main en rojo». Al subir a main ya no corre todo, así que un verde solo cierra el aviso si volvió a probar lo
// que había fallado. Para eso el aviso guarda, en un comentario oculto:
//   - base: el último commit antes del rojo. Mientras esté, cada subida a main prueba todo lo que cambió desde ahí.
//   - completo: falló una pasada completa. Solo otra pasada completa en verde lo cierra.
import { fileURLToPath } from 'node:url';
import { clienteDe } from './github.mjs';

export const TITULO = 'main en rojo';
const MARCA = /<!-- tocado:(\{.*?\}) -->/;
const SHA = /^(?!0{40})[0-9a-f]{40}$/;

export const conMarca = (cuerpo, estado) => `${cuerpo.replace(MARCA, '').trimEnd()}\n\n<!-- tocado:${JSON.stringify(estado)} -->`;

/** Lo que recuerda un aviso. Uno viejo o con la marca rota pide una pasada completa. */
export function estadoDe(cuerpo) {
  try {
    const { base, completo } = JSON.parse(MARCA.exec(cuerpo ?? '')[1]);
    return { base: SHA.test(base ?? '') ? base : null, completo: Boolean(completo) || !SHA.test(base ?? '') };
  } catch {
    return { base: null, completo: true };
  }
}

/** El aviso abierto. Solo cuenta el que abrió el propio CI: el repositorio es público y cualquiera puede abrir uno igual. */
export async function avisoAbierto(api) {
  const abiertos = await api('issues?state=open&creator=github-actions%5Bbot%5D&per_page=100');
  const aviso = abiertos.find((i) => i.title === TITULO && i.user?.login === 'github-actions[bot]' && !i.pull_request);
  return aviso ? { numero: aviso.number, cuerpo: aviso.body ?? '', ...estadoDe(aviso.body) } : null;
}

/**
 * Qué hacer con el aviso.
 * @param aviso el abierto, o null.
 * @param corrida { verde, tipo, base, sha, ultimo, enlace, desde } donde `ultimo` es la punta actual de main y `desde`, la
 * más vieja entre la base del aviso y la de esta corrida (null si no se pudo saber).
 */
export function decidirAviso(aviso, { verde, tipo, base, sha, ultimo, enlace, desde = base }) {
  const corto = sha.slice(0, 9);
  if (!verde) {
    const completo = tipo === 'completo';
    // Dos subidas que fallan pueden terminar en cualquier orden: vale la base más vieja, o se escaparía lo de la primera.
    const conBase = !completo && SHA.test(base ?? '');
    const estado = {
      base: conBase ? desde : aviso?.base ?? null,
      completo: Boolean(aviso?.completo) || !conBase || !desde,
    };
    const texto = [
      `${completo ? 'La pasada completa' : 'El CI'} de main falló en ${corto}: ${enlace}`,
      '',
      'El resumen de esa corrida dice qué falló y con qué comando se repite en la PC. Lo arregla la sesión que commiteó lo que lo rompió.',
      estado.completo
        ? 'Se cierra cuando una pasada completa vuelve a verde: la de la noche, o `gh workflow run ci.yml --ref main`.'
        : 'Se cierra solo cuando una subida a main vuelve a verde.',
    ].join('\n');
    return aviso
      ? { accion: 'actualizar', comentario: texto, cuerpo: conMarca(aviso.cuerpo, estado) }
      : { accion: 'abrir', cuerpo: conMarca(texto, estado) };
  }
  // Una corrida vieja que termina tarde no dice nada de cómo está main ahora.
  if (!aviso || ultimo !== sha) return { accion: 'nada' };
  if (tipo === 'completo') return { accion: 'cerrar', comentario: `main volvió a verde en ${corto}, con la pasada completa: ${enlace}` };
  if (!aviso.base || aviso.base !== base) return { accion: 'nada' };
  if (!aviso.completo) return { accion: 'cerrar', comentario: `main volvió a verde en ${corto}: ${enlace}` };
  return {
    accion: 'actualizar',
    comentario: `Lo que había fallado al subir ya pasa en ${corto}: ${enlace}\n\nFalta una pasada completa en verde: \`gh workflow run ci.yml --ref main\`.`,
    cuerpo: conMarca(aviso.cuerpo, { base: null, completo: true }),
  };
}

/** De dos commits de main, el que vino antes; null si no se puede saber. */
async function elDeAntes(api, uno, otro) {
  if (uno === otro) return uno;
  try {
    const { status } = await api(`compare/${uno}...${otro}`);
    return { ahead: uno, behind: otro }[status] ?? null;
  } catch (e) {
    console.error(`No se pudo comparar ${uno.slice(0, 9)} con ${otro.slice(0, 9)}: ${e.message}`);
    return null;
  }
}

export async function avisar(api, corrida) {
  const [aviso, punta] = await Promise.all([avisoAbierto(api), api('commits/main')]);
  const comparar = !corrida.verde && corrida.tipo !== 'completo' && aviso?.base && SHA.test(corrida.base ?? '');
  const desde = comparar ? await elDeAntes(api, aviso.base, corrida.base) : corrida.base;
  const d = decidirAviso(aviso, { ...corrida, ultimo: punta.sha, desde });
  if (d.accion === 'abrir') await api('issues', { metodo: 'POST', cuerpo: { title: TITULO, body: d.cuerpo } });
  if (d.comentario) await api(`issues/${aviso.numero}/comments`, { metodo: 'POST', cuerpo: { body: d.comentario } });
  if (d.accion === 'actualizar') await api(`issues/${aviso.numero}`, { metodo: 'PATCH', cuerpo: { body: d.cuerpo } });
  if (d.accion === 'cerrar') await api(`issues/${aviso.numero}`, { metodo: 'PATCH', cuerpo: { state: 'closed' } });
  return d.accion;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const e = process.env;
  const accion = await avisar(clienteDe(e.GITHUB_REPOSITORY, e.GH_TOKEN), {
    verde: e.RESULTADO === 'success', tipo: e.TIPO, base: e.BASE, sha: e.GITHUB_SHA,
    enlace: `${e.GITHUB_SERVER_URL}/${e.GITHUB_REPOSITORY}/actions/runs/${e.GITHUB_RUN_ID}`,
  });
  console.log(`Aviso de main en rojo: ${accion}.`);
}

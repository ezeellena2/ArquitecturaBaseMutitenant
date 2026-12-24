// Las consultas a la API de GitHub que hacen los trabajos del CI, con el permiso mínimo de cada uno.
const API = process.env.GITHUB_API_URL ?? 'https://api.github.com';

export function clienteDe(repo, token, pedir = fetch) {
  return async (ruta, { metodo = 'GET', cuerpo } = {}) => {
    const r = await pedir(`${API}/repos/${repo}/${ruta}`, {
      method: metodo,
      headers: { accept: 'application/vnd.github+json', authorization: `Bearer ${token}`, 'x-github-api-version': '2022-11-28' },
      ...(cuerpo ? { body: JSON.stringify(cuerpo) } : {}),
      signal: AbortSignal.timeout(20_000),
    });
    if (!r.ok) throw new Error(`GitHub respondió ${r.status} a ${metodo} ${ruta}`);
    return r.json();
  };
}

export const FLUJO = '.github/workflows/ci.yml';
export const nombreDelVerificado = (arbol) => `verificado-${arbol}`;

/**
 * El enlace a la corrida de un PR que ya probó exactamente este contenido, o null. Solo vale una corrida terminada en
 * verde de este mismo flujo, por un pull_request de una rama de este repositorio: un fork no puede dar nada por probado.
 */
export async function corridaQueLoProbo(api, repo, arbol) {
  const { artifacts = [] } = await api(`actions/artifacts?name=${nombreDelVerificado(arbol)}&per_page=30`);
  for (const a of artifacts) {
    const origen = a.workflow_run;
    if (a.expired || a.name !== nombreDelVerificado(arbol) || !origen?.id || origen.repository_id !== origen.head_repository_id) continue;
    const corrida = await api(`actions/runs/${origen.id}`);
    if (corrida.event === 'pull_request' && corrida.status === 'completed' && corrida.conclusion === 'success'
        && corrida.path?.split('@')[0] === FLUJO && corrida.head_repository?.full_name === repo && corrida.repository?.full_name === repo) {
      return corrida.html_url;
    }
  }
  return null;
}

/** ¿Hay una pasada completa en verde sobre este mismo commit de main? */
export async function pasadaCompletaDe(api, sha) {
  for (const evento of ['schedule', 'workflow_dispatch']) {
    const { workflow_runs: corridas = [] } = await api(`actions/workflows/ci.yml/runs?event=${evento}&branch=main&head_sha=${sha}&status=success&per_page=1`);
    if (corridas[0]?.head_sha === sha) return corridas[0].html_url;
  }
  return null;
}

export async function mainEnVerde(api, sha) {
  const { workflow_runs: corridas = [] } = await api(`actions/workflows/ci.yml/runs?event=push&branch=main&head_sha=${sha}&per_page=1`);
  return corridas[0]?.conclusion === 'success';
}

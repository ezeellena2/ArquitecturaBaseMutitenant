import { PROJECT, OWNER, REPOS } from '../../../.github/bot/config.mjs';
import { preparar } from './cola.mjs';

export const sitio = 'https://ezequielellena0003.atlassian.net';

export async function consultar(env = process.env, pedir = fetch) {
  const { JIRA_EMAIL, JIRA_TOKEN, GITHUB_TOKEN } = env;
  if (!JIRA_EMAIL || !JIRA_TOKEN || !GITHUB_TOKEN)
    throw new Error('Faltan JIRA_EMAIL, JIRA_TOKEN o GITHUB_TOKEN. También podés importar con --stdin.');
  async function leer(url, Authorization) {
    const r = await pedir(url, { method:'GET', redirect:'error', signal:AbortSignal.timeout(30000),
      headers:{ Authorization, Accept:'application/json' } });
    if (!r.ok) throw new Error(url.hostname + ' devolvió HTTP ' + r.status);
    return r.json();
  }

  const issues = [], prs = [];
  const url = new URL('/rest/api/3/search/jql', sitio);
  url.searchParams.set('jql', 'project = ' + PROJECT + ' AND statusCategory != Done ORDER BY key ASC');
  url.searchParams.set('fields', 'summary,status,priority,parent,issuetype,issuelinks,description');
  url.searchParams.set('maxResults', '100');
  const paginas = new Set();
  for (;;) {
    const r = await leer(url, 'Basic ' + Buffer.from(JIRA_EMAIL + ':' + JIRA_TOKEN).toString('base64'));
    issues.push(...r.issues);
    if (r.isLast === true && !r.nextPageToken) break;
    if (!r.nextPageToken || paginas.has(r.nextPageToken)) throw new Error('Paginación incompleta de Jira.');
    paginas.add(r.nextPageToken);
    url.searchParams.set('nextPageToken', r.nextPageToken);
  }
  for (const [repo, nombre] of Object.entries(REPOS)) {
    const pulls = new URL('https://api.github.com/repos/' + OWNER + '/' + nombre + '/pulls');
    pulls.searchParams.set('state', 'open');
    pulls.searchParams.set('per_page', '100');
    for (let page = 1; ; page++) {
      pulls.searchParams.set('page', String(page));
      const lista = await leer(pulls, 'Bearer ' + GITHUB_TOKEN);
      prs.push(...lista.map(({number,title}) => ({repo,number,title})));
      if (lista.length < 100) break;
    }
  }
  return preparar(issues, prs);
}

// GitHub por REST, con el token de la App del bot: ramas, PR y disparos de workflows en los dos repos. Sólo lo usan los
// pasos sin agentes. La suite completa es el CI de cada PR (`ci.yml`), así que el bot no marca commits ni sigue corridas.

import { OWNER } from '../config.mjs';
import { redact, truncate } from './text.mjs';

export class GitHub {
  constructor({ token, fetch = globalThis.fetch, owner = OWNER }) {
    if (!token) throw new Error('GitHub needs a token.');
    this.token = token;
    this.fetch = fetch;
    this.owner = owner;
  }

  async request(method, path, body, { allow404 = false } = {}) {
    const response = await this.fetch(`https://api.github.com${path}`, {
      method,
      headers: {
        Authorization: `Bearer ${this.token}`,
        Accept: 'application/vnd.github+json',
        'X-GitHub-Api-Version': '2022-11-28',
        'Content-Type': 'application/json',
      },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    if (allow404 && response.status === 404) return null;
    if (!response.ok) throw new Error(`GitHub ${method} ${path} failed with ${response.status}: ${truncate(redact(await response.text()), 300)}`);
    const text = response.status === 204 ? '' : await response.text();
    return text ? JSON.parse(text) : null;
  }

  repo(name) {
    return `/repos/${this.owner}/${name}`;
  }

  dispatch(repo, workflow, ref, inputs) {
    return this.request('POST', `${this.repo(repo)}/actions/workflows/${workflow}/dispatches`, { ref, inputs });
  }

  async branchSha(repo, branch) {
    const ref = await this.request('GET', `${this.repo(repo)}/git/ref/heads/${branch}`, undefined, { allow404: true });
    return ref?.object?.sha ?? null;
  }

  // Cuántos commits le suma la rama a main y qué archivos cambia (GitHub lista hasta 300).
  async compare(repo, branch) {
    const comparison = await this.request('GET', `${this.repo(repo)}/compare/main...${branch}`);
    return { ahead: comparison.ahead_by, files: (comparison.files ?? []).map((file) => file.filename) };
  }

  async openPullRequest(repo, { head, title, body }) {
    const open = await this.request('GET', `${this.repo(repo)}/pulls?state=open&head=${this.owner}:${head}`);
    if (open.length) return open[0];
    return this.request('POST', `${this.repo(repo)}/pulls`, { head, base: 'main', title, body });
  }
}

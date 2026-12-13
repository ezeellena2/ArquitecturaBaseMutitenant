// Arma la copia de docs/ que publica Mintlify (la web de la documentación).
// Uso: node scripts/docs-site/build.mjs [carpeta-de-salida]   (por defecto .local/docs-site)
// La fuente sigue siendo docs/: acá solo se convierte cada Markdown en algo que MDX acepte.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, '../..');
const docsRoot = path.join(repoRoot, 'docs');
const githubBlob = 'https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/';

// Carpetas de docs/ que van a la web, en el orden del menú. Lo demás (planes, revisiones,
// backlog, contratos) es material de trabajo: sus links apuntan a GitHub.
export const sections = [
  { tab: 'Guía', groups: [
    { group: 'Arquitectura', dir: 'architecture', first: ['backend', 'multitenancy', 'estandares'] },
    { group: 'Áreas', dir: 'features', first: ['identidad', 'roles'] },
    { group: 'Guías', dir: 'guides', first: [] },
    { group: 'Operación', dir: 'operations', first: [] },
  ] },
  { tab: 'Reglas', groups: [{ group: 'Reglas', dir: 'rules', first: ['README'] }] },
  { tab: 'Decisiones', groups: [{ group: 'Decisiones (ADR)', dir: 'decisions', first: ['README'] }] },
];
const publishedDirs = new Set(sections.flatMap(s => s.groups.map(g => g.dir)));
// Mintlify no publica los README.md: en la web cada README es la página índice de su carpeta.
const webName = name => (name === 'README' ? 'index' : name);

const escapeText = text => text
  .replace(/<!--[\s\S]*?-->/g, '')
  .replace(/<(https?:\/\/[^>\s]+)>/g, '[$1]($1)')
  .replace(/</g, '&lt;')
  .replace(/\{/g, '&#123;')
  .replace(/\}/g, '&#125;');

// Escapa lo que MDX tomaría como JSX o expresión, sin tocar el código entre backticks.
function escapeOutsideInlineCode(line) {
  let out = '';
  let i = 0;
  while (i < line.length) {
    const tick = line.indexOf('`', i);
    if (tick === -1) { out += escapeText(line.slice(i)); break; }
    out += escapeText(line.slice(i, tick));
    let run = 1;
    while (line[tick + run] === '`') run++;
    const fence = '`'.repeat(run);
    let close = line.indexOf(fence, tick + run);
    while (close !== -1 && line[close + run] === '`') close = line.indexOf(fence, close + run + 1);
    if (close === -1) { out += escapeText(line.slice(tick)); break; }
    out += line.slice(tick, close + run);
    i = close + run;
  }
  return out;
}

// Un link relativo a otro .md publicado pasa a la ruta de la web; uno a algo que no se publica, a GitHub.
export function rewriteLink(target, fileRel) {
  if (/^([a-z]+:|#|\/)/i.test(target)) return target;
  const [rawPath, anchor] = target.split('#');
  if (!rawPath) return target;
  const resolved = path.posix.normalize(path.posix.join('docs', path.posix.dirname(fileRel), decodeURI(rawPath)));
  const hash = anchor ? `#${anchor}` : '';
  const m = resolved.match(/^docs\/([^/]+)\/(.+)\.md$/);
  if (m && publishedDirs.has(m[1]) && !m[2].includes('/')) return `/${m[1]}/${webName(m[2])}${hash}`;
  return githubBlob + encodeURI(resolved) + hash;
}

export function convert(source, fileRel) {
  const lines = source.replace(/\r\n/g, '\n').split('\n');
  let title = path.posix.basename(fileRel, '.md');
  const h1 = lines.findIndex(l => /^# \S/.test(l));
  if (h1 !== -1) { title = lines[h1].slice(2).trim().replace(/`/g, ''); lines.splice(h1, 1); }
  let fence = null;
  const body = lines.map(line => {
    const f = line.match(/^\s*(`{3,}|~{3,})/);
    if (fence) { if (f && f[1][0] === fence[0] && f[1].length >= fence.length) fence = null; return line; }
    if (f) { fence = f[1]; return line; }
    // En una tabla, GFM corta las celdas en cada `|` aunque esté entre backticks: se escapa celda por celda.
    const escaped = /^\s*\|/.test(line)
      ? line.split(/(?<!\\)\|/).map(escapeOutsideInlineCode).join('|')
      : escapeOutsideInlineCode(line);
    return escaped.replace(/\]\(([^)\s]+)\)/g, (_, t) => `](${rewriteLink(t, fileRel)})`);
  }).join('\n');
  return `---\ntitle: ${JSON.stringify(title)}\n---\n\n${body.replace(/^\n+/, '')}`;
}

const pagesOf = ({ dir, first }) => {
  const names = fs.readdirSync(path.join(docsRoot, dir)).filter(f => f.endsWith('.md')).map(f => f.slice(0, -3)).sort();
  return [...first.filter(n => names.includes(n)), ...names.filter(n => !first.includes(n))].map(n => `${dir}/${webName(n)}`);
};

export function build(outDir) {
  fs.rmSync(outDir, { recursive: true, force: true });
  fs.mkdirSync(outDir, { recursive: true });
  for (const dir of publishedDirs) {
    fs.mkdirSync(path.join(outDir, dir), { recursive: true });
    for (const file of fs.readdirSync(path.join(docsRoot, dir)).filter(f => f.endsWith('.md'))) {
      const src = fs.readFileSync(path.join(docsRoot, dir, file), 'utf8');
      fs.writeFileSync(path.join(outDir, dir, `${webName(file.slice(0, -3))}.md`), convert(src, `${dir}/${file}`));
    }
  }
  fs.copyFileSync(path.join(here, 'index.mdx'), path.join(outDir, 'index.mdx'));
  const config = {
    $schema: 'https://mintlify.com/docs.json',
    theme: 'mint',
    name: 'ArquitecturaBaseMultitenant',
    colors: { primary: '#2563EB', light: '#60A5FA', dark: '#1D4ED8' },
    navigation: {
      tabs: sections.map(({ tab, groups }, i) => ({
        tab,
        groups: [
          ...(i === 0 ? [{ group: 'Inicio', pages: ['index'] }] : []),
          ...groups.map(g => ({ group: g.group, pages: pagesOf(g) })),
        ],
      })),
    },
    search: { prompt: 'Buscar en la documentación…' },
    footer: { socials: { github: 'https://github.com/ezeellena2/ArquitecturaBaseMutitenant' } },
  };
  fs.writeFileSync(path.join(outDir, 'docs.json'), `${JSON.stringify(config, null, 2)}\n`);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const out = path.resolve(process.argv[2] ?? path.join(repoRoot, '.local/docs-site'));
  build(out);
  console.log(`Sitio armado en ${out}`);
}

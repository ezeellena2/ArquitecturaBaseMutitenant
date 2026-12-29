// Arma la copia de docs/ que publica Mintlify (la web de la documentación).
// Uso: node scripts/docs-site/build.mjs [carpeta-de-salida]   (por defecto .local/docs-site)
// La fuente sigue siendo docs/: acá solo se convierte cada Markdown en algo que MDX acepte.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { tabs } from './menu.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, '../..');
const docsRoot = path.join(repoRoot, 'docs');
const githubBlob = 'https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/';

const docsOf = pages => pages.flatMap(p => (p.pages ? docsOf(p.pages) : [p]));
const explicitPages = tabs.flatMap(t => [t.home, ...(t.start ?? []), ...(t.groups ?? []).flatMap(g => docsOf(g.pages))]);
// Las carpetas de docs/ que van a la web. Lo demás (planes, revisiones, backlog, contratos) es material de trabajo: sus links
// apuntan a GitHub.
const publishedDirs = new Set([...explicitPages.map(p => path.posix.dirname(p.path)), ...tabs.flatMap(t => t.dir ?? [])]);
// El color de un dibujo (mermaid) es el de su pestaña: fondo, borde y texto. Las cajas van angostas y juntas, para que se lea en el
// celular. En la página se escribe solo el dibujo.
const drawingOf = new Map(tabs.flatMap(t => [t.home, ...(t.start ?? []), ...(t.groups ?? []).flatMap(g => docsOf(g.pages))].map(p => [p.path, t.drawing])));
const drawingTheme = key => {
  const [fill, line, text] = drawingOf.get(key) ?? tabs.find(t => key.startsWith(`${t.dir}/`))?.drawing ?? tabs[0].drawing;
  return `%%{init: {'theme':'base','themeVariables':{'primaryColor':'${fill}','primaryBorderColor':'${line}','primaryTextColor':'${text}','lineColor':'${line}','edgeLabelBackground':'${fill}','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%`;
};
// Cómo se presenta cada página: nombre corto, ícono y la línea de abajo del título.
const lookOf = new Map([
  ...tabs.filter(t => t.dir).flatMap(t => Object.entries(t.pages).map(([file, [name, icon]]) => [`${t.dir}/${file}`, { name, icon }])),
  ...explicitPages.map(p => [p.path, p]),
]);
// El manual (docs/manual/<área>/*.mdx) es la pestaña «Cómo funciona»: una carpeta por área, escrita
// para quien usa el producto. Va en MDX tal cual (pasos, recuadros, tarjetas), sin escapar.
const manualDir = 'manual';
// Las fichas conservan su URL y su contenido técnico. El enlace lleva a la tarea correspondiente.
export const manualForFeature = {
  modulos: 'plataforma/modulos',
  'auditoria-tecnica': 'pruebas/auditoria-tecnica',
  identidad: 'identidad/index', personal: 'identidad/persona-o-empresa',
  inicio: 'identidad/inicio', notificaciones: 'identidad/avisos', organizaciones: 'organizacion/usuarios', marca: 'organizacion/marca', roles: 'organizacion/roles',
  'sitio-publico': 'organizacion/pagina-publica', plataforma: 'plataforma/index',
  formularios: 'formularios/index', whatsapp: 'whatsapp/index', asistente: 'asistente/index',
  soporte: 'organizacion/soporte',
  reportes: 'asistente/reportes', mcp: 'organizacion/integraciones',
  // Las subpáginas que tienen una tarea propia en el manual; las demás heredan el de su ficha.
  'plataforma-trabajos': 'plataforma/trabajos',
  'plataforma-operadores': 'plataforma/operadores', 'plataforma-segundo-factor': 'plataforma/entrar',
  'plataforma-organizaciones': 'plataforma/organizaciones', 'plataforma-cuentas': 'plataforma/cuentas',
  'plataforma-recuperaciones': 'plataforma/recuperaciones', 'plataforma-legales-y-auditoria': 'plataforma/documentos-legales',
  'plataforma-configuracion': 'plataforma/configuracion',
  'formularios-catalogos': 'formularios/catalogos', 'formularios-carpetas': 'formularios/carpetas',
  'formularios-personas': 'formularios/datos-de-las-personas',
  'formularios-diseno': 'formularios/publicar', 'formularios-respuestas': 'formularios/respuestas',
  'formularios-reglas': 'formularios/aprobar', 'formularios-documentos': 'formularios/documentos',
  'whatsapp-numeros': 'whatsapp/conectar-un-numero', 'whatsapp-atencion': 'whatsapp/chats',
  'whatsapp-contactos': 'whatsapp/contactos', 'whatsapp-plantillas-y-difusiones': 'whatsapp/plantillas',
  'asistente-configuracion': 'asistente/configurar', 'asistente-turnos': 'asistente/preguntar',
  'asistente-conversaciones': 'asistente/conversaciones', 'asistente-acciones': 'asistente/acciones',
};
const frontmatterField = (src, field) => src.match(new RegExp(`^${field}:\\s*"?(.*?)"?\\s*$`, 'm'))?.[1];

export function manualGroups(root = docsRoot) {
  const base = path.join(root, manualDir);
  if (!fs.existsSync(base)) return [];
  return fs.readdirSync(base, { withFileTypes: true }).filter(d => d.isDirectory()).map(d => d.name).sort()
    .map(area => {
      const files = fs.readdirSync(path.join(base, area)).filter(f => f.endsWith('.mdx'));
      const meta = files.map(f => {
        const src = fs.readFileSync(path.join(base, area, f), 'utf8');
        return { page: `${manualDir}/${area}/${f.slice(0, -4)}`, order: Number(frontmatterField(src, 'orden') ?? 99), title: frontmatterField(src, 'title') };
      }).sort((a, b) => a.order - b.order || a.page.localeCompare(b.page));
      const index = fs.readFileSync(path.join(base, area, 'index.mdx'), 'utf8');
      return { group: meta[0]?.title ?? area, icon: frontmatterField(index, 'iconoArea'), order: Number(frontmatterField(index, 'ordenArea') ?? 99), pages: meta.map(m => m.page) };
    })
    .sort((a, b) => a.order - b.order)
    .map(({ group, icon, pages }) => (icon ? { group, icon, pages } : { group, pages }));
}
/** «Para probar» es para quien prueba el producto: en la web queda plegado, así quien lo usa ve primero lo suyo. */
export const foldTesting = src => src.replace(/^## Para probar\r?\n([\s\S]*?)(?=^## |(?![\s\S]))/m,
  (_, body) => `## Para probar\n\n<Accordion title="Pasos para quien prueba el producto">\n\n${body.trim()}\n\n</Accordion>\n\n`);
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
export function rewriteLink(target, fileRel, text = '') {
  if (/^([a-z]+:|#|\/)/i.test(target)) return target;
  const [rawPath, anchor] = target.split('#');
  if (!rawPath) return target;
  const resolved = path.posix.normalize(path.posix.join('docs', path.posix.dirname(fileRel), decodeURI(rawPath)));
  const hash = anchor ? `#${anchor}` : '';
  const manual = resolved.match(/^docs\/manual\/(.+)\.mdx$/);
  if (manual) return `/manual/${manual[1]}${hash}`;
  if (resolved === 'docs/decisions/README.md') {
    const theme = decisionThemes().find(t => slug(t.group) === anchor || t.numbers.includes(text.match(/\d{4}/)?.[0]));
    if (theme) return `/${themePage(theme.group)}`;
  }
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
  const body = lines.map((line, i) => {
    const f = line.match(/^\s*(`{3,}|~{3,})/);
    if (fence) { if (f && f[1][0] === fence[0] && f[1].length >= fence.length) fence = null; return line; }
    if (f) {
      fence = f[1];
      return /mermaid\s*$/.test(line) && !lines[i + 1]?.startsWith('%%{') ? `${line}\n${drawingTheme(fileRel.slice(0, -3))}` : line;
    }
    // En una tabla, GFM corta las celdas en cada `|` aunque esté entre backticks: se escapa celda por celda.
    const escaped = /^\s*\|/.test(line)
      ? line.split(/(?<!\\)\|/).map(escapeOutsideInlineCode).join('|')
      : escapeOutsideInlineCode(line);
    return escaped.replace(/\[([^[\]]*)\]\(([^)\s]+)\)/g, (_, text, t) => `[${shortName(text, t, fileRel)}](${rewriteLink(t, fileRel, text)})`)
      .replace(/\]\((?!\/|#|[a-z]+:)([^)\s]+)\)/gi, (_, t) => `](${rewriteLink(t, fileRel)})`);
  }).join('\n');
  // La regla de una ficha (docs/rules) va en un recuadro arriba.
  // Las marcas de etapa «(E12)» son para el arnés (HarnessTests): en la web no se muestran.
  const withRule = (fileRel.startsWith('rules/') ? body.replace(/ ?\(E\d+[a-z]?(?:, [^)]*)?\)/g, '') : body)
    .replace(/^\*\*Regla:\*\* (.+)$/m, '<Info>\n**Regla:** $1\n</Info>');
  // El estado de una decisión va en un recuadro: amarillo si ya no rige.
  const withState = fileRel.startsWith('decisions/') ? withRule.replace(/^\*\*Estado:\*\* (.+)$/m, (_, rest) =>
    /^reemplazada/.test(rest) ? `<Warning>\n**Estado:** ${rest}\n</Warning>` : `<Info>\n**Estado:** ${rest}\n</Info>`) : withRule;
  const key = fileRel.slice(0, -3);
  const home = tabs.find(t => t.home.path === key);
  const look = lookOf.get(key) ?? {};
  const topic = fileRel.startsWith('decisions/') && title.match(/^ADR \d+ · (.+)$/)?.[1];
  const name = look.name ?? topic;
  // «Parte de la [arquitectura]… » sirve en GitHub; en la web, el resto del renglón es la línea de abajo del título.
  const partOf = withState.match(/^Parte de la \[[^\]]*\]\([^)]*\)\. (.+)\n?/m);
  const about = look.about ?? partOf?.[1];
  // La fecha de revisión de una ficha va al pie: arriba, lo primero que se lee es de qué trata.
  const reviewed = withState.match(/^\*\*Revisado:\*\* (\d{4})-(\d\d)-(\d\d)\n?/m);
  const text = withState.replace(partOf?.[0] ?? '\0', '').replace(reviewed?.[0] ?? '\0', '');
  const front = [`title: ${JSON.stringify(home?.home.title ?? title)}`,
    name && name !== title ? `sidebarTitle: ${JSON.stringify(name)}` : '',
    `icon: ${JSON.stringify(home ? 'compass' : look.icon ?? (topic ? stateIcon(body) : 'file-text'))}`,
    about ? `description: ${JSON.stringify(about)}` : ''].filter(Boolean).join('\n');
  // Una subpágina de una ficha (features/whatsapp-chats) hereda el manual de su ficha si no tiene uno propio.
  const featureName = path.posix.basename(fileRel, '.md');
  const featureKey = Object.keys(manualForFeature).filter(k => featureName === k || featureName.startsWith(`${k}-`))
    .sort((a, b) => b.length - a.length)[0];
  const guide = fileRel.startsWith('features/') && manualForFeature[featureKey];
  const links = guide
    ? `<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/${guide}) · [Recorridos de QA](/manual/pruebas/index)</Tip>\n\n`
    : '';
  const foot = reviewed ? `\n\n---\n\n*Revisado el ${reviewed[3]}/${reviewed[2]}/${reviewed[1]}.*` : '';
  return `---\n${front}\n---\n\n${home ? homeCards(home) : links}${text.replace(/^\n+/, '').trimEnd()}${foot}\n`;
}

/** Una decisión que ya no rige, o que falta programar, se distingue en el menú. */
const stateIcon = body => (/^\*\*Estado:\*\* reemplazada/m.test(body) ? 'archive'
  : /\*\*Programada:\*\* (?:no|parcial)/.test(body) ? 'clock' : 'circle-check');

/** «[guardado](guardado.md)» se lee mejor con el nombre que la página tiene en el menú. */
function shortName(text, target, fileRel) {
  const file = target.split('#')[0];
  if (!file.endsWith('.md') || text !== path.posix.basename(file, '.md')) return text;
  return lookOf.get(path.posix.normalize(path.posix.join(path.posix.dirname(fileRel), file)).slice(0, -3))?.name ?? text;
}

const slug = text => text.toLowerCase().replace(/[^\p{L}\p{N} -]/gu, '').trim().replace(/ +/g, '-');
const themePage = name => `decisions/tema-${slug(name).normalize('NFD').replace(/\p{M}/gu, '')}`;
let themesCache;
const decisionThemes = () => (themesCache ??= readThemes('decisions'));

/** Los grupos de una pestaña, con sus páginas ya resueltas. */
function groupsOf(tab) {
  if (!tab.dir) return tab.groups;
  indexGroups(tab.dir);
  return readThemes(tab.dir).map(theme => {
    const [icon, about] = tab.themes[theme.group] ?? [];
    const pages = theme.pages.map(p => ({ path: p }));
    return { group: theme.group, icon, about, pages: tab.dir === 'decisions' ? [{ path: themePage(theme.group) }, ...pages] : pages };
  });
}

/** La portada de una pestaña: una tarjeta por grupo, que lleva a su primera página. */
const homeCards = tab => `<CardGroup cols={2}>\n${groupsOf(tab).map(g =>
  `  <Card title=${JSON.stringify(g.group)}${g.icon ? ` icon="${g.icon}"` : ''} href="/${webPage(docsOf(g.pages)[0].path)}">\n    ${g.about ?? ''}\n  </Card>`).join('\n')}\n</CardGroup>\n\n`;

/** El README sin las partes que en la web ya cubren el menú y las tarjetas, o que tienen su propia página. */
function homeBody(source, tab) {
  const skip = new Set([...(tab.home.omit ?? []), ...(tab.dir === 'decisions' ? decisionThemes().map(t => t.group) : [])]);
  return source.replace(/\r\n/g, '\n').split(/^(?=## )/m).filter(part => !skip.has(part.match(/^## (.+)$/m)?.[1].trim())).join('');
}

/** Las decisiones de un tema, en su propia página. Salen de la tabla del README; como lista se leen también en el celular. */
function writeThemes(outDir, tab) {
  for (const theme of decisionThemes()) {
    const [, about] = tab.themes[theme.group] ?? [];
    const items = theme.rows.map(({ Nº: id, Decisión: decision, Estado: state, Programada: done }) => {
      const [, number, file] = id.match(/^\[(\d+)\]\((.+)\)$/) ?? [null, id];
      const name = file && (lookOf.get(`decisions/${file.slice(0, -3)}`)?.name
        ?? fs.readFileSync(path.join(docsRoot, 'decisions', file), 'utf8').match(/^# ADR \d+ · (.+)$/m)?.[1].trim());
      const notes = [name ? number : '', state === 'vigente' ? '' : state, !done || done === 'sí' ? '' : `programada: ${done}`].filter(Boolean);
      return `- **${file ? `[${name}](${file})` : number}**${notes.length ? ` (${notes.join(', ')})` : ''}. ${decision}`;
    });
    const body = convert(`# ${theme.group}\n\n${items.join('\n')}\n`, 'decisions/tema.md').replace(/^---[\s\S]*?---\n/, '');
    fs.writeFileSync(path.join(outDir, `${themePage(theme.group)}.md`), `---\ntitle: ${JSON.stringify(theme.group)}\nsidebarTitle: "Todas las de este tema"\nicon: "list"\n${about ? `description: ${JSON.stringify(about)}\n` : ''}---\n${body}`);
  }
}

// En Reglas y Decisiones, cada «## Grupo» del README de la carpeta es un grupo del menú, con las páginas que enlaza. Una página que la portada no enlaza falla acá, para que nunca quede fuera del menú.
export function indexGroups(dir, root = docsRoot) {
  const groups = readThemes(dir, root).filter(t => t.pages.length).map(({ group, pages }) => ({ group, pages }));
  const linked = new Set(groups.flatMap(g => g.pages));
  const missing = fs.readdirSync(path.join(root, dir)).filter(f => f.endsWith('.md') && f !== 'README.md')
    .map(f => `${dir}/${f.slice(0, -3)}`).filter(p => !linked.has(p));
  if (missing.length) throw new Error(`${dir}/README.md no enlaza: ${missing.join(', ')}`);
  return groups;
}

/** Las filas de todas las tablas de una sección, cada valor con el nombre de su columna: una sección puede tener dos tablas distintas. */
function tableRows(lines) {
  let columns;
  return lines.flatMap(line => {
    if (!line.startsWith('|')) { columns = undefined; return []; }
    const cells = line.split(/(?<!\\)\|/).slice(1, -1).map(value => value.trim());
    if (!columns) { columns = cells; return []; }
    return cells.every(cell => /^:?-+:?$/.test(cell)) ? [] : [Object.fromEntries(columns.map((column, i) => [column, cells[i]]))];
  });
}

/** Cada «## Tema» del README que tiene una tabla: sus filas, las páginas que enlaza y los números de decisión que nombra. */
function readThemes(dir, root = docsRoot) {
  const index = fs.readFileSync(path.join(root, dir, 'README.md'), 'utf8').replace(/\r\n/g, '\n');
  return index.split(/^## /m).slice(1).flatMap(part => {
    const [heading, ...rest] = part.split('\n');
    // Solo cuentan las filas de las tablas: una lista o un párrafo puede nombrar páginas de otros grupos.
    const rows = rest.filter(line => line.startsWith('|'));
    if (!rows.length) return [];
    // La primera celda identifica la decisión. Las demás pueden citar decisiones de otros temas.
    const cells = rows.map(line => (dir === 'decisions' ? line.split('|')[1] : line)).join('\n');
    const pages = [...new Set([...cells.matchAll(/\]\(([\w-]+)\.md\)/g)].map(m => `${dir}/${webName(m[1])}`))];
    return [{ group: heading.trim(), rows: tableRows(rest), pages, numbers: cells.match(/\d{4}/g) ?? [] }];
  });
}

// La referencia de configuración no se escribe a mano: sale de docs/despliegue/configuracion.json, el inventario
// que ConfigurationInventoryTests compara con el código. En docs/ hay una página corta con ese nombre, para
// que los enlaces anden en GitHub: acá la reemplaza la tabla.
const inventoryFile = 'despliegue/configuracion.json';
const cell = value => (value === null || value === undefined || value === '' ? '—' : String(value).replace(/\|/g, '\\|').replace(/\n/g, ' '));
export function referencePage(inventory) {
  const groups = new Map();
  for (const key of inventory.claves) groups.set(key.grupo, [...(groups.get(key.grupo) ?? []), key]);
  const lines = ['# Referencia de configuración', '',
    'Cada clave que lee el sistema, generada desde el inventario `docs/despliegue/configuracion.json`. En producción cada una se carga como variable de entorno (la columna **Variable**); en local, donde dice **En local**. Las marcadas **planeada** todavía no existen en el código.', ''];
  for (const [group, keys] of groups) {
    lines.push(`## ${group}`, '', '| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |', '|---|---|---|---|---|---|---|');
    for (const k of keys) {
      const name = `\`${k.clave}\`${k.estado === 'planeada' ? ` (planeada${k.tarea ? `, ${k.tarea}` : ''})` : ''}`;
      const variable = k.grupo === 'Front' || k.grupo === 'AppHost' ? '—' : `\`${k.clave.replace(/:/g, '__')}\``;
      const fallback = k.defecto === null || k.defecto === undefined ? '—' : `\`${cell(k.defecto)}\``;
      lines.push(`| ${name} | ${variable} | ${cell(k.descripcion)} | ${fallback} | ${k.secreto ? 'sí' : 'no'} | ${k.obligatoriaEnProduccion ? 'sí' : 'no'} | ${cell(k.enLocal)} |`);
    }
    lines.push('');
  }
  return lines.join('\n');
}

const webPage = p => `${path.posix.dirname(p)}/${webName(path.posix.basename(p))}`;
const navOf = pages => pages.map(p => (p.pages ? { group: p.group, icon: p.icon, pages: navOf(p.pages) } : webPage(p.path)));
const tabNav = tab => ({ tab: tab.tab, groups: [
  { group: 'Inicio', pages: navOf([tab.home, ...(tab.start ?? [])]) },
  ...groupsOf(tab).map(g => ({ group: g.group, ...(g.icon ? { icon: g.icon } : {}), pages: navOf(g.pages) })),
] });

// Un documento nuevo no puede quedar fuera del menú, ni el menú nombrar uno que no existe.
export function checkListed(paths, dirs, root = docsRoot) {
  const files = dirs.flatMap(dir => fs.readdirSync(path.join(root, dir)).filter(f => f.endsWith('.md')).map(f => `${dir}/${f.slice(0, -3)}`));
  const missing = files.filter(f => !paths.includes(f));
  if (missing.length) throw new Error(`falta en scripts/docs-site/menu.mjs: ${missing.join(', ')}`);
  const gone = paths.filter(p => dirs.includes(path.posix.dirname(p)) && !files.includes(p));
  if (gone.length) throw new Error(`sobra en scripts/docs-site/menu.mjs: ${gone.join(', ')}`);
}

// La guía es la única fuente de los nombres y las cuatro condiciones de cada área.
export function auditCatalog() {
  const guide = fs.readFileSync(path.join(docsRoot, 'guides/auditoria-tecnica.md'), 'utf8');
  const rows = guide.split(/\r?\n/).filter(line => /^\| A\d\d · /.test(line))
    .map(line => line.split('|').slice(1, -1).map(cell => cell.trim()));
  if (rows.length !== 16 || rows.some((row, i) => row.length !== 5 || row.some(cell => !cell)
    || !row[0].startsWith('A' + String(i + 1).padStart(2, '0') + ' · '))) {
    throw new Error('El simulador de auditoría requiere las áreas A01–A16 en orden con cuatro controles cada una.');
  }
  return rows;
}

function auditSimulator(source) {
  return source.replace('/* catálogo de la guía */', () => auditCatalog().map(row => JSON.stringify(row)).join(',\n    '));
}

export function build(outDir) {
  const byReadme = tabs.flatMap(t => t.dir ?? []);
  checkListed(explicitPages.map(p => p.path), [...publishedDirs].filter(dir => !byReadme.includes(dir)));
  fs.rmSync(outDir, { recursive: true, force: true });
  fs.mkdirSync(outDir, { recursive: true });
  for (const dir of publishedDirs) {
    fs.mkdirSync(path.join(outDir, dir), { recursive: true });
    for (const file of fs.readdirSync(path.join(docsRoot, dir)).filter(f => f.endsWith('.md'))) {
      const source = fs.readFileSync(path.join(docsRoot, dir, file), 'utf8');
      const home = tabs.find(t => t.home.path === `${dir}/${file.slice(0, -3)}`);
      const src = home ? homeBody(source, home) : source;
      fs.writeFileSync(path.join(outDir, dir, `${webName(file.slice(0, -3))}.md`), convert(src, `${dir}/${file}`));
    }
  }
  for (const tab of tabs.filter(t => t.dir === 'decisions')) writeThemes(outDir, tab);
  const inventory = path.join(docsRoot, inventoryFile);
  if (fs.existsSync(inventory)) {
    const page = referencePage(JSON.parse(fs.readFileSync(inventory, 'utf8')));
    fs.writeFileSync(path.join(outDir, path.posix.dirname(inventoryFile), 'referencia.md'), convert(page, 'despliegue/referencia.md'));
  }
  const manual = manualGroups();
  for (const page of manual.flatMap(g => g.pages)) {
    fs.mkdirSync(path.dirname(path.join(outDir, page)), { recursive: true });
    const source = path.join(docsRoot, `${page}.mdx`);
    const target = path.join(outDir, `${page}.mdx`);
    if (page === 'manual/pruebas/auditoria-tecnica') {
      fs.writeFileSync(target, auditSimulator(fs.readFileSync(source, 'utf8')));
    } else {
      const text = fs.readFileSync(source, 'utf8');
      fs.writeFileSync(target, page.startsWith(`${manualDir}/pruebas/`) ? text : foldTesting(text));
    }
  }
  // Las capturas de cada área (docs/manual/<área>/img/, las saca scripts/capturas-manual.mjs del front).
  for (const area of new Set(manual.flatMap(g => g.pages).map(p => path.posix.dirname(p)))) {
    const images = path.join(docsRoot, area, 'img');
    if (fs.existsSync(images)) fs.cpSync(images, path.join(outDir, area, 'img'), { recursive: true });
  }
  fs.copyFileSync(path.join(here, 'index.mdx'), path.join(outDir, 'index.mdx'));
  // Los colores de cada área y los detalles del manual (Mintlify carga solo los .css de la raíz).
  fs.copyFileSync(path.join(here, 'estilo.css'), path.join(outDir, 'estilo.css'));
  const config = {
    $schema: 'https://mintlify.com/docs.json',
    theme: 'mint',
    name: 'ArquitecturaBaseMultitenant',
    colors: { primary: '#2563EB', light: '#60A5FA', dark: '#1D4ED8' },
    icons: { library: 'lucide' },
    // Un solo idioma: pone en español los textos propios de Mintlify, como «En esta página».
    navigation: { languages: [{ language: 'es', default: true,
      tabs: [
        // Quien usa el producto busca con sus palabras: el manual sale antes que la documentación técnica; los recorridos de QA, no.
        { tab: 'Cómo funciona', groups: [{ group: 'Inicio', pages: ['index'] },
          ...manual.map(group => (group.pages[0].startsWith(`${manualDir}/pruebas/`) ? group : { ...group, boost: 2 }))] },
        ...tabs.map(tabNav),
      ],
    }] },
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

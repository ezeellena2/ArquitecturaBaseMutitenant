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
  { tab: 'Desarrollo', groups: [
    { group: 'Desarrollo', dir: 'architecture', pages: ['architecture/README'] },
    { group: 'Arquitectura', dir: 'architecture', pages: [
      { group: 'Backend', icon: 'server', pages: ['architecture/backend', 'architecture/backend-stack', 'architecture/backend-capas', 'architecture/backend-peticion', 'architecture/backend-datos', 'architecture/backend-seguridad', 'architecture/backend-operacion', 'architecture/backend-hosting'] },
      'architecture/multitenancy',
      { group: 'Datos de referencia', icon: 'globe', pages: ['architecture/datos-de-referencia', 'architecture/datos-de-referencia-monedas', 'architecture/datos-de-referencia-paises', 'architecture/datos-de-referencia-zonas-horarias', 'architecture/datos-de-referencia-culturas', 'architecture/datos-de-referencia-identificacion-fiscal'] },
      'architecture/estandares', 'architecture/arbol'] },
    { group: 'Procesamiento en segundo plano', dir: 'architecture', pages: ['architecture/trabajos-de-fondo', 'architecture/workers-y-consumo', 'architecture/limpiezas-y-retencion', 'architecture/hangfire', 'architecture/rabbitmq'] },
    { group: 'Cuentas y accesos', dir: 'features', pages: ['features/identidad', 'features/personal', 'features/inicio',
      { group: 'Notificaciones', icon: 'bell', pages: ['features/notificaciones', 'features/notificaciones-comunicaciones', 'features/notificaciones-integracion', 'features/notificaciones-entrega'] },
      'features/organizaciones', 'features/roles', 'features/sitio-publico',
      { group: 'Plataforma', icon: 'shield', pages: ['features/plataforma', 'features/plataforma-operadores', 'features/plataforma-segundo-factor', 'features/plataforma-organizaciones', 'features/plataforma-cuentas', 'features/plataforma-recuperaciones', 'features/plataforma-legales-y-auditoria', 'features/plataforma-configuracion'] }] },
    { group: 'Módulos y contratos', dir: 'features', pages: [
      { group: 'Módulos y suscripciones', icon: 'boxes', pages: ['features/modulos-y-suscripciones', 'features/modulos-operacion'] },
      { group: 'Formularios', icon: 'clipboard-list', pages: ['features/formularios', 'features/formularios-catalogos', 'features/formularios-carpetas', 'features/formularios-personas', 'features/formularios-diseno', 'features/formularios-respuestas', 'features/formularios-reglas', 'features/formularios-documentos', 'features/formularios-integracion'] },
      { group: 'WhatsApp', icon: 'message-circle', pages: ['features/whatsapp', 'features/whatsapp-numeros', 'features/whatsapp-atencion', 'features/whatsapp-contactos', 'features/whatsapp-plantillas-y-difusiones', 'features/whatsapp-flows', 'features/whatsapp-entrega', 'features/whatsapp-privacidad'] },
      { group: 'Asistente', icon: 'sparkles', pages: ['features/asistente', 'features/asistente-configuracion', 'features/asistente-turnos', 'features/asistente-conversaciones', 'features/asistente-acciones', 'features/asistente-whatsapp'] },
      'features/reportes', 'features/mcp', 'features/contrato-http'] },
    { group: 'Auditoría técnica', dir: 'features', pages: ['features/auditoria-tecnica', 'guides/auditoria-tecnica'] },
    { group: 'Recetas', dir: 'guides', pages: ['guides/leer-backend', 'guides/agregar-un-area', 'guides/permiso-nuevo', 'guides/prefijo-de-backend', 'guides/migracion', 'guides/agregar-una-accion-al-asistente', 'guides/agregar-una-herramienta-al-asistente', 'guides/e2e-whatsapp', 'guides/quitar-whatsapp', 'guides/quitar-formularios', 'guides/quitar-asistente', 'guides/quitar-integraciones'] },
    { group: 'Operación', dir: 'operations', first: [] },
    { group: 'Cómo trabajamos', dir: 'guides', pages: ['guides/nuevo-desarrollo', 'guides/conducir-una-etapa', 'guides/etapa-en-paralelo', 'guides/revisar-arquitectura', 'guides/bot-de-desarrollo', 'architecture/arnes', 'guides/reglas-del-cambio', 'guides/agregar-un-arnes'] },
  ] },
  { tab: 'Despliegue', groups: [{ group: 'Despliegue', dir: 'despliegue', first: ['README', 'levantar-en-local', 'secretos', 'referencia', 'arranque', 'en-pantalla', 'base-de-datos', 'redis-y-cache', 'identidad-y-certificados', 'correo', 'whatsapp-y-meta', 'ia', 'dominios-y-proxies', 'salud-y-ops', 'archivos', 'front', 'azure'] }] },
  { tab: 'Reglas', groups: [{ group: 'Reglas', dir: 'rules', first: ['README'], byIndex: true }] },
  { tab: 'Decisiones', groups: [{ group: 'Decisiones', dir: 'decisions', first: ['README'], byIndex: true }] },
];
// La primera página de un subgrupo es su resumen: en el menú se llama «Resumen», bajo el nombre del subgrupo.
const summaryPages = new Set(sections.flatMap(s => s.groups.flatMap(g => (g.pages ?? [])
  .filter(p => typeof p !== 'string').map(p => p.pages[0]))));
const publishedDirs = new Set(sections.flatMap(s => s.groups.map(g => g.dir)));
// El manual (docs/manual/<área>/*.mdx) es la pestaña «Cómo funciona»: una carpeta por área, escrita
// para quien usa el producto. Va en MDX tal cual (pasos, recuadros, tarjetas), sin escapar.
const manualDir = 'manual';
// Las fichas conservan su URL y su contenido técnico. El enlace lleva a la tarea correspondiente.
const manualForFeature = {
  modulos: 'plataforma/modulos',
  'auditoria-tecnica': 'pruebas/auditoria-tecnica',
  identidad: 'identidad/index', personal: 'identidad/persona-o-empresa',
  inicio: 'identidad/inicio', notificaciones: 'identidad/avisos', organizaciones: 'organizacion/usuarios', roles: 'organizacion/roles',
  'sitio-publico': 'organizacion/pagina-publica', plataforma: 'plataforma/index',
  formularios: 'formularios/index', whatsapp: 'whatsapp/index', asistente: 'asistente/index',
  reportes: 'asistente/reportes', mcp: 'organizacion/integraciones',
  // Las subpáginas que tienen una tarea propia en el manual; las demás heredan el de su ficha.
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
export function rewriteLink(target, fileRel) {
  if (/^([a-z]+:|#|\/)/i.test(target)) return target;
  const [rawPath, anchor] = target.split('#');
  if (!rawPath) return target;
  const resolved = path.posix.normalize(path.posix.join('docs', path.posix.dirname(fileRel), decodeURI(rawPath)));
  const hash = anchor ? `#${anchor}` : '';
  const manual = resolved.match(/^docs\/manual\/(.+)\.mdx$/);
  if (manual) return `/manual/${manual[1]}${hash}`;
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
  // La regla de una ficha (docs/rules) va en un recuadro arriba.
  // Las marcas de etapa «(E12)» son para el arnés (HarnessTests): en la web no se muestran.
  const withRule = (fileRel.startsWith('rules/') ? body.replace(/ ?\(E\d+[a-z]?(?:, [^)]*)?\)/g, '') : body)
    .replace(/^\*\*Regla:\*\* (.+)$/m, '<Info>\n**Regla:** $1\n</Info>');
  // El estado de una decisión va en un recuadro: amarillo si ya no rige.
  const withState = fileRel.startsWith('decisions/') ? withRule.replace(/^\*\*Estado:\*\* (.+)$/m, (_, rest) =>
    /^reemplazada/.test(rest) ? `<Warning>\n**Estado:** ${rest}\n</Warning>` : `<Info>\n**Estado:** ${rest}\n</Info>`) : withRule;
  const topic = fileRel.startsWith('decisions/') && title.match(/^ADR \d+ · (.+)$/)?.[1];
  const sidebar = topic ? `sidebarTitle: ${JSON.stringify(topic)}\n` : summaryPages.has(fileRel.slice(0, -3)) ? 'sidebarTitle: "Resumen"\n' : '';
  // Una subpágina de una ficha (features/whatsapp-chats) hereda el manual de su ficha si no tiene uno propio.
  const featureName = path.posix.basename(fileRel, '.md');
  const featureKey = Object.keys(manualForFeature).filter(k => featureName === k || featureName.startsWith(`${k}-`))
    .sort((a, b) => b.length - a.length)[0];
  const guide = fileRel.startsWith('features/') && manualForFeature[featureKey];
  const links = guide
    ? `<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/${guide}) · [Recorridos de QA](/manual/pruebas/index)</Tip>\n\n`
    : '';
  return `---\ntitle: ${JSON.stringify(title)}\n${sidebar}---\n\n${links}${withState.replace(/^\n+/, '')}`;
}

// Una carpeta con portada agrupada (byIndex): cada «## Grupo» de su README es un grupo del menú, con las
// páginas que enlaza. Una página que la portada no enlaza falla acá, para que nunca quede fuera del menú.
export function indexGroups(dir, root = docsRoot) {
  const index = fs.readFileSync(path.join(root, dir, 'README.md'), 'utf8').replace(/\r\n/g, '\n');
  const groups = [];
  for (const part of index.split(/^## /m).slice(1)) {
    const [heading, ...rest] = part.split('\n');
    // Solo cuentan las filas de las tablas: una lista o un párrafo puede nombrar páginas de otros grupos.
    // La primera celda identifica la decisión. Las demás pueden citar decisiones de otros temas.
    const rows = rest.filter(line => line.startsWith('|'))
      .map(line => dir === 'decisions' ? line.split('|')[1] : line).join('\n');
    const pages = [...new Set([...rows.matchAll(/\]\(([\w-]+)\.md\)/g)].map(m => m[1]))];
    if (pages.length) groups.push({ group: heading.trim(), pages: pages.map(n => `${dir}/${webName(n)}`) });
  }
  const linked = new Set(groups.flatMap(g => g.pages));
  const missing = fs.readdirSync(path.join(root, dir)).filter(f => f.endsWith('.md') && f !== 'README.md')
    .map(f => `${dir}/${f.slice(0, -3)}`).filter(p => !linked.has(p));
  if (missing.length) throw new Error(`${dir}/README.md no enlaza: ${missing.join(', ')}`);
  return groups;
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

// Una entrada de `pages` puede ser un subgrupo ({ group, icon, pages }): un tema amplio con una página por parte.
const webPage = p => `${path.posix.dirname(p)}/${webName(path.posix.basename(p))}`;
const subPages = pages => pages.flatMap(p => (typeof p === 'string' ? [p] : subPages(p.pages)));
const navOf = pages => pages.flatMap(p => (typeof p === 'string'
  ? (fs.existsSync(path.join(docsRoot, `${p}.md`)) ? [webPage(p)] : [])
  : [{ group: p.group, ...(p.icon ? { icon: p.icon } : {}), pages: navOf(p.pages) }]));
const pagesOf = ({ dir, first, pages }) => {
  if (pages) return navOf(pages);
  const names = fs.readdirSync(path.join(docsRoot, dir)).filter(f => f.endsWith('.md')).map(f => f.slice(0, -3));
  names.sort();
  return [...first.filter(n => names.includes(n)), ...names.filter(n => !first.includes(n))].map(n => `${dir}/${webName(n)}`);
};

// Una carpeta repartida en grupos con «pages» no puede dejar un documento fuera del menú.
export function checkListed(groups, root = docsRoot) {
  for (const dir of new Set(groups.filter(g => g.pages).map(g => g.dir))) {
    const listed = new Set(groups.filter(g => g.pages).flatMap(g => subPages(g.pages)));
    const missing = fs.readdirSync(path.join(root, dir)).filter(f => f.endsWith('.md')).map(f => `${dir}/${f.slice(0, -3)}`).filter(p => !listed.has(p));
    if (missing.length) throw new Error(`falta en el menú: ${missing.join(', ')}`);
  }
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
  for (const s of sections) checkListed(s.groups);
  fs.rmSync(outDir, { recursive: true, force: true });
  fs.mkdirSync(outDir, { recursive: true });
  for (const dir of publishedDirs) {
    fs.mkdirSync(path.join(outDir, dir), { recursive: true });
    for (const file of fs.readdirSync(path.join(docsRoot, dir)).filter(f => f.endsWith('.md'))) {
      const src = fs.readFileSync(path.join(docsRoot, dir, file), 'utf8');
      fs.writeFileSync(path.join(outDir, dir, `${webName(file.slice(0, -3))}.md`), convert(src, `${dir}/${file}`));
    }
  }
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
        ...sections.map(({ tab, groups }) => ({ tab, groups: groups.flatMap(g => g.byIndex
          ? [{ group: g.group, pages: [`${g.dir}/index`] }, ...indexGroups(g.dir)]
          : [{ group: g.group, pages: pagesOf(g) }]) })),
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

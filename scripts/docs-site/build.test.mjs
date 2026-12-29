import test from 'node:test';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { convert, rewriteLink } from './build.mjs';
import { badDrawings, problems } from './dibujos.mjs';

test('el menú muestra el tema y el artículo conserva el identificador de la decisión', () => {
  const page = convert('# ADR 0076 · Mensajes y trabajos\n', 'decisions/0076-t.md');
  assert.match(page, /title: "ADR 0076 · Mensajes y trabajos"\nsidebarTitle: "Mensajes y trabajos"\nicon: "circle-check"/);
  // El ícono distingue la que ya no rige y la que falta programar.
  assert.match(convert('# ADR 0041 · T\n\n**Estado:** reemplazada por la 0043\n', 'decisions/0041-t.md'), /icon: "archive"/);
  assert.match(convert('# ADR 0081 · T\n\n**Estado:** vigente · **Programada:** no (E10)\n', 'decisions/0081-t.md'), /icon: "clock"/);
});

test('del área técnica se llega a la tarea y al recorrido de QA', () => {
  const ayuda = convert('# Soporte y seguimiento de pedidos\n', 'features/soporte.md');
  assert.ok(ayuda.includes('(/manual/organizacion/soporte)'));
  const trabajos = convert('# Trabajos de Plataforma\n', 'features/plataforma-trabajos.md');
  assert.ok(trabajos.includes('(/manual/plataforma/trabajos)'));
  const page = convert('# Identidad e ingreso\n', 'features/identidad.md');
  assert.match(page, /\(\/manual\/identidad\/index\)/);
  assert.match(page, /\(\/manual\/pruebas\/index\)/);
  assert.doesNotMatch(convert('# HTTP', 'features/contrato-http.md'), /\/manual\//);
});

test('el sitio armado permite ir de la portada al manual, a QA y a cada motor por nombre', async t => {
  const fs = await import('node:fs');
  const os = await import('node:os');
  const path = await import('node:path');
  const { build } = await import('./build.mjs');
  const out = fs.mkdtempSync(path.join(os.tmpdir(), 'sitio-'));
  t.after(() => fs.rmSync(out, { recursive: true, force: true }));
  build(out);
  const read = file => fs.readFileSync(path.join(out, file), 'utf8');
  const { navigation: { languages: [{ language, tabs }] } } = JSON.parse(read('docs.json'));
  assert.equal(language, 'es');
  // Un subgrupo (un tema con una página por parte) se recorre como sus páginas.
  const flat = list => list.flatMap(p => (typeof p === 'string' ? [p] : flat(p.pages)));
  const pages = tabs.flatMap(tab => tab.groups.flatMap(group => flat(group.pages)));
  assert.equal(new Set(pages).size, pages.length);
  const manual = tabs.find(tab => tab.tab === 'Cómo funciona');
  const home = read('index.mdx');
  const simulator = read('manual/pruebas/auditoria-tecnica.mdx');
  const controls = read('guides/auditoria-tecnica.md').split(/\r?\n/).filter(line => /^\| A\d\d · /.test(line));
  assert.equal(controls.length, 16);
  for (const line of controls) {
    const row = line.split('|').slice(1, -1).map(cell => cell.trim());
    assert.equal(row.length, 5);
    assert.ok(simulator.includes(JSON.stringify(row)), 'Faltan controles de ' + row[0]);
  }
  const background = tabs.flatMap(tab => tab.groups).find(group => group.pages.includes('architecture/trabajos-de-fondo'));
  const inventory = read('architecture/trabajos-de-fondo.md');
  for (const topic of ['workers-y-consumo', 'limpiezas-y-retencion']) {
    const target = 'architecture/' + topic;
    assert.ok(background.pages.includes(target), target);
    assert.ok(inventory.includes('(/' + target + ')'), target);
  }
  assert.equal(home.match(/^title: /gm)?.length, 1);
  // En el buscador, el manual sale antes que la documentación técnica y que los recorridos de QA.
  assert.deepEqual(manual.groups.slice(1).filter(group => !group.boost).map(group => group.pages[0]), ['manual/pruebas/index']);
  for (const group of manual.groups.slice(1)) assert.ok(home.includes('/' + group.pages[0]), group.group);
  for (const target of ['architecture/hangfire', 'architecture/rabbitmq', 'manual/pruebas/index']) {
    assert.ok(pages.includes(target), target);
  }
  for (const page of pages) {
    const content = read(page + (page === 'index' || page.startsWith('manual/') ? '.mdx' : '.md'));
    if (page.startsWith('features/') && page !== 'features/contrato-http') {
      assert.match(content, /\[Ver el manual\]\(\/manual\//, page);
    }
    if (page.startsWith('manual/') && !page.endsWith('/index')) {
      assert.match(content, /^## Para probar\r?\n\s*\S/m, page);
    }
    // Los recorridos de QA van sin capturas, como en impacto.mjs: son casos, no tareas de una pantalla.
    if (page.startsWith('manual/') && !page.startsWith('manual/pruebas/')) {
      const images = [...content.matchAll(/<img\s+src="\/([^"]+)"\s+alt="([^"]+)"/g)];
      assert.ok(images.length, 'Falta captura con texto alternativo en ' + page);
      for (const [,src,alt] of images) {
        assert.equal(path.posix.dirname(src),path.posix.dirname(page)+'/img',page);
        assert.ok(alt.trim().length > 8, page);
        const jpg = fs.readFileSync(path.join(out,src));
        assert.ok(jpg.length>1000 && jpg.readUInt16BE()===0xffd8 && jpg.readUInt16BE(jpg.length-2)===0xffd9,src);
      }
    }
    for (const [, target] of content.matchAll(/(?:href="|\]\()\/(manual\/[^")#?\s]+)/g)) {
      if (!target.includes('/img/')) assert.ok(pages.includes(target), page + ' → ' + target);
    }
  }
});

test('el título sale del primer # y va al frontmatter', () => {
  const out = convert('# Guardado: una sola forma\n\nTexto.', 'rules/guardado.md');
  assert.match(out, /^---\ntitle: "Guardado: una sola forma"\nsidebarTitle: "Guardar"\nicon: "save"\n---\n\nTexto\.\n$/);
});

test('escapa < y llaves fuera del código, y deja el código intacto', () => {
  const out = convert('# T\n\nI<X>Service y {{1}} pero `I<X>Service {x}`\n\n```cs\nif (a < b) { }\n```', 'rules/a.md');
  assert.ok(out.includes('I&lt;X>Service y &#123;&#123;1&#125;&#125; pero `I<X>Service {x}`'));
  assert.ok(out.includes('if (a < b) { }'));
});

test('en una tabla escapa celda por celda aunque un | corte el código', () => {
  const out = convert('# T\n\n| a | `{title:string|null}` |', 'features/a.md');
  assert.ok(out.includes('`&#123;title:string|null&#125;`'));
});

test('los links a docs publicados van a la web y los demás a GitHub', () => {
  assert.equal(rewriteLink('../rules/guardado.md#como', 'features/roles.md'), '/rules/guardado#como');
  assert.equal(rewriteLink('README.md', 'decisions/0060-x.md'), '/decisions/index');
  assert.equal(rewriteLink('../plans/x.md', 'rules/a.md'), 'https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/x.md');
  assert.equal(rewriteLink('../../AGENTS.md', 'rules/a.md'), 'https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md');
  assert.equal(rewriteLink('https://x.com', 'rules/a.md'), 'https://x.com');
  assert.equal(rewriteLink('../manual/identidad/index.mdx', 'rules/a.md'), '/manual/identidad/index');
});

test('el manual arma un grupo por área, ordenado por ordenArea y orden', async () => {
  const fs = await import('node:fs');
  const os = await import('node:os');
  const path = await import('node:path');
  const { manualGroups } = await import('./build.mjs');
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'manual-'));
  const write = (rel, text) => { fs.mkdirSync(path.dirname(path.join(root, rel)), { recursive: true }); fs.writeFileSync(path.join(root, rel), text); };
  write('manual/b/index.mdx', '---\ntitle: "Área B"\nordenArea: 1\norden: 0\n---\n');
  write('manual/b/dos.mdx', '---\ntitle: "Dos"\norden: 2\n---\n');
  write('manual/b/uno.mdx', '---\ntitle: "Uno"\norden: 1\n---\n');
  write('manual/a/index.mdx', '---\ntitle: "Área A"\nordenArea: 2\norden: 0\n---\n');
  assert.deepEqual(manualGroups(root), [
    { group: 'Área B', pages: ['manual/b/index', 'manual/b/uno', 'manual/b/dos'] },
    { group: 'Área A', pages: ['manual/a/index'] },
  ]);
  fs.rmSync(root, { recursive: true, force: true });
});

test('lo que es para quien prueba queda plegado, y lo demás de la página, a la vista', async () => {
  const { foldTesting } = await import('./build.mjs');
  const page = '## Paso a paso\n\nTocá.\n\n## Para probar\n\nSimulá.\n\n<Frame>x</Frame>\n\n## Seguí con\n\nOtra.\n';
  const folded = foldTesting(page);
  assert.match(folded, /## Para probar\n\n<Accordion title="[^"]+">\n\nSimulá\.\n\n<Frame>x<\/Frame>\n\n<\/Accordion>\n\n## Seguí con\n\nOtra\.\n$/);
  assert.ok(folded.startsWith('## Paso a paso\n\nTocá.\n\n'));
  assert.equal(foldTesting('## Paso a paso\n\nTocá.\n'), '## Paso a paso\n\nTocá.\n');
});

test('la regla de una ficha va en un recuadro', () => {
  const out = convert('# Guardado\n\n**Regla:** se guarda con `X`.\n', 'rules/guardado.md');
  assert.match(out, /<Info>\n\*\*Regla:\*\* se guarda con `X`\.\n<\/Info>/);
});

test('la portada de reglas arma el menú por grupo y falla si una ficha queda afuera', async () => {
  const fs = await import('node:fs');
  const os = await import('node:os');
  const path = await import('node:path');
  const { indexGroups } = await import('./build.mjs');
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'rules-'));
  fs.mkdirSync(path.join(root, 'rules'));
  for (const f of ['guardado', 'cache', 'logs']) fs.writeFileSync(path.join(root, 'rules', `${f}.md`), '# x\n');
  fs.writeFileSync(path.join(root, 'rules', 'README.md'), '# Reglas\n\n## Empezar\n\n1. [logs](logs.md), lo primero.\n\n## Datos\n\n| a | [guardado](guardado.md) |\n| b | [cache](cache.md) |\n\n## Código\n\n| c | [logs](logs.md) |\n');
  assert.deepEqual(indexGroups('rules', root), [
    { group: 'Datos', pages: ['rules/guardado', 'rules/cache'] },
    { group: 'Código', pages: ['rules/logs'] },
  ]);
  fs.writeFileSync(path.join(root, 'rules', 'tests.md'), '# x\n');
  assert.throws(() => indexGroups('rules', root), /no enlaza: rules\/tests/);
  fs.rmSync(root, { recursive: true, force: true });
});

test('en las fichas la web oculta las marcas de etapa, no los paréntesis comunes', () => {
  const out = convert('# T\n\n- `RoleTests` (E4): x\n- `OtherTests` (E13, Tanda 10A)\n- formato (E.164)\n', 'rules/t.md');
  assert.match(out, /`RoleTests`: x/);
  assert.match(out, /`OtherTests`\n/);
  assert.match(out, /formato \(E\.164\)/);
  assert.match(convert('# T\n\nVer (E4).\n', 'features/t.md'), /Ver \(E4\)\./);
});

test('la referencia de configuración sale del inventario, por grupo y con su variable de entorno', async () => {
  const { referencePage } = await import('./build.mjs');
  const page = referencePage({ claves: [
    { clave: 'Cache:Redis:ConnectionString', grupo: 'Caché', descripcion: 'Conexión a Redis.', defecto: null, secreto: true, obligatoriaEnProduccion: true, enLocal: 'AppHost', estado: 'existe', tarea: null },
    { clave: 'Files:Blob:Container', grupo: 'Archivos', descripcion: 'Contenedor | Blob.', defecto: 'files', secreto: false, obligatoriaEnProduccion: false, enLocal: 'no hace falta', estado: 'planeada', tarea: 'B3' },
    { clave: 'VITE_AUTH_ISSUER', grupo: 'Front', descripcion: 'Emisor.', defecto: 'https://localtest.me:5174/', secreto: false, obligatoriaEnProduccion: true, enLocal: 'no hace falta', estado: 'existe', tarea: null },
  ] });
  assert.match(page, /## Caché\n/);
  assert.match(page, /\| `Cache:Redis:ConnectionString` \| `Cache__Redis__ConnectionString` \| Conexión a Redis\. \| — \| sí \| sí \| AppHost \|/);
  assert.match(page, /`Files:Blob:Container` \(planeada, B3\)/);
  assert.match(page, /Contenedor \\\| Blob\./);
  assert.match(page, /\| `VITE_AUTH_ISSUER` \| — \|/);
});

test('el estado de una decisión va en un recuadro, amarillo si fue reemplazada', () => {
  assert.match(convert('# ADR 0062 · T\n\n**Estado:** enmendada · **Programada:** sí\n', 'decisions/0062-t.md'), /<Info>\n\*\*Estado:\*\* enmendada · \*\*Programada:\*\* sí\n<\/Info>/);
  assert.match(convert('# ADR 0041 · T\n\n**Estado:** reemplazada por la 0043\n', 'decisions/0041-t.md'), /<Warning>\n\*\*Estado:\*\* reemplazada/);
  assert.doesNotMatch(convert('# T\n\n**Estado:** cerrado\n', 'plans/t.md'), /<Info>/);
});

test('una página nueva tiene que estar en el menú, y el menú no nombra una que ya no está', async () => {
  const fs = await import('node:fs');
  const os = await import('node:os');
  const path = await import('node:path');
  const { checkListed } = await import('./build.mjs');
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'guides-'));
  fs.mkdirSync(path.join(root, 'guides'));
  for (const f of ['a', 'b']) fs.writeFileSync(path.join(root, 'guides', `${f}.md`), '# x\n');
  const paths = ['guides/a', 'guides/b', 'rules/README'];
  assert.doesNotThrow(() => checkListed(paths, ['guides'], root));
  fs.writeFileSync(path.join(root, 'guides', 'c.md'), '# x\n');
  assert.throws(() => checkListed(paths, ['guides'], root), /falta en scripts\/docs-site\/menu\.mjs: guides\/c/);
  assert.throws(() => checkListed([...paths, 'guides/c', 'guides/z'], ['guides'], root), /sobra en scripts\/docs-site\/menu\.mjs: guides\/z/);
  fs.rmSync(root, { recursive: true, force: true });
});

test('cada pestaña abre con una tarjeta por grupo, y cada página se presenta con su ícono', async t => {
  const fs = await import('node:fs');
  const os = await import('node:os');
  const path = await import('node:path');
  const { build } = await import('./build.mjs');
  const out = fs.mkdtempSync(path.join(os.tmpdir(), 'portadas-'));
  t.after(() => fs.rmSync(out, { recursive: true, force: true }));
  build(out);
  const read = page => fs.readFileSync(path.join(out, `${page}.md`), 'utf8');
  const tabs = JSON.parse(fs.readFileSync(path.join(out, 'docs.json'), 'utf8')).navigation.languages[0].tabs.slice(1);
  const flat = list => list.flatMap(p => (typeof p === 'string' ? [p] : flat(p.pages)));
  assert.deepEqual(tabs.map(tab => tab.tab), ['Desarrollo', 'Despliegue', 'Reglas', 'Decisiones']);
  for (const { tab, groups: [start, ...groups] } of tabs) {
    const home = read(start.pages[0]);
    assert.match(home, /^title: "¿/m, tab);
    for (const group of groups) {
      assert.ok(group.icon, `${tab} · ${group.group} no tiene ícono`);
      assert.ok(home.includes(`<Card title=${JSON.stringify(group.group)} icon="${group.icon}" href="/${flat(group.pages)[0]}">`), group.group);
    }
    for (const page of flat([...start.pages, ...groups.flatMap(g => g.pages)])) assert.match(read(page), /^icon: "/m, page);
  }
  // Una decisión sin archivo propio vive en la página de su tema, y los enlaces llevan ahí.
  assert.match(read('decisions/tema-identidad-y-cuentas'), /\*\*0030\*\*/);
  // El tema tiene dos tablas con columnas distintas: ni los encabezados ni una columna que falta son decisiones.
  assert.match(read('decisions/tema-identidad-y-cuentas'), /^- \*\*0009\*\* \(reemplazada por 0030\)\. /m);
  for (const group of tabs.at(-1).groups.slice(1)) assert.doesNotMatch(read(flat(group.pages)[0]), /undefined|\*\*(?:Nº|---)\*\*/, group.group);
  assert.equal(rewriteLink('../decisions/README.md', 'features/identidad.md', 'ADR 0030'), '/decisions/tema-identidad-y-cuentas');
  assert.equal(rewriteLink('../decisions/README.md', 'features/identidad.md', 'decisiones'), '/decisions/index');
});

test('un enlace que dice el nombre del archivo muestra el nombre que la página tiene en el menú', () => {
  assert.match(convert('# T\n\nVer [guardado](guardado.md) y [cómo guardar](guardado.md).\n', 'rules/t.md'), /Ver \[Guardar\]\(\/rules\/guardado\) y \[cómo guardar\]\(\/rules\/guardado\)\./);
});

test('cada dibujo de la documentación es corto y se lee en el celular', () => {
  assert.deepEqual(badDrawings(fileURLToPath(new URL('../../docs/', import.meta.url))), []);
  assert.deepEqual(problems('flowchart TD\n  A["Uno"] --> B["Dos"]\n  B -->|"Si falla"| A\n'), []);
  assert.deepEqual(problems('flowchart LR\n  A["Uno"] --> B\n'), ['empieza con «flowchart TD»', 'la caja B no tiene texto']);
  const wide = 'flowchart TD\n' + ['B', 'C', 'D', 'E'].map(id => `  A["Uno"] --> ${id}["Otra"]`).join('\n');
  assert.deepEqual(problems(wide), ['4 cajas una al lado de la otra; máximo 3']);
});

test('un dibujo sale con el color de su pestaña sin que la página lo escriba', () => {
  const drawing = file => convert('# T\n\n```mermaid\nflowchart TD\n  A --> B\n```\n', file).match(/```mermaid\n(.*)\nflowchart TD/)?.[1];
  assert.match(drawing('features/asistente.md'), /'primaryBorderColor':'#4F46E5'/);
  assert.match(drawing('despliegue/correo.md'), /'primaryBorderColor':'#EA580C'/);
  assert.match(drawing('rules/guardado.md'), /'primaryBorderColor':'#059669'/);
  const own = '# T\n\n```mermaid\n%%{init: {}}%%\nflowchart TD\n```\n';
  assert.equal(convert(own, 'features/asistente.md').match(/%%\{init/g).length, 1);
});

test('la fecha de revisión va al pie y el renglón «Parte de…» pasa abajo del título', () => {
  const page = convert('# T\n\n**Revisado:** 2026-12-13\n\nDe qué trata.\n', 'features/t.md');
  assert.match(page, /---\n\nDe qué trata\.\n\n---\n\n\*Revisado el 13\/12\/2026\.\*\n$/);
  assert.match(convert('# T\n\nParte de la [arquitectura](backend.md). Las herramientas.\n\n## 1\n', 'architecture/t.md'), /description: "Las herramientas\."\n---\n\n## 1/);
});

test('la comprobación pública distingue una versión vieja y no consulta archivos ajenos al sitio', async () => {
  const { paginas, coincide }=await import('./publicado.mjs');
  const cambios=[
    '+++ b/docs/plans/privado/plan.md','+Una decisión pendiente de implementación.',
    '+++ b/docs/manual/organizacion/usuarios.mdx','+**Consultar.** Elegí la acción [Ver detalle](/otra).',
    '+++ b/docs/manual/organizacion/img/foto.jpg','+++ /dev/null',
  ].join('\n');
  const lista=paginas(cambios, ruta=>ruta==='manual/organizacion/usuarios.mdx' ? '---\ntitle: "Usuarios"\n---\n## Para probar\n' : null);
  assert.equal(lista.length,1);
  const [pagina]=lista;
  assert.equal(pagina.ruta,'manual/organizacion/usuarios');
  const actual='# Usuarios\n## Para probar\n> **Consultar.** Elegí la acción [Ver detalle](https://ejemplo.test/otra.md).';
  assert.ok(coincide(pagina,actual));
  assert.ok(!coincide(pagina,actual.replace('Ver detalle','Editar')));
  assert.ok(!coincide(pagina,actual.replace('Para probar','Otro')));
  assert.ok(!coincide(pagina,'<html>Iniciar sesión</html>'));
});

test('la comprobación pública avisa si la versión anterior también satisface la estructura', async () => {
  const { paginas, contrastar }=await import('./publicado.mjs');
  const enlace='Consultá [los permisos de los operadores]';
  for (const cambio of [
    '-Vence en 7 días\n+Vence en 5 días',
    '-Esta explicación ya no corresponde.',
    '-'+enlace+'(/antes)\n+'+enlace+'(/ahora)',
  ]) {
    const lista=paginas('+++ b/docs/manual/plataforma/operadores.mdx\n'+cambio,
      ()=>'---\ntitle: "Operadores"\n---\n## Para probar\n');
    const anterior='# Operadores\n## Para probar\n'+cambio.split('\n')[0].slice(1);
    const avisos=[];
    let pedidos=0;
    await contrastar(lista,{
      pedir:async ()=>{ pedidos++; return {ok:true,text:async ()=>anterior}; },
      avisar:aviso=>avisos.push(aviso), pausa:async ()=>{},
    });
    assert.equal(pedidos,1);
    assert.equal(avisos.length,1);
    assert.match(avisos[0],/^::warning::.*parcial.*manual\/plataforma\/operadores/i);
  }
});

test('la comprobación pública avisa las 13 páginas pendientes antes del corte de cuatro minutos', async () => {
  const { contrastar }=await import('./publicado.mjs');
  const lista=Array.from({length:13},(_,i)=>({ruta:'manual/pagina-'+i}));
  const avisos=[];
  let tiempo=0, pedidos=0;
  await contrastar(lista,{
    ahora:()=>tiempo,
    pausa:async ms=>{ tiempo+=ms; },
    pedir:async ()=>{
      if (pedidos++%13%4===0) tiempo+=8000; // Cada lote concurrente agota su espera.
      throw new Error('Sin respuesta');
    },
    avisar:aviso=>avisos.push(aviso),
  });
  assert.ok(pedidos>13);
  assert.ok(tiempo<=180000);
  assert.equal(avisos.length,13);
  for (const p of lista) assert.ok(avisos.some(a=>a.startsWith('::warning::') && a.endsWith('/'+p.ruta)));
});

import { existsSync, readFileSync } from 'node:fs';
import { dirname, join, resolve, sep } from 'node:path';
import { anclas, enlaces } from '../comun/markdown.mjs';
import { planDe, resumenDeTests } from '../verificar.mjs';
import { comandos as dirigidos, seleccionar } from '../reglas/comportamiento.mjs';

// Señales de un ticket y de su diff. Se acumulan, nunca se elige una sola.
const matriz = [
  [/controller|\/api\/|\.api\/|\/contracts\/|http(post|get|put|patch|delete)/i, 'api-http permisos validacion result-y-errores', 'AccessDeclarationTests', 'Comprobar éxito, errores, 401, 403 y 404 ajeno. Revisar compatibilidad con el front.'],
  [/tenant|organization|company|consumer|access|permission|role|platform|identity|auth|IgnoreQueryFilters/i, 'multitenancy permisos datos-personales', 'TenantScopeUsageTests QueryFilterBypassTests', 'Probar dos organizaciones y los accesos personal, empresa y Plataforma.'],
  [/persistence|repository|migration|transaction|unitofwork|dbcontext|savechanges|execute(update|delete)|\.domain\//i, 'persistencia-ef guardado concurrencia auditoria', 'TransactionBoundaryTests NoExternalCallInsideTransactionTests', 'Comprobar rollback, escrituras concurrentes y convivencia con la versión anterior.'],
  [/service|handler|workflow|sendasync|httppost|idempoten/i, 'guardado idempotencia logs', 'OperationLogTests IdempotentActionsTests', 'Probar reintento sin duplicar efectos y revisar los datos registrados.'],
  [/queue|job|worker|background|consumer<|wolverine|outbox/i, 'trabajos-de-fondo concurrencia multitenancy', 'BackgroundExecutionArchitectureTests', 'Probar reentrega y varias copias. Revisar qué pasa tras un fallo parcial.', '0076-mensajeria-y-trabajos-programados'],
  [/cache|redis|caching/i, 'cache concurrencia', 'CacheArchitectureTests', 'Comprobar aislamiento y lectura después del commit en otra copia.'],
  [/attachment|file|upload|download|document|spreadsheet|excel|xlsx|archivo/i, 'archivos cuotas', '', 'Probar límites, permisos, originales y cargas interrumpidas.', '0075-archivos-en-el-nucleo'],
  [/assistant|asistente|mcp|prompt|modelclient/i, 'datos-personales permisos', 'AssistantAiBoundaryTests', 'Usar dobles. Revisar autorización y datos enviados al proveedor.', '0068-acciones-del-asistente'],
  [/list|query|reader|search|page|export|report/i, 'paginado-y-busqueda rendimiento', '', 'Revisar topes, orden estable y cantidad de consultas.'],
  [/forms|whatsapp|modules\//i, 'modulos modulos-habilitados', 'ModuleIsolationTests', 'Comprobar módulo apagado y límites entre núcleo y módulos.'],
  [/money|decimal|currency|amount|importe/i, 'numeros-y-moneda datos-de-referencia', '', 'Probar cultura, redondeo y moneda.'],
  [/date|time|fecha|utc/i, 'fechas-y-zonas', '', 'Probar cambio de zona y fechas civiles.'],
  [/resx|localiz|translation/i, 'textos-y-traducciones', '', 'Verificar paridad es/en.'],
];

export function analizar(rutas, texto = '', textoBack = texto) {
  const lecturas = new Set(['back/AGENTS.md','front/AGENTS.md','back/.agents/skills/ticket/SKILL.md']);
  const controles = new Set(), revisar = new Set();
  const agregar = (repo, fichas) => {
    for (const f of fichas.split(' ')) lecturas.add(repo + '/docs/rules/' + f + '.md');
  };
  const senalesDe = (archivos, contenido) => [...archivos, contenido].join('\n').replaceAll('ArquitecturaBaseMultitenant', '');
  const senales = senalesDe(rutas, texto);
  const fuentesBack = rutas.filter(r => /^back\/src\/.*\.cs$/.test(r));
  const produccion = senalesDe(fuentesBack, textoBack);
  if (rutas.some(r => r.startsWith('back/'))) {
    agregar('back','tests');
    if (fuentesBack.length) {
      agregar('back','capas-y-flujo duplicacion multitenancy rendimiento');
      controles.add('LayerDependencyTests');
      lecturas.add('back/docs/decisions/0060-dos-versiones-conviven.md');
      lecturas.add('back/src/ArquitecturaBaseMultitenant.Application/Services/Roles/RoleService.cs');
    }
    for (const [re,fichas,tests,pregunta,adr] of matriz) {
      if (!re.test(senales)) continue;
      agregar('back', fichas);
      if (tests && fuentesBack.length && re.test(produccion)) for (const clase of tests.split(' ')) controles.add(clase);
      revisar.add(pregunta);
      if (adr) lecturas.add('back/docs/decisions/' + adr + '.md');
    }
    if (/migration/i.test(senales)) lecturas.add('back/docs/guides/migracion.md');
  }
  if (rutas.some(r => r.startsWith('front/'))) {
    agregar('front','tests duplicacion estructura-y-features datos-y-api errores accesos-y-permisos');
    lecturas.add('front/src/areas/business/roles/pages/RoleEditorPage.tsx');
    if (/\.tsx|\.css|component|pantalla/i.test(senales)) {
      agregar('front','pantallas-y-ui responsive accesibilidad textos-y-traducciones');
      revisar.add('Comparar con el lienzo, probar ambos anchos, teclado y estados de error.');
    }
    if (/form|edit|input/i.test(senales)) agregar('front','formularios formatos');
    if (/page|list|search/i.test(senales)) agregar('front','paginado-y-listados');
  }
  for (const [re, area] of [[/forms|formulario/i,'formularios'],[/whatsapp/i,'whatsapp'],[/roles?/i,'roles'],
    [/identity|login|sesión/i,'identidad'],[/assistant|asistente/i,'asistente'],[/platform/i,'plataforma'],
    [/organization|company/i,'organizaciones'],[/report/i,'reportes'],[/mcp/i,'mcp']])
    if (re.test(senales)) lecturas.add('back/docs/features/' + area + '.md');
  return { lecturas:[...lecturas], controles:[...controles], revisar:[...revisar] };
}

export function revisarEnlaces(roots, nombre, texto, seleccion = enlaces(texto)) {
  const errores = [];
  for (const enlace of seleccion) {
    if (/^(?:[a-z]+:|\/)/i.test(enlace.ruta)) continue;
    let destino, ancla;
    try {
      destino = enlace.ruta ? resolve(dirname(nombre),decodeURIComponent(enlace.ruta)) : nombre;
      ancla = decodeURIComponent(enlace.ancla);
    } catch {
      errores.push('Enlace local inválido en '+nombre+':'+enlace.linea);
      continue;
    }
    if (!Object.values(roots).some(r=>destino.startsWith(r+sep))) continue;
    if (!existsSync(destino) || (enlace.ancla && destino.endsWith('.md') &&
        !anclas(readFileSync(destino,'utf8')).has(ancla)))
      errores.push('Enlace local inválido en '+nombre+' · '+enlace.ruta+'#'+enlace.ancla);
  }
  return errores;
}

export function revisarLineas(ruta, agregado) {
  const errores = [];
  if (/^back\/src\/.*\.cs$/.test(ruta)) {
    if (/\b(?:DateTime(?:Offset)?\.(?:UtcNow|Now|Today)|TimeProvider\.System)\b/.test(agregado))
      errores.push('Usar TimeProvider inyectado.');
    if (/\.Domain\//.test(ruta) && /using ArquitecturaBaseMultitenant\.(Application|Infrastructure|Api)\b/.test(agregado))
      errores.push('Dependencia prohibida desde Domain.');
  }
  if (!/^back\/tests\/.*\.cs$/.test(ruta) && /\.(?:cs|tsx?|mjs)$/.test(ruta) && /\b(?:it|test|describe)\.only\s*\(|\[(?:Fact|Theory)\(\s*Skip\s*=/.test(agregado))
    errores.push('Revisar prueba omitida o exclusiva.');
  return errores.map(e => ruta + ' · ' + e);
}

const pruebaNet = /^back\/tests\/([^/]+)\/.*Tests\.cs$/;
const pruebaWeb = /^front\/.*\.(?:test|spec)\.tsx?$/;
export const esPrueba = r => pruebaNet.test(r) || pruebaWeb.test(r) || /\.test\.mjs$/.test(r);

// Jamás se interpreta como comando el texto de Jira ni se invoca un shell.
export function comandos(roots, rutas, cambios, riesgos) {
  for (const r of rutas.filter(esPrueba)) {
    const [repo,...partes] = r.split('/');
    if (!existsSync(join(roots[repo],...partes))) throw new Error('No existe la prueba declarada '+r);
  }
  const pasos = [];
  const agregar = (repo, cmd, tipo) => pasos.push({repo,cmd,tipo});
  const hay = re => cambios.some(r => re.test(r));
  const net = hay(/^back\/.*\.(?:cs|csproj|resx|slnx|props|targets)$/);
  const web = hay(/^front\/(?:src\/|.*\.(?:tsx?|css)$)/);
  const nodos = rutas.filter(r=>r.endsWith('.test.mjs'));
  const clases = rutas.filter(r=>pruebaNet.test(r));
  const webTests = rutas.filter(r=>pruebaWeb.test(r));
  if (hay(/^back\/src\/.*\.cs$/) && !clases.length) throw new Error('Indicá la ruta de la prueba dirigida del back.');
  if (web && !webTests.length) throw new Error('Indicá la ruta de la prueba dirigida del front.');
  for (const repo of ['back','front']) {
    if (!cambios.some(r=>r.startsWith(repo+'/scripts/') || (r.startsWith(repo+'/') && r.endsWith('.test.mjs')))) continue;
    const pruebas = nodos.filter(r => r.startsWith(repo+'/')).map(r=>r.slice(repo.length+1));
    if (hay(new RegExp('^'+repo+'/scripts/.*\\.mjs$')) && !pruebas.length)
      throw new Error('Falta prueba de Node para ' + repo);
    if (pruebas.length) agregar(repo,[process.execPath,'--test','--test-reporter=tap',...pruebas],'node');
  }
  if (net) {
    const porProyecto = new Map();
    function incluir(nombre, clase) {
      if (!porProyecto.has(nombre)) porProyecto.set(nombre,new Set());
      porProyecto.get(nombre).add(clase);
    }
    for (const archivo of clases) {
      const [,proyecto] = archivo.match(pruebaNet);
      const codigo = readFileSync(join(roots.back,archivo.slice(5)),'utf8');
      const espacio = codigo.match(/^\s*namespace\s+([\w.]+)/m)?.[1];
      const clase = codigo.match(/\bclass\s+(\w+Tests)\b/)?.[1];
      if (!clase || !espacio) throw new Error('No se pudo determinar la clase de prueba en ' + archivo);
      incluir(proyecto,espacio + '.' + clase);
    }
    const arq = 'ArquitecturaBaseMultitenant.ArchitectureTests';
    if (hay(/^back\/src\/.*\.cs$/)) for (const clase of riesgos.controles) {
      if (existsSync(join(roots.back,'tests',arq,clase+'.cs'))) incluir(arq,arq+'.'+clase);
    }
    agregar('back',['dotnet',...planDe({build:true,proyectos:[],clases:[],espacios:[]})[0].args]);
    for (const [p,lista] of porProyecto)
      agregar('back',['dotnet','test','--project','tests/'+p+'/'+p+'.csproj','--no-build','--',
        ...[...lista].flatMap(c=>['--filter-class',c])],'net');
    const extra = seleccionar(cambios.filter(r=>r.startsWith('back/')).map(r=>r.slice(5)))
      .filter(p=>!porProyecto.get(p.proyecto)?.has(p.proyecto+'.'+p.metodo.slice(0,p.metodo.lastIndexOf('.'))));
    for (const cmd of dirigidos(extra,['--no-build'])) agregar('back',cmd,'net');
  }
  if (web) {
    const cli = (p,...args) => [process.execPath, 'node_modules/'+p,...args];
    agregar('front',cli('vitest/vitest.mjs','run',...webTests.map(r=>r.slice(6))),'web');
    agregar('front',cli('typescript/bin/tsc','-b'));
    const fuentes = cambios.filter(r=>/^front\/.*\.tsx?$/.test(r)).map(r=>r.slice(6))
      .filter(r=>existsSync(join(roots.front,r)));
    if (fuentes.length) agregar('front',cli('oxlint/bin/oxlint',...fuentes));
  }
  if (hay(/^back\/docs\/contracts\//)) agregar('front',[process.execPath,'scripts/check-contracts.mjs']);
  if (hay(/^back\/docs\/manual\//)) agregar('back',[process.execPath,'--test','--test-reporter=tap','scripts/docs-site/build.test.mjs'],'node');
  if (cambios.every(r=>r.endsWith('.md'))) {
    for (const repo of ['back','front']) {
      const docs = cambios.filter(r=>r.startsWith(repo+'/')).map(r=>r.slice(repo.length+1));
      if (docs.length) agregar(repo,['git','-c','core.whitespace=cr-at-eol','--literal-pathspecs','diff','--check','HEAD','--',...docs]);
    }
  }
  return pasos;
}

export function exigirResultado(paso, r) {
  const salida = (r.stdout ?? '').replace(/\x1b\[[0-9;]*m/g,'');
  const falla = r.codigo !== 0 || r.cortado;
  if (falla) throw new Error('Falló ' + paso.cmd.join(' ') + '\n' + (salida + (r.stderr ?? '')).slice(-1500));
  let ok = true;
  if (paso.tipo === 'net') {
    const x = resumenDeTests(salida);
    ok = x.total > 0 && x.total === x.pasaron && x.fallaron === 0 && x.omitidos === 0;
  }
  if (paso.tipo === 'web') ok = /Tests\s+[1-9]\d* passed/.test(salida) && !/\d+ (skipped|todo|failed)/i.test(salida);
  if (paso.tipo === 'node') ok = /^# pass [1-9]\d*/m.test(salida) && !/^# (skipped|todo|fail) [1-9]/m.test(salida);
  if (!ok) throw new Error('Sin casos válidos o hay casos omitidos en ' + paso.cmd.join(' '));
}

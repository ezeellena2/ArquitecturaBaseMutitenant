import assert from 'node:assert/strict';
import { test } from 'node:test';
import { mkdtemp, mkdir, writeFile, rm, cp, readFile, access } from 'node:fs/promises';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import { git } from '../comun/git.mjs';
import { raizBackPorDefecto } from '../comun/repos.mjs';
import { preparar } from './cola.mjs';
import { incidencia, pr } from './fixtures/corte.mjs';
import { flujo } from './ticket.mjs';
import { analizar, exigirResultado } from './controles.mjs';

const key = 'KAN-90001';
const service = 'back/src/App.Application/Services/Forms/ReadingService.cs';
const prueba = 'back/tests/App.UnitTests/ReadingTests.cs';
const ui = 'front/src/areas/business/roles/RolePage.tsx';
const uiTest = ui.replace('.tsx','.test.tsx');

test('el flujo versionado y las referencias de la matriz siguen instalados en el back', async () => {
  const back = raizBackPorDefecto();
  const leer = p => readFile(join(back,p),'utf8');
  assert.match(await leer('AGENTS.md'), /coordinador\/ticket\.mjs preparar/);
  assert.match(await leer('CLAUDE.md'), /@AGENTS\.md/);
  const guia = await leer('.agents/skills/ticket/SKILL.md');
  for (const accion of ['preparar','iniciar','revisar','verificar','liberar'])
    assert.ok(guia.includes('ticket.mjs '+accion),accion);
  const r = analizar([service], 'Controller Tenant Migration Queue Cache Document Assistant Query Modules/ Roles Money DateTime resx');
  for (const p of r.lecturas.filter(p=>p.startsWith('back/'))) await access(join(back,p.slice(5)));
  for (const clase of r.controles)
    await access(join(back,'tests/ArquitecturaBaseMultitenant.ArchitectureTests',clase+'.cs'));
});

test('no considera éxito un timeout, un resultado parcial o un caso omitido', () => {
  for (const [tipo,stdout] of [['net','total: 2\nfailed: 0\nsucceeded: 1\nskipped: 1'],
    ['node','# pass 1\n# skipped 1'],['web','Tests  1 passed | 1 skipped (2)']])
    assert.throws(()=>exigirResultado({tipo,cmd:['test']},{codigo:0,stdout}), /casos/);
  assert.throws(()=>exigirResultado({cmd:['build']},{codigo:0,cortado:true}),/Falló/);
});

async function entorno(t) {
  const dir = await mkdtemp(join(tmpdir(),'kan-prueba-'));
  t.after(() => rm(dir,{recursive:true,force:true}));
  const roots = {back:join(dir,'back'),front:join(dir,'front')};
  async function poner(ruta,valor) {
    await mkdir(join(dir,ruta,'..'), {recursive:true});
    await writeFile(join(dir,ruta),valor);
  }
  await poner(service,'class ReadingService {}\n');
  await poner(prueba,'namespace App.UnitTests;\npublic class ReadingTests {}\n');
  await poner('back/tests/App.UnitTests/App.UnitTests.csproj','<Project/>');
  await poner('back/docs/plans/plan.md','Resolver KAN-90001 dentro de E1.');
  await poner(ui,'export const a = 2;\n');
  await poner('back/.gitignore','.local/\n.claude/\n');
  await cp(join(raizBackPorDefecto(),'.agents/skills/ticket'),join(roots.back,'.agents/skills/ticket'),{recursive:true});
  for (const cwd of Object.values(roots)) {
    await git(cwd,['init','-q']);
    await git(cwd,['add','.']);
    await git(cwd,['-c','user.email=test@example.invalid','-c','user.name=Prueba','-c','commit.gpgsign=false','commit','-qm','Inicial']);
  }
  const corte = (d = preparar([incidencia(90001,'10000',['ReadingService.cs'])],[])) =>
    poner('back/.local/arneses/coordinador/entrada.json',JSON.stringify(d));
  await corte();
  const ejecutar = (args, runner) => flujo(roots,args,runner);
  return {ejecutar, poner, corte, roots};
}

test('prepara sin tomar, reserva de a uno y protege cambios de otra sesión', async t => {
  const {ejecutar, poner} = await entorno(t);
  await poner('front/src/otro.ts','previo');
  const ficha = await ejecutar(['preparar',key]);
  assert.match(ficha, /ReadingService.cs/);
  assert.match(ficha, /docs\/plans\/plan.md/);
  await assert.rejects(ejecutar(['iniciar',key,'back/../x']),/ruta/i);
  await assert.rejects(ejecutar(['iniciar',key,'front/src/otro.ts']),/cambio/i);
  await ejecutar(['iniciar',key,service,prueba]);
  await assert.rejects(ejecutar(['iniciar',key,service]),/reserv/i);
  await assert.rejects(ejecutar(['liberar','KAN-90002']),/reserv/i);
  await assert.rejects(ejecutar(['verificar',key]),/sin cambios/i);
  await poner(service,'class A { DateTime X = DateTime.Now; }');
  await assert.rejects(ejecutar(['revisar',key]),/TimeProvider/);
  await poner(service,'class ReadingService { int x; }');
  await poner('back/src/olvido.cs','class B {}');
  await assert.rejects(ejecutar(['revisar',key]),/olvido.cs/);
  await ejecutar(['liberar',key]);
});

test('un PR, un bloqueo, una copia vieja o una guía divergente impiden iniciar', async t => {
  const {ejecutar, corte, poner} = await entorno(t);
  const issue = incidencia(90001);
  await corte(preparar([issue],[pr(key)]));
  await assert.rejects(ejecutar(['iniciar',key,service]),/PR/);
  issue.fields.issuelinks = [{type:{name:'Blocks'}, inwardIssue:{key:'KAN-2'}}];
  await corte(preparar([issue],[]));
  await assert.rejects(ejecutar(['iniciar',key,service]),/KAN-2/);
  await corte({...preparar([issue],[]),fecha:'2020-01-01'});
  await assert.rejects(ejecutar(['preparar',key]),/actualiz/i);
  await corte();
  await poner('back/.claude/skills/ticket/SKILL.md','viejo');
  await assert.rejects(ejecutar(['iniciar',key,service]),/sincroniz/i);
});

test('verifica los dos repos, exige pruebas y corta si una falla o no ejecuta casos', async t => {
  const {ejecutar, poner} = await entorno(t);
  await ejecutar(['iniciar',key,service,prueba,ui,uiTest]);
  await poner(service,'class ReadingService { int x; }');
  await poner(ui,'export const a = 3;');
  await assert.rejects(ejecutar(['verificar',key], async()=>({codigo:0,stdout:''})),/prueba/i);
  await poner(uiTest,'test("a",()=>{});');
  await assert.rejects(ejecutar(['verificar',key], async()=>({codigo:0,stdout:''})),/casos/i);
  await assert.rejects(ejecutar(['verificar',key], async()=>({codigo:1,stdout:'fallo'})),/fall/i);
  const corridas = [];
  const salida = await ejecutar(['verificar',key],async (cmd) => {
    corridas.push(cmd.join(' '));
    return {codigo:0, stdout:'total: 2\nfailed: 0\nsucceeded: 2\nskipped: 0\nTests  2 passed (2)'};
  });
  assert.match(salida,/verificados/i);
  assert.match(corridas.join(' '),/App.UnitTests.ReadingTests/);
  for (const s of ['dotnet build','tsc','oxlint','vitest']) assert.ok(corridas.some(c=>c.includes(s)));
});

test('elige fichas y controles por capa, tema y contenido del cambio', () => {
  const r = analizar(['back/src/X.Api/Controllers/Forms/OrdersController.cs',ui],
    'ExecuteInTransactionAsync Redis IQueuedMessageConsumer ITenantScope');
  for (const tema of ['guardado','cache','trabajos-de-fondo','multitenancy','api-http','pantallas-y-ui'])
    assert.ok(r.lecturas.some(p=>p.endsWith('/'+tema+'.md')),tema);
  assert.ok(r.controles.includes('AccessDeclarationTests'));
  assert.ok(r.lecturas.some(p=>p.endsWith('formularios.md')));
  assert.ok(r.lecturas.some(p=>p.includes('0060-')));
});

test('una comprobación dirigida de Node funciona sin Jira ni proveedor', async t => {
  const {ejecutar, poner} = await entorno(t);
  const rutas = ['back/scripts/demo.mjs','back/scripts/demo.test.mjs'];
  await ejecutar(['iniciar',key,...rutas]);
  await poner(rutas[0],'export const dato = 1;');
  await poner(rutas[1],"import {test} from 'node:test'; import {dato} from './demo.mjs'; test('valor',()=>{if (dato!==1) throw Error()});");
  assert.match(await ejecutar(['verificar',key]),/verificados/i);
});

test('permite ampliar antes de editar y evita colisiones que faltan en la descripción', async t => {
  const {ejecutar,poner,corte} = await entorno(t);
  const issue = incidencia(90001);
  await corte(preparar([issue,incidencia(90002,'3',['RolePage.tsx'])],[]));
  await assert.rejects(ejecutar(['iniciar',key,ui]), /KAN-90002/);
  await ejecutar(['iniciar',key,service]);
  await assert.rejects(ejecutar(['ampliar',key,ui]), /KAN-90002/);
  await poner(service,'class ReadingService { public void Run(){} }');
  await ejecutar(['ampliar',key,prueba]);
  assert.match(await ejecutar(['revisar',key]), /Solo revisión estática/);
  await poner(uiTest,'test("tarde",()=>{});');
  await assert.rejects(ejecutar(['ampliar',key,uiTest]),/cambio/i);
});

test('la sincronización repara ambas guías y vuelve a detectar desvíos', async t => {
  const {ejecutar, poner} = await entorno(t);
  await poner('back/.claude/skills/ticket/SKILL.md','viejo');
  await ejecutar(['sincronizar']);
  await ejecutar(['preparar',key]);
  await poner('back/.claude/skills/ticket/estandar.md','otra versión');
  await assert.rejects(ejecutar(['preparar',key]),/sincroniz/i);
});

test('no declara verificado un archivo que cambia durante una prueba', async t => {
  const {ejecutar, poner} = await entorno(t);
  const rutas = ['back/scripts/demo.mjs','back/scripts/demo.test.mjs'];
  await ejecutar(['iniciar',key,...rutas]);
  await poner(rutas[0],'export const dato = 1;');
  await poner(rutas[1],"test('demo',()=>{});");
  await assert.rejects(ejecutar(['verificar',key],async () => {
    await poner(rutas[0],'export const dato = 2;');
    return {codigo:0,stdout:'# pass 1'};
  }),/Cambió el código/);
});

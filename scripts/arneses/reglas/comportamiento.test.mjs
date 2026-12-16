import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync, mkdirSync, writeFileSync, existsSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import { catalogo, seleccionar, comandos } from './comportamiento.mjs';

test('con cambios de otra sesión se prueba el índice y se retira solo la copia', async t => {
  const { conIndice } = await import('./indice.mjs');
  const raiz = mkdtempSync(join(tmpdir(),'pruebas-indice-'));
  t.after(()=>rmSync(raiz,{recursive:true,force:true}));
  const git = (...args) => execFileSync('git',args,{cwd:raiz});
  git('init','-q');
  mkdirSync(join(raiz,'src'));
  const archivo = join(raiz,'src','A.cs');
  writeFileSync(archivo,'preparado');
  git('add','src');
  await conIndice(raiz,dir=>assert.equal(dir,raiz));
  writeFileSync(archivo,'sin preparar');
  writeFileSync(join(raiz,'src','Otro.cs'),'ajeno');
  let copia;
  await assert.rejects(conIndice(raiz,dir=>{
    copia = dir;
    assert.equal(readFileSync(join(dir,'src','A.cs'),'utf8'),'preparado');
    assert.equal(existsSync(join(dir,'src','Otro.cs')),false);
    throw new Error('prueba fallida');
  }),/prueba fallida/);
  assert.equal(existsSync(copia),false);
  assert.equal(readFileSync(archivo,'utf8'),'sin preparar');
});

test('el formato recibe solo C# preparado y su configuración del índice', async t => {
  const { conFuentesPreparadas } = await import('./indice.mjs');
  const raiz = mkdtempSync(join(tmpdir(),'formato-'));
  t.after(()=>rmSync(raiz,{recursive:true,force:true}));
  const git = (...args) => execFileSync('git',args,{cwd:raiz});
  git('init','-q');
  mkdirSync(join(raiz,'src'));
  writeFileSync(join(raiz,'Otro.cs'),'ajeno');
  git('add','Otro.cs');
  git('-c','user.name=Test','-c','user.email=test@example.invalid','-c','commit.gpgsign=false','commit','-qm','base');
  await conFuentesPreparadas(raiz,()=>assert.fail('sin cambios'));
  const ruta = 'src/Año en curso.cs';
  for (const nombre of [ruta,'.editorconfig','src/.editorconfig']) {
    writeFileSync(join(raiz,nombre),'índice');
    git('add',nombre);
    writeFileSync(join(raiz,nombre),'disco');
  }
  let copia;
  await assert.rejects(conFuentesPreparadas(raiz,dir=>{
    copia = dir;
    for (const nombre of [ruta,'.editorconfig','src/.editorconfig'])
      assert.equal(readFileSync(join(dir,nombre),'utf8'),'índice');
    assert.equal(existsSync(join(dir,'Otro.cs')),false);
    throw new Error('mal formato');
  }),/mal formato/);
  assert.equal(existsSync(copia),false);
  assert.equal(readFileSync(join(raiz,ruta),'utf8'),'disco');
});

const fuente = ruta => 'src/ArquitecturaBaseMultitenant.' + ruta + '.cs';

test('cambios de réplicas, transporte y MCP solo convocan sus pruebas directas',()=>{
  const casos = (...rutas) => seleccionar(rutas.map(fuente)).map(p=>p.caso);
  assert.deepEqual(casos('Infrastructure/Caching/RedisRateLimitCounter'),[24,24]);
  assert.deepEqual(casos('Infrastructure/Caching/RedisExclusiveSlots'),[25]);
  assert.deepEqual(casos('Application/Modules/Assistant/Services/AssistantAccessPolicy',
    'Application/Modules/Assistant/Services/AssistantNoticePolicy'),[26]);
  for (const ruta of ['Application/Modules/Assistant/Services/AssistantSessionPolicy',
    'Application/Interfaces/Persistence/IActiveSessionReader','Infrastructure/Persistence/Readers/UserTenantAccessReader'])
    assert.deepEqual(casos(ruta),[26]);
  assert.deepEqual(casos('Api/Modules/Integrations/Mcp/McpCapabilityCatalog'),[27,27]);
  assert.deepEqual(casos('Infrastructure/Queues/DispatchReceiver'),[28]);
  assert.deepEqual(casos('Infrastructure/Queues/OrganizationTurnConsumer','Infrastructure/Queues/OrganizationTurnQueue'),[29,29]);
  assert.deepEqual(casos('Infrastructure/Queues/OrganizationTurnMetrics','Infrastructure/Queues/OtherDispatchReceiver'),[]);
});

test('la invalidación y la lectura de permisos eligen su propia prueba de caché', () => {
  const metodos = ruta => seleccionar([fuente(ruta)]).map(p=>p.metodo);
  assert.deepEqual(metodos('Infrastructure/Caching/CacheTagInvalidator'),
    ['Persistence.DistributedCacheTests.Warm_common_entries_need_no_SQL_and_a_commit_evicts_the_other_replica']);
  assert.deepEqual(metodos('Application/Services/Roles/PermissionService'),
    ['Persistence.DistributedCacheTests.Worker_permissions_read_generations_once_per_decision_and_refresh_the_next_one']);
});

test('sin fuente vinculada no arranca ningún proyecto, ni con una migración o un test', () => {
  assert.deepEqual(comandos(seleccionar(['docs/rules/cache.md', 'tests/EmailTests.cs',
    fuente('Infrastructure/Persistence/Migrations/Email'), fuente('Domain/Other/Email'),
    fuente('Application/Services/Roles/RoleServiceRead') ])), []);
});

test('se agrupa por proyecto, con métodos exactos, sin repetir los de dos piezas de la misma operación', () => {
  const plan = seleccionar([fuente('Infrastructure/Idempotency/IdempotencyStore'),
    fuente('Api/Idempotency/IdempotencyFilter'), fuente('Domain/ValueObjects/Email')]);
  const pasos = comandos(plan);
  assert.equal(pasos.length, 2);
  assert.deepEqual([...new Set(plan.map(p => p.caso))].sort(), [12, 13, 15, 16]);
  for (const paso of pasos) {
    const metodos = paso.filter(arg => arg.includes('Tests.') && !arg.includes('/'));
    assert.ok(metodos.length > 0);
    assert.equal(metodos.length, new Set(metodos).size);
    assert.ok(metodos.every(m => !m.includes('*')));
    assert.equal(paso.filter(arg => arg === '--filter-method').length, metodos.length);
  }
});

test('el catálogo apunta a fuentes y pruebas concretas del back y deja 7 y 14 en el front', () => {
  assert.deepEqual([...new Set(catalogo.map(p=>p.caso))].sort((a,b)=>a-b),
    [1,2,3,4,5,6,8,9,10,11,12,13,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29]);
  for (const {fuentes, proyecto, metodo, parte} of catalogo) {
    for (const ruta of fuentes) {
      assert.ok(readFileSync(ruta).length, ruta);
      assert.ok(seleccionar([ruta]).some(p => p.metodo === metodo));
    }
    const segmentos = metodo.split('.');
    const nombre = segmentos.pop();
    const archivo = 'tests/'+proyecto+'/'+(parte ?? segmentos.join('/')+'.cs');
    const texto = readFileSync(archivo,'utf8');
    assert.ok(texto.includes('namespace '+proyecto+'.'+segmentos.slice(0,-1).join('.')+';'), archivo);
    assert.ok(texto.includes(' '+nombre+'('), nombre);
  }
});

import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { avisos, postgres, referencias, revisarImagen } from './imagenes.mjs';

const leer = ruta => readFileSync(ruta,'utf8');
const host = 'src/ArquitecturaBaseMultitenant.AppHost/';
const soporte = 'tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Support/';

test('el AppHost fija el parche común antes de elegir el volumen y el laboratorio lo hereda', () => {
  assert.match(postgres,/^18\.\d+$/);
  assert.ok(Number(postgres.split('.')[1])>=7,'CVE-2026-120154');
  const codigo = leer(host+'AppHost.cs');
  assert.deepEqual(revisarImagen(host+'AppHost.cs',codigo),[]);
  assert.doesNotMatch(leer(host+'LocalResources.cs'), /postgres\.WithImageTag\(/);
});

test('pruebas, automatizaciones y guía usan el mismo PostgreSQL que el AppHost', () => {
  const filas = execFileSync('git',['grep','-n','-E','postgres:[[:alnum:]]','--',
    'src/*.cs','tests/*.cs','scripts/*.sh','scripts/*.ps1','.github/workflows/*.yml','docs/despliegue/base-de-datos.md'],
    {encoding:'utf8'}).trim().split(/\r?\n/);
  for (const ruta of [soporte+'SharedPostgres.cs',soporte+'ApiFactory.cs','docs/despliegue/base-de-datos.md'])
    assert.ok(filas.some(f=>f.startsWith(ruta+':')),ruta);
  const distintas = filas.filter(f=>[...f.matchAll(/postgres:([\w.-]+)/g)].some(m=>m[1]!==postgres));
  assert.deepEqual(distintas,[]);
  assert.ok(leer(soporte+'TemplateImage.cs').includes(soporte+'SharedPostgres.cs'));
});

test('el índice rechaza un parche anterior, el valor implícito y una segunda etiqueta en el laboratorio', ()=>{
  const app = host+'AppHost.cs', codigo = leer(app);
  assert.deepEqual(revisarImagen(app,codigo),[]);
  assert.equal(revisarImagen(app,codigo.replace(postgres,'18.3')).length,1);
  assert.equal(revisarImagen(app,codigo.replace('.WithImageTag("'+postgres+'")','')).length,1);
  assert.equal(revisarImagen(app,'b.AddPostgres("pg").WithDataVolume().WithImageTag("'+postgres+'");').length,1);
  assert.equal(revisarImagen(host+'LocalResources.cs','postgres.WithImageTag("18.3");').length,1);
  assert.equal(revisarImagen(soporte+'Nueva.cs','new PostgreSqlBuilder("postgres:18.3");').length,1);
  assert.deepEqual(revisarImagen('docs/plans/ejemplo/plan.md','antes postgres:18.3'),[]);
});

for (const [caso,agregado] of [
  ['en cadena','\n    .WithImageTag("18.3")'],
  ['en otra instrucción',';\npostgres.WithImageTag("18.3")'],
]) test('AppHost rechaza sobrescribir PostgreSQL '+caso,()=>{
  const app = host+'AppHost.cs';
  const codigo = leer(app).replace('.WithImageTag("'+postgres+'")','$&'+agregado);
  assert.equal(revisarImagen(app,codigo).length,1);
});

test('AppHost contrasta la etiqueta de Redis con las pruebas y advierte si es implícita',async ()=>{
  const consultar = async url=>url.includes('hub.docker.com') ? '{"results":[]}' :
    url.includes('postgresql.org') ? '<td>18.7</td>' : url.includes('redis/redis') ?
      'Redis 8.6.10 Released Tue\nUpdate urgency: SECURITY' : '[{"vulnerabilities":[{"patched_versions":"4.4.2"}]}]';
  const comprobar = (tag,prueba='8.6.10')=>avisos(consultar,referencias(
    'new RedisBuilder("redis:'+prueba+'"); builder.AddRabbitMQ("broker").WithImageTag("4.4.2");',
    'var cache = builder.AddRedis("cache")'+tag+';'));
  assert.match((await comprobar('\n.WithImageTag("8.6.9")')).join(' '),/redis:8\.6\.9.*8\.6\.10/i);
  assert.match((await comprobar('.WithImageTag("8.6.11")')).join(' '),/AppHost.*8\.6\.11.*pruebas.*8\.6\.10/);
  assert.deepEqual(await comprobar('.WithImageTag("8.6.10")'),[]);
  assert.match((await comprobar('')).join(' '),/redis.*AppHost.*verificar/i);
  assert.match((await comprobar('','8.6.9')).join(' '),/redis:8\.6\.9.*8\.6\.10/i);
});

test('los avisos comparan parches numéricos por serie, incluso ante una fuente caída',async ()=>{
  const datos = [
    '<td>18.10, 17.14</td><td>18.7, 17.12</td>',
    'Redis 8.6.11    Released Wed\nUpdate urgency: LOW\nRedis 8.6.10    Released Tue\nUpdate urgency: SECURITY',
    JSON.stringify([{vulnerabilities:[{patched_versions:'4.4.2'},{patched_versions:'4.3.9'}]}]),
  ];
  const catalogo = {results:[
    {name:'8.6',digest:'r'}, {name:'8.6.9',digest:'r'},
    {name:'4.4',digest:'b'}, {name:'4.4.2',digest:'b'},
    {name:'4.4-management',digest:'m'}, {name:'4.4.1-management',digest:'m'},
  ]};
  const consultar = async url=>url.includes('hub.docker.com') ? JSON.stringify(catalogo) :
    datos[url.includes('postgresql.org')?0:url.includes('redis/redis')?1:2];
  const versiones = {postgres:['18.7'],redis:['8.6'],rabbitmq:['4.4','4.4-management']};
  const alertas = await avisos(consultar,versiones);
  assert.equal(alertas.length,3);
  assert.match(alertas.join(' '),/18\.10/);
  assert.match(alertas.join(' '),/8\.6\.10/);
  assert.match(alertas.join(' '),/4\.4-management.*4\.4\.2/);
  assert.deepEqual(await avisos(consultar,{postgres:['18.10'],redis:['8.6.10'],rabbitmq:['4.4']}),[]);
  assert.equal((await avisos(async ()=>{ throw new Error('sin red'); },versiones)).length,3);
  assert.equal((await avisos(async u=>u.includes('hub.docker.com')?'{"results":[]}':consultar(u),versiones)).length,4);
  assert.equal((await avisos(async ()=>'',versiones)).length,3);
});

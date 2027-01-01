import assert from 'node:assert/strict';
import { test } from 'node:test';
import { porSpec } from '../coordinador/programa.mjs';
import { contrastar, detectar } from './detectores/programa.mjs';
import { leerEtapas } from './etapas.mjs';
import { revisarCatalogos } from './catalogos.mjs';

test('SEG-01 · descubre las cuatro partes y denuncia la omitida aunque también se quite su enlace',async()=>{
  const dir = 'docs/plans/auditoria/seguridad/';
  const archivos = ['spec.md','spec-parte-casos.md','spec-parte-preguntas.md','spec-parte-canales.md'];
  const datos = Object.fromEntries(archivos.map(a=>[dir+a,'# Contrato']));
  const plan = dir+'plan.md';
  datos[plan]='**Spec:** '+archivos.map(a=>'[parte]('+a+')').join(' ');
  const ctx = ()=>({archivos:{archivos:Object.keys(datos),existe:r=>Object.hasOwn(datos,r)},
    etapasCerradas:[],leer:async ruta=>datos[ruta],crear:h=>h});
  assert.deepEqual((await leerEtapas(ctx())).map(e=>e.id),['SEG','SEG','SEG','SEG']);
  const revisar = ()=>contrastar(ctx(),[porSpec(dir+'spec.md')]);
  assert.deepEqual(await revisar(),[]);
  const ruta = dir+archivos.at(-1);
  delete datos[ruta];
  assert.ok((await revisar()).some(h=>h.real.includes(archivos.at(-1))));
  datos[plan]=datos[plan].split(' ').slice(0,-1).join(' ');
  assert.ok((await revisar()).some(h=>h.real.includes(ruta)));
});

const raiz = 'docs/plans/traspasos/22/';
const parte = raiz + 'spec-parte-catalogos.md';
const estudio = 'docs/design/estudio/V4A-Formularios/';
const pruebas = 'tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormCatalogsMigrationTests.';
const api = 'src/ArquitecturaBaseMultitenant.Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs';
const borrado = '\n[HttpDelete("{id:guid}/deletion")]';
const origenes = ['draft','suggestion','version','rule','source','person','value','row','import'];

function ejemplo() {
  const back = {
    [raiz+'spec.md']: '### Catálogos\nA16 · 320 · [contrato](spec-parte-catalogos.md)',
    [parte]: '**320 · K2.**',
    [api]: '[Route("api/organization/forms/catalogs")]\n[HttpGet("{id:guid}/deletion")]\n[HasPermission(Permissions.Forms.CatalogsManage)]'+borrado,
    [pruebas+'Capture.cs']: `
      private static readonly string[] LegacyOrigins = ${JSON.stringify(origenes)};
      foreach (var origin in LegacyOrigins) { cases.Add(origin, false); cases.Add(origin, true); }
      [Theory]
      [MemberData(nameof(LegacyWriters))]
      public async Task Catalog_capture_serializes_a_legacy_writer_and_a_physical_delete(string origin, bool deleteFirst) {
        var write = LegacyWrite(origin);
      }
      private static string LegacyWrite(string origin) => origin switch {
        ${origenes.map(o=>'"'+o+'" => SQL,').join('\n')}
      };`,
    [pruebas+'Recovery.cs']: `[Fact]
      public async Task Backfill_recovers_each_writer_only_for_its_organization_without_certifying_missing_history() {
        var catalogs = LegacyOrigins.ToDictionary();
        LegacyWrite(origin);
      }`,
  };
  const boards = {'V4A-Eliminar.dc.html':{},'M-V4A-Eliminar.dc.html':{}};
  const control = {spec:'Formularios · A16',control:'Decisión 320',revisiones:{'V4A-Eliminar':'a','M-V4A-Eliminar':'b'}};
  const front = {
    [estudio+'canvas.json']:JSON.stringify({boards,controles:{'V4A-Eliminar':control}}),
    [estudio+'V4A-Eliminar.dc.html']:'<title>A16 · Escritorio</title>',
    [estudio+'M-V4A-Eliminar.dc.html']:'<title>A16 · Celular</title>',
  };
  return {back,front};
}

async function revisar({back,front}, estado) {
  const ctx = {
    archivos:{archivos:Object.keys(back),existe:r=>Object.hasOwn(back,r)},
    hermano:{existe:r=>Object.hasOwn(front,r)},
    leer:async r=>back[r],
    crear:h=>h,
  };
  const leer = async r=>front[r];
  const hallazgos = estado ? await revisarCatalogos(ctx,leer,{id:'320',estado}) : await detectar(ctx,leer);
  return hallazgos.filter(h=>h.clave.startsWith('320:')).map(h=>h.clave);
}

test('el contrato 320 tiene dueño propio sin reasignar la spec principal ni las otras partes de T22', async () => {
  assert.equal(porSpec(raiz+'spec.md').id,'T22');
  assert.equal(porSpec(raiz+'spec-parte-otra.md').id,'T22');
  assert.equal(porSpec(parte.replaceAll('/', '\\')).id,'320');
  assert.deepEqual(await revisar(ejemplo()),[]);
});

test('perder cualquiera de los nueve orígenes o un orden de carrera deja un hallazgo', async () => {
  for (const origin of origenes) {
    const datos = ejemplo();
    const ruta = pruebas+'Capture.cs';
    datos.back[ruta] = datos.back[ruta].replace('"'+origin+'"','');
    assert.deepEqual(await revisar(datos),['320:'+origin]);
    const sinEscritor = ejemplo();
    sinEscritor.back[ruta] = sinEscritor.back[ruta].replace('"'+origin+'" => SQL,','');
    assert.deepEqual(await revisar(sinEscritor),['320:'+origin]);
  }
  const datos = ejemplo();
  datos.back[pruebas+'Capture.cs'] = datos.back[pruebas+'Capture.cs'].replace('cases.Add(origin, true);','');
  assert.deepEqual(await revisar(datos),['320:carrera']);
});

test('el descarte de propuestas no alcanza para acreditar el borrado definitivo', async () => {
  const datos = ejemplo();
  datos.back[api] = datos.back[api].replace(borrado,'') + '\n[HttpDelete("{id:guid}")]';
  assert.deepEqual(await revisar(datos,'pendiente'),[]);
  assert.deepEqual(await revisar(datos,'verificada'),['320:borrado']);
  datos.back[api] += borrado;
  assert.deepEqual(await revisar(datos,'código listo'),[]);
});

test('el contrato, el GET protegido, la reconstrucción y ambos tamaños A16 son necesarios', async () => {
  for (const [repo,ruta,...claves] of [
    ['back',parte,'contrato'],['back',api,'ruta','borrado'],['back',pruebas+'Recovery.cs','historial'],
    ['front',estudio+'V4A-Eliminar.dc.html','V4A-Eliminar'],
    ['front',estudio+'M-V4A-Eliminar.dc.html','M-V4A-Eliminar'],
  ]) {
    const datos = ejemplo();
    delete datos[repo][ruta];
    assert.deepEqual(await revisar(datos),claves.map(clave=>'320:'+clave));
  }
  const datos = ejemplo();
  datos.front[estudio+'canvas.json'] = datos.front[estudio+'canvas.json'].replace('A16','A15');
  assert.deepEqual(await revisar(datos),['320:A16']);
  const sinPermiso = ejemplo();
  sinPermiso.back[api] = sinPermiso.back[api].replace('CatalogsManage','CatalogsRead');
  assert.deepEqual(await revisar(sinPermiso),['320:ruta']);
});

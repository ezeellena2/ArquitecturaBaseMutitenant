import assert from 'node:assert/strict';
import { test } from 'node:test';
import { revisarArchivo } from './cambio.mjs';

const controlador = 'src/App.Api/Modules/Forms/Controllers/ItemsController.cs';
const contrato = 'src/App.Api/Contracts/Items/UpdateItemHttpRequest.cs';
const entidad = 'src/App.Domain/Items/Item.cs';
const servicio = 'src/App.Application/Services/Items/ItemService.cs';
const lector = 'src/App.Infrastructure/Persistence/Readers/ItemReader.cs';
const revisar = (texto, archivo = controlador, diff = '') =>
  revisarArchivo(archivo, texto, diff).map(h => [h.tipo,h.aviso,h.linea]);

test('concurrencia distingue el contador de una entidad versionada de una versión técnica o la del perfil', () => {
  for (const cambio of ['Version++;', '++Version;', 'Version += 1;', 'Version = Version + 1;'])
    assert.deepEqual(revisar('class Item : Entity, IVersioned {\n void Edit() { '+cambio+' }\n}',entidad),
      [['concurrencia',false,2]], cambio);
  assert.deepEqual(revisar('void Save() => ProfileVersion++;',entidad), []);
  assert.deepEqual(revisar('const int Version = 3; // Version++;',entidad), []);
  assert.deepEqual(revisar('item.Version++;',servicio), [['concurrencia',true,1]]);
  assert.deepEqual(revisar('class A { void Edit(IVersioned item) { other.Version++; } }',entidad),
    [['concurrencia',true,1]]);
  assert.deepEqual(revisar('class Item : IVersioned { void Edit() { other.Version++; this.Version++; } }\nclass Other { void Edit() { Version++; } }',entidad),
    [['concurrencia',true,1],['concurrencia',false,1],['concurrencia',true,2]]);
  assert.deepEqual(revisar('catch (DbUpdateConcurrencyException e) { Retry(); }',servicio), [['concurrencia',true,1]]);
  assert.deepEqual(revisar('catch (DbUpdateConcurrencyException) { throw; }',lector), []);
  assert.deepEqual(revisar('record SaveHttpRequest(uint? Version);',contrato), []);
  assert.deepEqual(revisar('record SaveHttpRequest(string Name);',contrato,
    '@@ -1 +1 @@\n-record SaveHttpRequest(uint? Version, string Name);\n+record SaveHttpRequest(string Name);'),
    [['concurrencia',true,1]]);
  assert.deepEqual(revisar('record SaveHttpRequest(uint Version);',contrato,
    '@@ -1 +1 @@\n-record SaveHttpRequest(uint? Version);\n+record SaveHttpRequest(uint Version);'), []);
  assert.deepEqual(revisar('record OtherHttpRequest();',contrato,
    '@@ -2 +1,0 @@\n-public sealed record OldHttpRequest(uint Version);'), []);
});

const crear = '[HttpPost]\n[ProducesResponseType<Item>(StatusCodes.Status201Created)]\npublic IActionResult Create() => result.ToCreatedResult(this);';
const buscar = '[HttpPost("buscar")]\npublic IActionResult Search() => result.ToActionResult(this);';
const durable = '[HttpPost]\n[Idempotent(Mode = IdempotencyMode.DurableReference)]\npublic IActionResult Send() => result.ToActionResult(this);';

test('idempotencia vincula verbo, marcador y resultado a la misma acción', () => {
  for (const caso of [crear, '[HttpPost, ProducesResponseType(202)] public IActionResult Send() => Ok();',
    '[HttpPost]\npublic IActionResult Send() { return result.ToAcceptedResult(this); }',
    '[HttpPost]\npublic IActionResult Create() => result.ToCreatedResult(this);']) {
    const h = revisar(caso);
    assert.equal(h.length,1,caso);
    assert.deepEqual(h[0].slice(0,2),['idempotencia',false]);
  }
  assert.deepEqual(revisar(buscar), []);
  assert.deepEqual(revisar('[HttpPost]\npublic IActionResult Resend() => service.ResendAsync().ToActionResult(this);'),
    [['idempotencia',true,2]]);
  assert.deepEqual(revisar('[HttpPost]\npublic IActionResult Add() => Save(new Item { Name = name }).ToCreatedResult(this);'),
    [['idempotencia',false,2]]);
  assert.deepEqual(revisar('[HttpPost]\npublic IActionResult Add() => StatusCode(201, item);'), [['idempotencia',false,2]]);
  assert.deepEqual(revisar('[Idempotent]\n'+crear+'\n'+buscar), []);
  assert.deepEqual(revisar(buscar+'\n[HttpGet]\npublic IActionResult Get() => result.ToCreatedResult(this);'), []);
  assert.equal(revisar('[Idempotent]\n'+buscar+'\n'+crear).length,1);
  assert.deepEqual(revisar('// [HttpPost]\nvar example = "[HttpPost]";'), []);
});

test('un modo durable necesita verificador y admite el adaptador por defecto', () => {
  for (const modo of ['DurableStream','DurableReference']) {
    const texto = durable.replace('DurableReference',modo);
    assert.deepEqual(revisar(texto), [['idempotencia',false,2]]);
    assert.deepEqual(revisar('[IdempotencyDurable]\n'+texto), []);
    assert.deepEqual(revisar('[IdempotencyDurable(typeof(Adapter))]\n'+texto), []);
    assert.equal(revisar('[IdempotencyDurable(typeof(IIdempotentRequestVerifier))]\n'+texto)[0][1],false);
  }
  assert.deepEqual(revisar(durable.replace('DurableReference','BufferedJson')), []);
  assert.deepEqual(revisar('[ProducesResponseType(501)]\n'+durable), [['idempotencia',true,3]]);
});

test('solo una señal modificada o una protección retirada activa el control de la acción', () => {
  const inicial = crear.replace('[HttpPost]', '[HttpPost]\n[HasPermission(Permissions.Items.Write)]');
  assert.deepEqual(revisar(inicial,controlador,'@@ -2 +2 @@\n-[HasPermission(Old)]\n+[HasPermission(Permissions.Items.Write)]'), []);
  assert.deepEqual(revisar(inicial,controlador,'@@ -3 +3 @@\n-[ProducesResponseType(200)]\n+[ProducesResponseType(201)]'),
    [['idempotencia',false,3]]);
  assert.deepEqual(revisar(crear,controlador,'@@ -2 +1,0 @@\n-[Idempotent]'), [['idempotencia',false,2]]);
  assert.deepEqual(revisar(crear,controlador.replace('.cs','.Write.cs'),'@@ -2 +1,0 @@\n-[Idempotent]'),
    [['idempotencia',false,2]]);
  assert.deepEqual(revisar(durable,controlador,'@@ -3 +2,0 @@\n-[IdempotencyDurable]'), [['idempotencia',false,3]]);
  assert.deepEqual(revisar(buscar,controlador,'@@ -2 +1,0 @@\n-[Idempotent]'), [['idempotencia',true,2]]);
  assert.deepEqual(revisar('class A {}',controlador,'@@ -1,3 +0,0 @@\n-[HttpPost]\n-[Idempotent]\n-public void Send() {}'), []);
  assert.deepEqual(revisar(buscar+'\n// posterior',controlador,'@@ -3 +3 @@\n-// [Idempotent]\n+// posterior'), []);
});

test('rendimiento identifica esperas sin confundir propiedades de negocio ni callbacks técnicos', () => {
  for (const llamada of ['LoadAsync(ct).GetAwaiter().GetResult()', 'Task.WaitAll(a, b)', 'Task.WaitAny(tasks)', 'LoadAsync().Result', 'LoadAsync().Wait()'])
    assert.deepEqual(revisar(llamada,servicio), [['rendimiento',false,1]],llamada);
  for (const ejemplo of ['context.Result = Ok();','row.Wait(nowUtc);','var value = snapshot.Result;', 'await Task.WhenAll(tasks);',
    'var muestra = "Task.WaitAny(tasks)";', '/* RunAsync().Result */'])
    assert.deepEqual(revisar(ejemplo,servicio), []);
  assert.deepEqual(revisar('return task.Result;',servicio), [['rendimiento',true,1]]);
  const interceptor = 'src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Interceptors/AfterCommitInterceptor.cs';
  assert.deepEqual(revisar('public override void TransactionCommitted() => RunAsync().GetAwaiter().GetResult();',interceptor), []);
  assert.deepEqual(revisar('public void Other() => RunAsync().GetAwaiter().GetResult();',interceptor), [['rendimiento',false,1]]);
});

test('rendimiento avisa por paginar en memoria y por expandir JSON en listados, sin exigir Take a toda lectura', () => {
  assert.deepEqual(revisar('db.Rows.ToList().Skip(offset).Take(size);',lector), [['rendimiento',true,1]]);
  assert.deepEqual(revisar('db.Rows.AsEnumerable().Take(5);',lector), [['rendimiento',true,1]]);
  assert.deepEqual(revisar('await db.Rows.Take(size).ToListAsync(ct);',lector), []);
  assert.deepEqual(revisar('await db.Rows.SingleOrDefaultAsync(x => x.Id == id, ct);',lector), []);
  assert.deepEqual(revisar('var query = """\nSELECT * FROM items, jsonb_array_elements(data)\n""";',lector), [['rendimiento',true,2]]);
  assert.deepEqual(revisar('var query = "SELECT jsonb_each_text(data)";',servicio), []);
  assert.deepEqual(revisar('db.Rows.AsEnumerable().Take(5);',lector.replace('Readers','Migrations')), []);
});

import assert from 'node:assert/strict';
import { test } from 'node:test';
import { mkdtemp, mkdir, writeFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { git } from '../comun/git.mjs';
import { controlar, revisarArchivo } from './cambio.mjs';

const controller = 'src/App.Api/Controllers/OrdersController.cs';
const catalogo = 'src/App.Domain/Authorization/Permissions.cs';
const servicio = 'src/App.Application/Services/Orders/OrderService.cs';
const validador = 'src/App.Application/Modules/Orders/Validation/BuyRequestValidator.cs';
const revisar = (texto,archivo=controller,diff='') =>
  revisarArchivo(archivo,texto,diff).map(h=>[h.tipo,h.aviso,h.linea]);

test('una sola señal por ruta de acceso o de tenant, sin confundir los recursos de Plataforma', () => {
  for (const ruta of ['[Route("api/business/users")]','[Route("~/api/consumer/me")]',
    '[HttpGet("tenant/{id}")]','[HttpPost("/api/tenants/{tenantId:guid}")]',
    '[Route("api/companies/{tenantId:guid}/orders")]'])
    assert.deepEqual(revisar(ruta),[['api-http',false,1]],ruta);
  for (const ruta of ['[Route("api/platform/tenants/{tenantId:guid}/domains")]',
    '[Route("api/platform/users")]','[HttpGet("tenant-settings")]',
    '// [Route("api/tenant")]','var text = "api/tenant";'])
    assert.deepEqual(revisar(ruta),[],ruta);
  assert.deepEqual(revisar('[Route("api/tenant")]\nclass X {}',controller,'@@ -2 +2 @@\n-antes\n+ahora'),[]);
  assert.deepEqual(revisar('[Route(\n"api/tenant")]',controller,'@@ -2 +2 @@\n-antes\n+ahora'),[['api-http',false,2]]);
});

test('identifica el prefijo del catálogo y distingue un respaldo de un mensaje dinámico', () => {
  assert.deepEqual(revisar('public const string Read = "tenant.users.read";',catalogo),[['permisos',false,1]]);
  assert.deepEqual(revisar('public const string Read = "company.users.read";',catalogo),[]);
  assert.deepEqual(revisar('var key = "tenant.users.read";',servicio),[]);
  const errores = 'src/App.Domain/Orders/OrderErrors.cs';
  assert.deepEqual(revisar('Error.Conflict(Code, "Order is closed.");',errores),[]);
  assert.deepEqual(revisar('Error.Conflict(Code, $"Order {email} is closed.");',errores),[['result-y-errores',true,1]]);
  assert.deepEqual(revisar('var response = new { Detail = error.Description };'),[['result-y-errores',true,1]]);
  assert.deepEqual(revisar('var text = FindText(error.Code) ?? error.Description;'),[]);
  assert.deepEqual(revisar('var label = new { Message = product.Description };'),[]);
});

test('dependencias literales del canal fuera del módulo, sin confundir permisos ni composición', () => {
  for (const c of ['if (channel == "whatsapp") return;', 'config["WhatsApp:AppId"]','_configuration["WhatsApp:AppId"]',
    'configuration.GetSection("WhatsApp")','if (request.Channel is "WhatsApp") return;']) {
    assert.deepEqual(revisar(c,servicio),[['modulos',true,1]],c);
    assert.deepEqual(revisar(c,'src/App.Infrastructure/Modules/WhatsApp/Client.cs'),[]);
    assert.deepEqual(revisar(c,'src/App.Api/Program.cs'),[]);
  }
  assert.deepEqual(revisar('var x = "whatsapp.customers"; // channel == "whatsapp"',catalogo),[]);
});

test('la validación de entrada no resuelve persistencia ni interpreta teléfonos', () => {
  for (const c of ['IOrderRepository repository','IContactReader contacts','IPhoneNumberParser phones',
    'RuleFor(x => x.Phone).Matches("patron");','RuleFor(x => x.MobilePhone).Must(IsValidPhone);',
    'PhoneNumber.Create(request.Phone);']) {
    const casos = revisar(c,validador);
    assert.equal(casos.length,1,c);
    assert.equal(casos[0][1],true,c);
  }
  for (const c of ['RuleFor(x => x.Phone).NotEmpty();','RuleFor(x => x.Name).Matches("patron");',
    'RuleFor(x => x.Code).Must(known.Contains);','// IPhoneNumberParser parser'])
    assert.deepEqual(revisar(c,validador),[]);
  assert.deepEqual(revisar('IPhoneNumberParser phones, IOrderRepository repository',servicio),[]);
});

test('la escala monetaria fija avisa aun con política explícita, sin duplicar el diagnóstico de redondeo', () => {
  for (const c of ['Math.Round(price.Amount, 2)','Math.Round(amount, 2, MidpointRounding.AwayFromZero)',
    'decimal.Round(invoice.Total, decimals: 0, mode: policy)','money.Round(2)'])
    assert.deepEqual(revisar(c,servicio),[['numeros-y-moneda',true,1]],c);
  for (const c of ['Math.Round(width, 2, mode)','Math.Round(amount, currency.MinorUnits, mode)',
    'money.Round(minorUnits)','Math.Round(amount, mode)'])
    assert.deepEqual(revisar(c,servicio),[],c);
  assert.deepEqual(revisar('decimal.Round(amount, 2)',servicio),[['numeros-y-moneda',false,1]]);
});

test('solo el índice y el commit, sin imprimir la configuración ni leer el contenido de evidencias', async t => {
  const dir = await mkdtemp(join(tmpdir(),'alcance-'));
  t.after(()=>rm(dir,{recursive:true,force:true}));
  const run = (...args) => git(dir,args);
  async function poner(ruta,contenido,agregar=true) {
    await mkdir(dirname(join(dir,ruta)),{recursive:true});
    await writeFile(join(dir,ruta),contenido+'\n');
    if (agregar) await run('add','--',ruta);
  }
  const commit = () => run('-c','user.name=Test','-c','user.email=test@example.invalid','-c','commit.gpgsign=false','commit','-qm','prueba');
  const config = 'src/App.Api/appsettings.Development.json';
  const viejo = '"Host=x;Include Error Detail=true"';
  await run('init','-q');
  await poner(config,viejo);
  await commit();
  await poner(config,viejo+'\n// "Include Error Detail=true"\n"Host=x;Include Error Detail=false"');
  await poner('docs/manual/demo/img/vista.png','imagen');
  await poner('src/App.Api/Logs/LogController.cs','/// <summary>Muestra los registros a quien opera la app.</summary>\nclass LogController {}');
  assert.deepEqual(await controlar(dir),[]);
  await poner(config,viejo+'\n"Host=x;Password=privado;Include Error Detail = true;"');
  await poner(config,'{}',false);
  await poner('docs/evidencias/informe.json','privado');
  await poner('TestResults/out.trx','privado');
  const salida = await controlar(dir);
  assert.deepEqual(salida.map(h=>[h.tipo,h.aviso,h.linea]).sort(),[
    ['documentacion',true,1],['documentacion',true,1],['logs',false,2]]);
  assert.doesNotMatch(JSON.stringify(salida),/privado/);
  await commit();
  assert.deepEqual(await controlar(dir,['HEAD^','HEAD']),salida);
  assert.deepEqual(revisar('var c = new NpgsqlConnectionStringBuilder { IncludeErrorDetail = true };',servicio),[['logs',false,1]]);
  assert.deepEqual(revisar('string c = "Host=x;Include Error Detail=true";',servicio),[['logs',false,1]]);
  assert.deepEqual(revisar('string c = "Host=x;Include Error Detail=false";',servicio),[]);
});

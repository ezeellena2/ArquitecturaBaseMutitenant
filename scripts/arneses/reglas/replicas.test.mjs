import assert from 'node:assert/strict';
import { test } from 'node:test';
import { revisarArchivo } from './cambio.mjs';

const api = 'src/App.Api/Controllers/SalesController.cs';
const infra = 'src/App.Infrastructure/';
const servicio = 'src/App.Application/Services/SalesService.cs';
const job = infra+'Scheduling/CleanupJob.cs';
const revisar = (codigo, archivo = api, diff = '') =>
  revisarArchivo(archivo,codigo,diff).map(h => [h.tipo,h.aviso,h.linea]);

test('caché separa los adaptadores compartidos de una copia local y de los recursos de Aspire', () => {
  for (const uso of ['IMemoryCache cache;', 'new MemoryCache(options);','services.AddMemoryCache();',
    'services.AddDistributedMemoryCache();', 'MemoryDistributedCache local;'])
    assert.deepEqual(revisar(uso,infra+'Caching/A.cs'), [['cache',false,1]], uso);
  for (const uso of ['IDistributedCache cache;', 'HybridCache cache;', 'IConnectionMultiplexer redis;',
    'using StackExchange.Redis;', 'services.AddStackExchangeRedisCache(o => {});']) {
    assert.deepEqual(revisar(uso,servicio), [['cache',false,1]], uso);
    assert.deepEqual(revisar(uso,infra+'Caching/Adapter.cs'), []);
  }
  assert.deepEqual(revisar('using StackExchange.Redis;', 'src/App.AppHost/Program.cs'), []);
  assert.deepEqual(revisar('cache.GetOrLoadAsync(entry, state, load, ct);',servicio), []);
});

test('caché advierte de claves manuales sin revelar el contenido ni confundir las de los locks', () => {
  const clave = 'var key = $"t:{id}:sensible";';
  assert.deepEqual(revisar(clave,servicio), [['cache',true,1]]);
  assert.ok(!JSON.stringify(revisarArchivo(servicio,clave,'')).includes('sensible'));
  assert.deepEqual(revisar(clave,infra+'Caching/CacheKeys.cs'), []);
  assert.deepEqual(revisar('const string Seed = "p:ref:seed";',infra+'Persistence/Extensions/AdvisoryLockKeys.cs'), []);
  assert.deepEqual(revisar('var clave = "{rl}:id"; // "t:cache"'), []);
  assert.deepEqual(revisar('await cache.RemoveByTagAsync(tags, ct);',servicio), [['cache',true,1]]);
  assert.deepEqual(revisar('await cache.RemoveByTagAsync(tags, ct);',infra+'Caching/CacheTagInvalidator.cs'), []);
});

test('cuotas distingue límites HTTP por proceso de los lugares locales de subida y del perfil compartido', () => {
  for (const uso of ['app.UseRateLimiter();','[EnableRateLimiting("login")]','[HttpGet, EnableRateLimitingAttribute("x")]',
    'services.AddRateLimiter(options => {});'])
    assert.deepEqual(revisar(uso), [['cuotas',false,1]],uso);
  assert.deepEqual(revisar('new FixedWindowRateLimiter(options);'), [['cuotas',true,1]]);
  assert.deepEqual(revisar('var slots = new ConcurrencyLimiter(options);'), []);
  assert.deepEqual(revisar('[RateLimit(RateLimitProfile.LoginCode)]'), []);
  assert.deepEqual(revisar('[RateLimit(RateLimitProfile.Ip)]'), [['cuotas',true,1]]);
  assert.deepEqual(revisar('public void Login() {}',api,'@@ -1 +0,0 @@\n-[RateLimit(RateLimitProfile.LoginCode)]'), [['cuotas',true,1]]);
  assert.deepEqual(revisar('class C {}',api,'@@ -1 +0,0 @@\n-string doc = "[RateLimit(RateLimitProfile.LoginCode)]";'), []);
  assert.deepEqual(revisar('[RateLimit(RateLimitProfile.LoginVerify)]',api,
    '@@ -1 +1 @@\n-[RateLimit(RateLimitProfile.LoginCode)]\n+[RateLimit(RateLimitProfile.LoginVerify)]'), []);
  assert.deepEqual(revisar('class C {}',api,'@@ -2,3 +1,0 @@\n-[HttpPost]\n-[RateLimit(RateLimitProfile.LoginCode)]\n-public void Login() {}'), []);
});

test('trabajos de fondo detecta sondeos, atajos de Hangfire y transacciones automáticas de Wolverine', () => {
  for (const uso of ['class Poll : BackgroundService {}','new PeriodicTimer(span);', 'new System.Threading.Timer(f);',
    'BackgroundJob.Enqueue(() => Run());', 'RecurringJob.AddOrUpdate(id, f, cron);','JobStorage.Current = store;',
    '[DisableConcurrentExecution(30)]','GlobalJobFilters.Filters.Add(filter);','PrepareSchemaIfNecessary = true;',
    'outbox.SaveChangesAndFlushMessagesAsync(ct);','policies.AutoApplyTransactions();','[Transactional]',
    'services.AddDbContextWithWolverineIntegration<AppDbContext>(configure);'])
    assert.deepEqual(revisar(uso,job), [['trabajos-de-fondo',false,1]],uso);
  assert.deepEqual(revisar('class NewHost : IHostedService {}',job), [['trabajos-de-fondo',true,1]]);
  assert.deepEqual(revisar('new Timer(f);',job), [['trabajos-de-fondo',true,1]]);
  assert.deepEqual(revisar('new System.Timers.Timer(5000);',job), []);
  assert.deepEqual(revisar('await queue.EnqueueAsync(item, ct);',job), []);
});

test('un alta por reloj o una declaración de mensaje pide revisar transporte y reparto, solo en las líneas tocadas',()=>{
  const codigo = 'services.AddScheduledJob<Sync>();\nvar reparto = QueuedMessageFairness.\n  PerOrganizationTurn(options);';
  assert.deepEqual(revisar(codigo,job),[['trabajos-de-fondo',true,1],['trabajos-de-fondo',true,2]]);
  assert.deepEqual(revisar(codigo,job,'@@ -3 +3 @@\n-  Bounded(motivo);\n+  PerOrganizationTurn(options);'),
    [['trabajos-de-fondo',true,3]]);
  assert.deepEqual(revisar(codigo+'\nint x = 1;',job,'@@ -4 +4 @@\n-int x = 0;\n+int x = 1;'),[]);
  assert.deepEqual(revisar('// services.AddScheduledJob<A>();\nvar s = "QueuedMessageFairness.Bounded(";',job),[]);
  assert.deepEqual(revisar('QueuedMessageDefinition.For<Sync>("orders.sync", esperas);\nservices.AddQueuedMessageCopySwitch<Sync>(lista);',job),
    [['rabbitmq',true,1],['rabbitmq',true,2]]);
  assert.deepEqual(revisar('QueuedMessageFairness.PerItemUntilTurn(reason)',servicio),[['trabajos-de-fondo',true,1]]);
});

test('el mínimo entre ejecuciones es cinco minutos y el control se limita al cron del trabajo', () => {
  const cron = minuto => 'class Cleanup : IScheduledJob {\n public static string Cron => "'+minuto+' * * * *";\n}';
  for (const minuto of ['*','*/1','*/2','*/3','*/4'])
    assert.deepEqual(revisar(cron(minuto),job), [['trabajos-de-fondo',false,2]]);
  for (const minuto of ['*/5','3','0','*/15']) assert.deepEqual(revisar(cron(minuto),job), []);
  assert.deepEqual(revisar('const string Example = "* * * * *";',job), []);
  assert.deepEqual(revisar('// IScheduledJob\nstatic string Cron => "* * * * *";',job), []);
  assert.deepEqual(revisar(cron('*/3').replace('=>','=> /* cada tres */'),job), [['trabajos-de-fondo',false,2]]);
});

test('solo informa el tramo tocado, incluso en llamadas partidas, sin ejemplos ni migraciones', () => {
  const texto = 'app.UseRateLimiter();\nIMemoryCache cache;\nnew PeriodicTimer(span);\nint x = 2;';
  assert.deepEqual(revisar(texto,api,'@@ -4 +4 @@\n-int x = 1;\n+int x = 2;'), []);
  assert.deepEqual(revisar('app.\n UseRateLimiter();',api,'@@ -2 +2 @@\n- UseX();\n+ UseRateLimiter();'), [['cuotas',false,2]]);
  assert.deepEqual(revisar('/* new PeriodicTimer(t); */\nvar s = "IMemoryCache"; // [EnableRateLimiting]'), []);
  for (const archivo of [infra+'Persistence/Migrations/One.cs','tests/App.Api/Tests.cs','docs/a.md'])
    assert.deepEqual(revisar(texto,archivo), []);
});

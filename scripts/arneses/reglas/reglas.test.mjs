import assert from 'node:assert/strict';
import { test } from 'node:test';
import { mkdir, mkdtemp, readdir, readFile, rm, writeFile } from 'node:fs/promises';
import { dirname, join } from 'node:path';
import { tmpdir } from 'node:os';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { git } from '../comun/git.mjs';
import { borrar, persistencia, repo, whatsapp } from './fixtures/casos.mjs';
import { controlar, revisarArchivo } from './cambio.mjs';
import { detectar } from './detectores/cambio.mjs';

test('cada ficha del back produce un hallazgo real al revisar el índice', async t => {
  const dir = await mkdtemp(join(tmpdir(),'cobertura-reglas-'));
  t.after(()=>rm(dir,{recursive:true,force:true}));
  await git(dir,['init','-q']);
  const bloque = 'items.Add(orden.Total);\n'.repeat(18);
  const casos = {
    [repo]: [
      'db.AuditEntries.Add(e);', 'rows.IgnoreQueryFilters();', 'db.SaveChanges();',
      'db.Orders.FromSqlRaw(sql);', 'context.Users.Remove(user);',
      'rows.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize);',
      'await db.Set<OrderEvent>().ToListAsync(ct);',
    ],
    'src/App.Application/Services/Orders/OrderService.cs': [
      'using AutoMapper;', 'using ArquitecturaBaseMultitenant.Domain.Forms;',
      'item.Version++;', 'return task.Result;', 'IDistributedCache cache;',
      'logger.LogInformation("dato sensible");', 'DateTime.Now;', 'decimal.Round(amount);',
      'var type = "AR-CUIT";', 'return "USD";', 'request.FirstName!.Trim();',
      'IStringLocalizer<People> localizer;',
    ],
    'src/App.Application/Interfaces/Integrations/Reminders/IReminderSource.cs': ['public interface IReminderSource;'],
    'src/App.Domain/Orders/Order.cs': [
      'public sealed class OrderEvent : Entity, IGrowsWithoutBound {}',
      'class Order : Entity { public string StorageKey => key; }',
      'public record Person(string Email, string Phone);',
    ],
    'src/App.Api/Controllers/OrdersController.cs': [
      '[Route("api/tenant")]', '[Authorize(Roles = "Admin")]', '[EnableRateLimiting("login")]',
      '[HttpPost]', 'public IActionResult Add() => StatusCode(201, item);',
      'await validator.ValidateAsync(request, ct);', 'var response = new { Detail = error.Description };',
    ],
    'src/App.Api/Modules/Forms/Controllers/FormsController.cs': ['public sealed class FormsController : ControllerBase {}'],
    'src/App.Infrastructure/Scheduling/CleanupJob.cs': ['class NewHost : IHostedService {}'],
    'src/App.Infrastructure/Queues/OrdersQueue.cs': ['services.AddQueuedMessageCopySwitch<CloseOrder>(ready);'],
    [persistencia+'Seed/ReferenceData/currencies.json']: ['[{"Code":"USD"}]'],
    'src/Uno.cs': [bloque], 'src/Dos.cs': [bloque],
    'tests/App.UnitTests/OrderTests.cs': ['using Moq;'],
    'logs/resultado.log': ['salida'],
  };
  for (const [ruta,lineas] of Object.entries(casos)) {
    await mkdir(dirname(join(dir,ruta)),{recursive:true});
    await writeFile(join(dir,ruta),lineas.join('\n')+'\n');
  }
  await git(dir,['add','-f','.']);
  const fichas = (await readdir(new URL('../../../docs/rules/',import.meta.url)))
    .filter(f=>f.endsWith('.md') && f!=='README.md').map(f=>f.slice(0,-3));
  assert.deepEqual(new Set((await controlar(dir)).map(h=>h.tipo)),new Set(fichas));
});

function revisar(texto, archivo = repo) {
  return revisarArchivo(archivo, texto, '');
}

test('auditoría distingue lecturas, escrituras, comentarios y el borrado de vínculos', () => {
  assert.deepEqual(revisar('db.Set<AuditEntry>().Where(x => true); // db.AuditEntries.Add(e);'), []);
  for (const codigo of ['db.AuditEntries.Add(e);', 'db.Set<AuditEntry>().AddAsync(e);',
    'db.Add(AuditEntry.Create(id));', 'db.Database.ExecuteSqlRaw("DELETE FROM tenant.AuditEntries");']) {
    assert.equal(revisar(codigo)[0].tipo, 'auditoria');
  }
  assert.deepEqual(revisar('db.Add(AuditEntry.Create(id));', persistencia+'Repositories/AuditLog.cs'), []);
  assert.deepEqual(revisar(borrar, whatsapp), []);
  assert.ok(revisar(borrar, repo).some(h => !h.aviso && h.linea === 5));
  assert.ok(revisar(borrar.replace('AuditAsync', 'OtroAsync'), whatsapp).some(h => !h.aviso));
  assert.ok(revisar(borrar.replace('INSERT INTO', 'UPDATE'), whatsapp).some(h => !h.aviso));
});

test('multitenancy respeta las dos excepciones concretas y distingue argumentos desconocidos', () => {
  const login = persistencia+'Repositories/LoginInvitationRepository.cs';
  const filtro = x => 'db.Rows.IgnoreQueryFilters('+x+');';
  for (const arg of ['["SoftDelete"]', 'new[] { "SoftDelete" }'])
    assert.deepEqual(revisar(filtro(arg)), []);
  assert.deepEqual(revisar(filtro('["Tenant"]'), login), []);
  for (const arg of ['', '["Tenant"]', '["SoftDelete", "Public"]', '["Parties"]', '[]']) {
    const [h] = revisar(filtro(arg));
    assert.equal(h.tipo, 'multitenancy');
    assert.equal(h.aviso, false);
  }
  assert.equal(revisar(filtro('filtros'))[0].aviso, true);
  assert.equal(revisar(filtro('["Tenant"]'), 'src/Otra/LoginInvitationRepository.cs')[0].aviso, false);
});

test('guardado admite la unidad de trabajo y la delegación de EF, y deja operaciones masivas para revisión', () => {
  assert.deepEqual(revisar('await db.SaveChangesAsync(ct);', persistencia+'UnitOfWork.cs'), []);
  assert.deepEqual(revisar('await db.Database.BeginTransactionAsync(ct);', persistencia+'UnitOfWork.cs'), []);
  assert.equal(revisar('db.Database.BeginTransaction();')[0].aviso, true);
  assert.deepEqual(revisar('return base.SaveChanges(ok);', persistencia+'ApplicationDbContext.cs'), []);
  assert.equal(revisar('db.SaveChanges();')[0].tipo, 'guardado');
  assert.equal(revisar('rows.ExecuteDeleteAsync(ct);')[0].aviso, true);
  assert.deepEqual(revisar('/*\ndb.SaveChanges();\n*/ var ejemplo = "db.IgnoreQueryFilters()";'), []);
  assert.deepEqual(revisar('db.SaveChanges();', 'tests/X.cs'), []);
  assert.deepEqual(revisar('db.SaveChanges();', persistencia+'Migrations/ModelSnapshot.cs'), []);
});

test('advierte al retirar una protección y omite una simple redistribución de líneas', () => {
  const bajas = '@@ -3,2 +2,0 @@\n-    [NotAudited]\n-    db.RequireTransaction();';
  const alertas = revisarArchivo(repo, 'a\nb\nc', bajas);
  assert.deepEqual(alertas.map(h => [h.tipo,h.aviso]), [['auditoria',true],['guardado',true]]);
  assert.deepEqual(revisarArchivo(repo, 'a\nb\n[NotAudited] public int X;', '@@ -3 +3 @@\n-[NotAudited]\n+[NotAudited] public int X;'), []);
  assert.equal(revisarArchivo(repo, 'rows.IgnoreQueryFilters(\n);', '@@ -2 +1,0 @@\n-["SoftDelete"]')[0].tipo, 'multitenancy');
  assert.deepEqual(revisarArchivo(repo, 'ok();','@@ -1,2 +1 @@\n-// [NotAudited]\n-// db.RequireTransaction();\n+ok();'), []);
});

test('la excepción SQL no habilita otros insert ni cambios del tipo de entidad', () => {
  assert.ok(revisar(borrar.replace('WhatsAppConversationLink','Otra'),whatsapp).some(h => !h.aviso));
  assert.ok(revisar(borrar.replace('VALUES ({entry.Id})','VALUES ({otro.Id})'),whatsapp).some(h => !h.aviso));
  const soloValores = revisarArchivo(whatsapp, borrar.replace('VALUES ({entry.Id})','\nVALUES ({otro.Id})'),
    '@@ -6 +6 @@\n-VALUES ({entry.Id})\n+VALUES ({otro.Id})');
  assert.equal(soloValores[0].aviso, false);
});

test('el índice manda aun con cambios parciales, renombres, archivos ajenos y llamadas en varias líneas', async t => {
  const dir = await mkdtemp(join(tmpdir(), 'reglas-'));
  t.after(() => rm(dir, {recursive:true, force:true}));
  const ejecutar = (...args) => git(dir, args);
  const poner = async (ruta, texto) => {
    await mkdir(dirname(join(dir, ruta)), {recursive:true});
    await writeFile(join(dir, ruta), texto+'\n');
  };
  await ejecutar('init','-q');
  const inicial = 'db.SaveChanges();\nrows.IgnoreQueryFilters(\n  ["SoftDelete"]\n);\n// fin';
  await poner(repo, inicial);
  await poner('src/Otro.cs', 'class Otro {}');
  await ejecutar('add','.');
  const commit = () => ejecutar('-c','user.name=Prueba','-c','user.email=test@example.invalid',
    '-c','commit.gpgsign=false','commit','-qm','prueba');
  await commit();
  await poner('src/Otro.cs', 'db.SaveChanges();');
  await poner(repo, inicial.replace('SoftDelete','Tenant'));
  await ejecutar('add',repo);
  await poner(repo, inicial);
  const hallazgos = await controlar(dir);
  assert.deepEqual(hallazgos.map(h=>[h.archivo,h.linea,h.tipo]), [[repo,3,'multitenancy']]);
  const ctx = {raiz:dir, opciones:{detectar:true}, crear:h=>h, avisar:assert.fail};
  assert.equal((await detectar(ctx))[0].accion, 'humano');
  const resumen = join(dir,'github.md');
  const cli = (...args) => spawnSync(process.execPath, [fileURLToPath(new URL('./cambio.mjs',import.meta.url)),...args],
    {cwd:dir,encoding:'utf8',env:{...process.env,GITHUB_STEP_SUMMARY:resumen}});
  assert.equal(cli().status, 1);
  await commit();
  assert.equal(cli('--ultimo').status, 1);
  assert.match(await readFile(resumen,'utf8'),/Error.*ClienteRepository.cs:3.*multitenancy/);
  assert.equal(cli().status, 0);
  assert.deepEqual(await controlar(dir), []);
  assert.deepEqual(await controlar(dir,['HEAD^','HEAD']), hallazgos);
  await poner('nota.txt','otro commit');
  await ejecutar('add','nota.txt');
  await commit();
  assert.equal(cli('--ultimo').status, 0);
  assert.equal(cli('--desde','HEAD~2').status, 1);
  await ejecutar('mv',repo,'src/Renombrado.cs');
  assert.deepEqual(await controlar(dir), []);
  await poner('src/Con espacio.cs', 'rows.ExecuteUpdateAsync();');
  await ejecutar('add','src/Con espacio.cs');
  const aviso = cli();
  assert.equal(aviso.status, 0);
  assert.match(aviso.stderr, /Aviso.*Con espacio.cs:1.*guardado/);
  await commit();
  assert.equal(cli('--ultimo').status, 0);
  assert.match(await readFile(resumen,'utf8'), /Aviso.*Con espacio.cs:1.*guardado/);
});

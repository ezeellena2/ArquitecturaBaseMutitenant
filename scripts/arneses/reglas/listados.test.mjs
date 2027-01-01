import assert from 'node:assert/strict';
import { test } from 'node:test';
import { mkdtemp, mkdir, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { git } from '../comun/git.mjs';
import { controlar, revisarArchivo } from './cambio.mjs';

const infra = 'src/ArquitecturaBaseMultitenant.Infrastructure/';
const reader = infra+'Modules/Orders/Persistence/Readers/OrderReader.cs';
const entidad = 'src/App.Domain/Orders/Order.cs';
const servicio = 'src/App.Application/Modules/Orders/Services/OrderService.cs';
const controller = 'src/App.Api/Modules/Orders/Controllers/OrdersController.cs';
const pagina = 'paginado-y-busqueda', referencia = 'datos-de-referencia', archivo = 'archivos';
const codigos = new Set(['AR','USD','es-AR','America/Argentina/Buenos_Aires','AR-CUIT']);
const revisar = (texto,ruta = reader,diff = '') =>
  revisarArchivo(ruta,texto,diff,codigos).map(h=>[h.tipo,h.aviso,h.linea]);

test('crecimiento frena lecturas completas, totales y saltos sobre entidades marcadas, incluso al quitar Take', () => {
  const crecientes = {tipos:new Set(['Event']), propiedades:new Map([['Events','Event']])};
  const casos = (texto,diff = '') => revisarArchivo(reader,texto,diff,codigos,undefined,crecientes)
    .map(h=>[h.tipo,h.aviso,h.linea]);
  for (const texto of [
    'await db.Set<Event>().AsNoTracking().Select(x => x.Id).ToListAsync(ct);',
    'await context.Events.OrderBy(x => x.AtUtc).ToArrayAsync(ct);',
    'await _context.Events.Where(x => x.TenantId == tenantId).ToDictionaryAsync(x => x.Id, ct);',
    'await db.Set<Domain.Event>().LongCountAsync(ct);',
    'await store.Set<Event>().Skip(offset).Take(limit).ToListAsync(ct);',
    'await db.Events.OrderBy(x => x.Id).ToPagedResultAsync(request, ct);',
    'await db.Events.Select(x => x.Children.Take(10)).ToListAsync(ct);',
  ]) assert.deepEqual(casos(texto),[['ciclo-de-vida',false,1]],texto);
  assert.deepEqual(casos('await db.Events\n.ToListAsync(ct);','@@ -2 +1,0 @@\n-.Take(3)'),[['ciclo-de-vida',false,2]]);
  assert.deepEqual(casos('await db.Events.ToListAsync(ct);\nOther();','@@ -2 +2 @@\n-Old();\n+Other();'),[]);
  for (const texto of [
    'await db.Events.Where(x => x.UserId == id).ToArrayAsync(ct);',
    'await db.Set<Event>().CountAsync(x => x.Closed, ct);',
    'await db.Events.Where(x => x.Active).Skip(offset).Take(size).ToListAsync(ct);',
  ]) assert.deepEqual(casos(texto),[['ciclo-de-vida',true,1]],texto);
  for (const texto of [
    'await db.Set<Event>().OrderBy(x => x.Id).Take(n + 1).ToListAsync(ct);',
    'await db.Events.Take(1001).CountAsync(ct);',
    'await db.Events.ToCursorResultAsync(request, ct);',
    'await db.Events.Where(x => x.Id == request.Id).ToListAsync(ct);',
    'await context.Events.Where(x => ids.Contains(x.Id)).ToArrayAsync(ct);',
    'await context.Events.Where(x => x.TenantId == tenantId && ids.Contains(x.Id)).ToArrayAsync(ct);',
    'await db.Events.GroupBy(x => x.Kind).Select(g => g.Count()).ToArrayAsync(ct);',
    'await db.Events.Skip(1).AnyAsync(ct);',
    'await db.Set<Role>().ToListAsync(ct);',
    'var rows = report.Events.ToArray();',
    'await db.Events.FirstAsync(ct); await db.Roles.ToListAsync(ct);',
    '// db.Set<Event>().CountAsync(ct);\nvar example = "db.Events.ToListAsync(ct)";',
  ]) assert.deepEqual(casos(texto),[],texto);
});

test('el cambio deriva IGrowsWithoutBound y las propiedades DbSet del índice o del commit examinado', async t => {
  const dir = await mkdtemp(join(tmpdir(),'crecimiento-'));
  t.after(()=>rm(dir,{recursive:true,force:true}));
  const run = (...args) => git(dir,args);
  const guardar = async (ruta,texto) => {
    await mkdir(dirname(join(dir,ruta)),{recursive:true});
    await writeFile(join(dir,ruta),texto+'\n');
  };
  const commit = () => run('-c','user.name=Test','-c','user.email=test@example.invalid','-c','commit.gpgsign=false','commit','-qm','fixture');
  await run('init','-q');
  await guardar(entidad,'public sealed partial class Order : Entity, IGrowsWithoutBound {}');
  await guardar(infra+'Persistence/ApplicationDbContext.cs','public DbSet<Domain.Order> Orders => Set<Order>();');
  await run('add','src');
  await commit();
  await guardar(reader,'await context.Orders.ToListAsync(ct);\nawait db.Set<Order>().CountAsync(ct);');
  await run('add',reader);
  await guardar(entidad,'public sealed class Order : Entity {} // IGrowsWithoutBound');
  const hallazgos = await controlar(dir);
  assert.deepEqual(hallazgos.map(h=>[h.tipo,h.linea]),[['ciclo-de-vida',1],['ciclo-de-vida',2]]);
  await commit();
  await run('add',entidad);
  assert.deepEqual(await controlar(dir,['HEAD^','HEAD']),hallazgos);
});

test('paginado manual de listados, sin confundir tandas, cursor, topes ni el paginador común', () => {
  const manual = 'rows.Skip((request.Page - 1) * request.PageSize)\n.Take(request.PageSize);';
  assert.deepEqual(revisar(manual),[[pagina,false,1]]);
  assert.deepEqual(revisar(manual,reader,'@@ -2 +2 @@\n-.Take(10);\n+.Take(request.PageSize);'),[[pagina,false,2]]);
  assert.deepEqual(revisar(manual,infra+'Persistence/Extensions/QueryableExtensions.cs'),[]);
  for (const texto of ['rows.Skip(query.Offset).Take(query.Limit + 1);','rows.Take(request.Limit + 1);',
    'rows.Take(batchSize);','rows.Skip(1).AnyAsync(ct);','rows.ApplySort(sort, map, defaultSort, x => x.MemberId);',
    'await rows.ToPagedResultAsync(request, ct);','page.WithItems<Row>([]);'])
    assert.deepEqual(revisar(texto),[],texto);
  assert.deepEqual(revisar('return new PagedResult<Row>(items, page, size, total);'),[[pagina,true,1]]);
  assert.deepEqual(revisar(manual,servicio),[]);
});

test('búsqueda manual avisa solo con indicios de búsqueda textual', () => {
  for (const texto of ['rows.Where(x => x.Name.Contains(request.Search!));',
    'x.Name.ToLower().Contains(search.ToLower());','EF.Functions.ILike(x.Name, pattern);'])
    assert.deepEqual(revisar(texto),[[pagina,true,1]],texto);
  for (const texto of ['ids.Contains(x.Id);','roles.Contains(member.RoleId);','x.Name.Contains(prefix);',
    'items.ApplySearch(query.Search, item => item.Name);','var tag = name.ToLowerInvariant();',
    'var pattern = QueryableExtensions.EscapeLike(name.Trim()); rows.AnyAsync(x => EF.Functions.ILike(x.Name, pattern, "\\\\"));'])
    assert.deepEqual(revisar(texto),[],texto);
});

test('referencia contrasta el código exacto y acota los respaldos de ICU y WhatsApp a su declaración', () => {
  for (const literal of ['"AR"','"USD"','"es-AR"','@"America/Argentina/Buenos_Aires"'])
    assert.deepEqual(revisar('return '+literal+';',servicio),[[referencia,false,1]],literal);
  const icu = 'internal const string DatabaseIcuLocale = "es-AR";';
  const pais = 'public string[] AllowedCountries { get; set; } = ["AR"];';
  for (const [linea,ruta] of [[icu,infra+'Persistence/DatabaseBootstrapExtensions.cs'],[pais,infra+'Modules/WhatsApp/WhatsAppOptions.cs']]) {
    assert.deepEqual(revisar(linea,ruta),[]);
    assert.deepEqual(revisar(linea,servicio),[[referencia,false,1]]);
    assert.deepEqual(revisar('var country = "AR";',ruta),[[referencia,false,1]]);
  }
  assert.deepEqual(revisar('enum CurrencyChoice { Local, Foreign }',entidad),[[referencia,false,1]]);
  assert.deepEqual(revisar('return "AR-CUIT";'),[['identificacion-fiscal',false,1]]);
  assert.deepEqual(revisar('var id = "GET"; // "USD"\nreturn "ARS por unidad";'),[]);
  assert.deepEqual(revisar('return "USD";\nDo();',servicio,'@@ -2 +2 @@\n-Old();\n+Do();'),[]);
});

test('solo se controla la propiedad de la entidad que guarda la clave, con tres excepciones heredadas', () => {
  const propiedad = 'private string? ThumbnailKey { get; set; }';
  const bloque = 'class Order : Entity {\n'+propiedad+'\n}';
  assert.deepEqual(revisar(bloque,entidad),[[archivo,false,2]]);
  assert.deepEqual(revisar('class X : Entity {} record Row(string StorageKey);',entidad),[]);
  assert.deepEqual(revisar(bloque,'src/App.Domain/Files/StoredFileBase.cs'),[]);
  for (const clase of ['AssistantAttachmentBase','AssistantFileCleanup','PlatformAssistantFileCleanup']) {
    const ruta = 'src/ArquitecturaBaseMultitenant.Domain/Assistant/'+clase+'.cs';
    assert.deepEqual(revisar(bloque.replace('Order',clase)+'\n'+bloque,ruta),[[archivo,false,5]]);
  }
  assert.deepEqual(revisar('class Other : Entity { public string StorageKey => key; }',entidad),[[archivo,false,1]]);
  assert.deepEqual(revisar('public const int StorageKey = 32;',entidad),[]);
});

test('archivos distingue lectura interna, entrega HTTP, parser y escrituras directas del módulo', () => {
  for (const lib of ['SkiaSharp','OpenMcdf'])
    assert.deepEqual(revisar('using '+lib+';',servicio),[[archivo,false,1]]);
  for (const uso of ['return File(stream, type);','return new FileStreamResult(stream, type);','return PhysicalFile(path, type);'])
    assert.deepEqual(revisar(uso,controller),[[archivo,true,1]],uso);
  assert.deepEqual(revisar('return result.ToFileResult(this);',controller),[]);
  assert.deepEqual(revisar('return controller.File(content, mediaType);','src/App.Api/Files/StoredFileResults.cs'),[]);
  assert.deepEqual(revisar('await store.DeleteAsync(file.StorageKey, ct);',servicio),[[archivo,true,1]]);
  assert.deepEqual(revisar('await store.OpenReadAsync(file.StorageKey, ct);',servicio),[]);
  assert.deepEqual(revisar('await repository.DeleteAsync(id, ct);',servicio),[]);
  assert.deepEqual(revisar('await store.DeleteAsync(file.StorageKey, ct);',infra+'Files/FileIntake.cs'),[]);
  assert.deepEqual(revisar('await writer.ReleaseRetainedAsync(fileId, use, id, ct);',servicio),[]);
});

test('la lectura del catálogo usa el índice o el commit de CI, sin tomar la copia local', async t => {
  const dir = await mkdtemp(join(tmpdir(),'referencias-'));
  t.after(()=>rm(dir,{recursive:true,force:true}));
  const run = (...args) => git(dir,args);
  const ruta = infra+'Persistence/Seed/ReferenceData/currencies.json';
  const guardar = async (nombre,contenido) => {
    await mkdir(dirname(join(dir,nombre)),{recursive:true});
    await writeFile(join(dir,nombre),contenido+'\n');
  };
  const commit = () => run('-c','user.name=Test','-c','user.email=test@example.invalid','-c','commit.gpgsign=false','commit','-qm','fixture');
  await run('init','-q');
  await guardar(ruta,'{"Currencies":[{"Code":"XYZ"}]}');
  await run('add','src');
  await commit();
  await guardar(servicio,'var unit = "XYZ";\nvar method = "GET";');
  await run('add',servicio);
  await guardar(ruta,'{"Currencies":[{"Code":"GET"}]}');
  const hallazgos = await controlar(dir);
  assert.deepEqual(hallazgos.map(h=>[h.tipo,h.linea]),[[referencia,1]]);
  await commit();
  await run('add',ruta);
  assert.deepEqual(await controlar(dir,['HEAD^','HEAD']),hallazgos);
});

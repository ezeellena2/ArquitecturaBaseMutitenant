import assert from 'node:assert/strict';
import { test } from 'node:test';
import { revisarArchivo } from './cambio.mjs';

const infra = 'src/App.Infrastructure/Modules/Orders/Persistence/OrderRepository.cs';
const app = 'src/App.Application/Modules/Orders/';
const lector = app+'Interfaces/Persistence/IOrderReader.cs';
const servicio = app+'Services/OrderService.cs';
const api = 'src/App.Api/';
const controller = api+'Modules/Orders/Controllers/OrdersController.cs';
const contrato = api+'Modules/Orders/Contracts/OrderHttpRequest.cs';
const ef = 'persistencia-ef', http = 'api-http', capas = 'capas-y-flujo';
const revisar = (ruta,codigo,diff = '') => revisarArchivo(ruta,codigo,diff).map(h=>[h.tipo,h.aviso,h.linea]);

test('EF distingue SQL crudo, interpolación y consultas compiladas que requieren revisar el alcance', () => {
  for (const sql of ['db.Orders.FromSqlRaw(sql)', 'db.Database.ExecuteSqlRawAsync(sql,ct)',
    'db.Database.ExecuteSqlRaw(sql)', 'db.Database.SqlQueryRaw<Guid>(sql)'])
    assert.deepEqual(revisar(infra,sql),[[ef,false,1]]);
  assert.deepEqual(revisar(infra,'db.Database.ExecuteSqlAsync($"UPDATE ... {id}",ct); db.Orders.FromSql(sql);'),[]);
  for (const metodo of ['CompileQuery','CompileAsyncQuery'])
    assert.deepEqual(revisar(infra,'EF.'+metodo+'((AppDb db) => db.Orders);'),[[ef,true,1]]);
  assert.deepEqual(revisar(servicio,'when (e.ConstraintName == "IX_Privado")'),[[ef,false,1]]);
  assert.deepEqual(revisar(servicio,'when (e.ConstraintName == ForeignKeys.Owner || e.ConstraintName == UniqueKeys.Key)'),[]);
});

test('Get corresponde al repositorio, no al puerto de lectura de persistencia', () => {
  const get = 'Task<OrderRow?> GetByIdAsync(Guid id);';
  assert.deepEqual(revisar(lector,get),[[ef,false,1]]);
  assert.deepEqual(revisar(lector,'Task<OrderRow?> FindByIdAsync(Guid id); Task GetterAsync();'),[]);
  for (const ruta of [lector.replace('Reader','Repository'),lector.replace('Persistence','Integrations'),servicio])
    assert.deepEqual(revisar(ruta,get),[]);
});

test('HTTP conserva el tope del cuerpo, los contratos y las rutas MVC, sin revisar endpoints de ServiceDefaults', () => {
  for (const codigo of ['app.MapPost(path, Save);','api.MapMethods(path,verbs, Handle);',
    '[DisableRequestSizeLimit]','[HttpPost, Microsoft.AspNetCore.Mvc.DisableRequestSizeLimitAttribute()]'])
    assert.deepEqual(revisar(controller,codigo),[[http,false,1]]);
  assert.deepEqual(revisar(contrato,'public sealed record OrderHttpRequest(DateTimeOffset? At);'),[[http,false,1]]);
  assert.deepEqual(revisar(contrato,'public IReadOnlyList<DateTimeOffset> History { get; init; }'),[[http,false,1]]);
  assert.deepEqual(revisar(contrato,'DateTime ToModel() { DateTimeOffset local = Convert(value); return local.UtcDateTime; }'),[]);
  assert.deepEqual(revisar(controller,'Get([FromQuery] DateTimeOffset? at)'),[[http,false,1]]);
  assert.deepEqual(revisar(controller,'Save([FromBody] UpdateOrderRequest request)'),[[http,true,1]]);
  assert.deepEqual(revisar(controller,'List([FromQuery] ListOrdersQuery query, [FromQuery] int? page)'),[]);
  assert.deepEqual(revisar(controller,'[RequestSizeLimit(Limits.Body)] Save([FromBody] UpdateOrderHttpRequest request)'),[]);
  assert.deepEqual(revisar(api+'Program.cs','app.MapControllers(); app.MapDefaultEndpoints();'),[]);
  assert.deepEqual(revisar('src/App.ServiceDefaults/Extensions.cs','app.MapGet("/health", Check);'),[]);
  assert.deepEqual(revisar(api+'Json/UtcConverter.cs','DateTimeOffset.TryParse(value, out var at);'),[]);
});

test('las dependencias respetan la dirección y la raíz de composición', () => {
  const importar = 'using ArquitecturaBaseMultitenant.Infrastructure.Persistence;';
  for (const [ruta,codigo] of [[servicio,importar],[controller,importar],
    [servicio,'global using EF = global::Microsoft.EntityFrameworkCore;'],
    [servicio,'using Microsoft.AspNetCore.Http;'],[infra,'using ArquitecturaBaseMultitenant.Api.Contracts;'],
    ['src/App.Domain/Order.cs','using ArquitecturaBaseMultitenant.Application.Models;'],
    [servicio,'using AutoMapper;'],[servicio,'using MediatR;'],[infra,'using Scrutor;']])
    assert.deepEqual(revisar(ruta,codigo),[[capas,false,1]],codigo);
  assert.deepEqual(revisar(api+'Program.cs',importar),[]);
  assert.deepEqual(revisar(servicio,'using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;'),[]);
  assert.deepEqual(revisar(infra,'using Microsoft.EntityFrameworkCore;'),[]);
});

test('controller con servicio, sin persistencia directa. El middleware puede resolver un reader', () => {
  for (const tipo of ['IOrderReader','IOrderRepository','IUnitOfWork','ApplicationDbContext'])
    assert.deepEqual(revisar(controller,'class OrdersController('+tipo+' db) : ControllerBase;'),[[capas,false,1]]);
  assert.deepEqual(revisar(controller,'class OrdersController(IOrderService service) : ControllerBase;'),[]);
  assert.deepEqual(revisar(api+'Tenancy/Middleware.cs','InvokeAsync(ITenantReader reader)'),[]);
  for (const tipo of ['interface IRepository<T>', 'class EfRepository<T>', 'interface IGenericRepository', 'class RepositoryBase'])
    assert.deepEqual(revisar(infra,tipo+' {}'),[[capas,false,1]]);
  assert.deepEqual(revisar(infra,'class OrderRepository : IOrderRepository {}'),[]);
});

test('solo se informa el fragmento editado, aun en una declaración partida', () => {
  const diff = '@@ -2 +2 @@\n-antes\n+después';
  assert.deepEqual(revisar(controller,'[DisableRequestSizeLimit]\n// MapPost(x, y)\nIOrderRepository db;',diff),[]);
  assert.deepEqual(revisar(controller,'Save([FromBody]\n  UpdateOrderRequest dto)',diff),[[http,true,2]]);
  assert.deepEqual(revisar(lector,'Task<Row?>\n GetAsync();',diff),[[ef,false,2]]);
  assert.deepEqual(revisar(infra,'db.Database.ExecuteSqlRaw(sql);\nvar texto = "EF.CompileQuery(x)";',diff),[]);
  assert.deepEqual(revisar(infra,'db.Database.ExecuteSqlRawAsync(\n  sql, ct);',diff),[[ef,false,2]]);
  assert.deepEqual(revisar(infra.replace('/Persistence/','/Migrations/'),'db.Database.ExecuteSqlRaw(sql);'),[]);
  assert.deepEqual(revisar('tests/App.Api/Controllers/XController.cs','[DisableRequestSizeLimit]'),[]);
});

test('contexto del asistente avisa solo al declarar una fuente en líneas nuevas', () => {
  for (const source of ['IReadCapabilitySource','IAssistantActionSource','IReportDatasetSource']) {
    const code = 'internal sealed class Fuente : '+source+'\n{ }';
    assert.deepEqual(revisar(servicio,code),[[capas,true,1]]);
    assert.match(revisarArchivo(servicio,code,'')[0].real,/identidad por canal/);
    assert.deepEqual(revisar(servicio,code,'@@ -2 +2 @@\n-{}\n+{ }'),[]);
    assert.deepEqual(revisar(servicio,'// ejemplo : '+source),[]);
  }
  assert.deepEqual(revisar(servicio,'void Ejecutar(IReadCapabilitySource source) { }'),[]);
});

test('contexto del asistente distingue una restricción genérica de un parámetro', () => {
  const codigo = 'abstract class Fuente<T> : IAssistantActionWithoutFieldsSource\n    where T : Tema\n{ }';
  assert.deepEqual(revisar(servicio,codigo),[[capas,true,1]]);
  assert.deepEqual(revisar(servicio,'void Ejecutar(int id, IAssistantActionWithoutFieldsSource where) { }'),[]);
});

for (const fuente of ['IAssistantActionSaveSource','IAssistantActionPreparationSource','IAssistantActionWithoutFieldsSource']) {
  test('contexto del asistente avisa al implementar '+fuente, () => {
    const codigo = 'internal sealed class Fuente : IOtra,\n    '+fuente+'\n{ }';
    assert.deepEqual(revisar(servicio,codigo,'@@ -2 +2 @@\n-    IAnterior\n+    '+fuente),[[capas,true,2]]);
    assert.deepEqual(revisar(servicio,codigo,'@@ -3 +3 @@\n-{}\n+{ }'),[]);
    assert.deepEqual(revisar(servicio,'void Ejecutar(int id, '+fuente+' fuente) { }'),[]);
    assert.deepEqual(revisar(servicio,'// ejemplo : '+fuente),[]);
    assert.deepEqual(revisar(infra,codigo),[]);
  });
}

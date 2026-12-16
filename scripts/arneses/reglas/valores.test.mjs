import assert from 'node:assert/strict';
import { test } from 'node:test';
import { revisarArchivo } from './cambio.mjs';

const servicio = 'src/App.Application/Modules/Orders/Services/OrderService.cs';
const entidad = 'src/App.Domain/Orders/Order.cs';
const fecha = 'fechas-y-zonas', numero = 'numeros-y-moneda';
const revisar = (codigo,archivo = servicio,diff = '') =>
  revisarArchivo(archivo,codigo,diff).map(h => [h.tipo,h.aviso,h.linea]);

test('logs detecta las extensiones directas sin copiar datos ni confundir métodos generados', () => {
  for (const uso of ['logger.LogInformation("dato sensible");', '_logger.LogError(ex, "falló");',
    'LoggerExtensions.LogWarning(logger, message);','auditLogger.LogDebug("x");','logger.Log(LogLevel.Error, text);',
    'log.LogTrace("x");','_log.LogWarning(message);']) {
    assert.deepEqual(revisar(uso), [['logs',false,1]], uso);
    assert.ok(!JSON.stringify(revisarArchivo(servicio,uso,'')).includes('sensible'));
  }
  for (const uso of ['[LoggerMessage(Level = LogLevel.Error, Message = "error")]',
    'LogFailed(logger, operation, error.Code);','ExceptionLog.Write(logger, op, exception);',
    'LogSent(logger, PersonalDataMask.Email(email));','Math.Log(value);','metrics.LogInformationEnabled();'])
    assert.deepEqual(revisar(uso), [],uso);
  for (const dato of ['ex','exception','ex.Message','exception.ToString()','request.Password','accessToken','phoneNumber','email','request'])
    assert.deepEqual(revisar('LogFailed(logger, '+dato+');'), [['logs',true,1]],dato);
});

test('logs distingue retirar OperationLog de pasar a su variante liviana o borrar el método', () => {
  const previo = '-    OperationLog.RunAsync(logger, clock, "Save", Run);';
  assert.deepEqual(revisar('    Run();', servicio, '@@ -1 +1 @@\n'+previo+'\n+    Run();'), [['logs',true,1]]);
  for (const variante of ['RunValueAsync','RunQuietValueAsync','RunQuietAsync','RunAsync']) {
    const linea = '    OperationLog.'+variante+'<int>(logger, clock, "Save", Run);';
    assert.deepEqual(revisar(linea,servicio,'@@ -1 +1 @@\n'+previo+'\n+'+linea), []);
  }
  assert.deepEqual(revisar('class C {}',servicio,'@@ -2,2 +1,0 @@\n-public Task Save() =>\n'+previo), []);
});

test('fechas distingue reloj global, zona del servidor, propiedades y horas civiles intermedias', () => {
  for (const uso of ['DateTime.Now','System.DateTime.UtcNow','DateTime.Today','DateTimeOffset.Now','DateTimeOffset.UtcNow'])
    assert.deepEqual(revisar(uso), [[fecha,false,1]],uso);
  for (const uso of ['timeProvider.GetUtcNow().UtcDateTime','DateOnly.FromDateTime(nowUtc);','DateTimeKind.Unspecified',
    'DateTime? input','public DateTime? ExpiresAtUtc { get; }','public DateOnly Start { get; }'])
    assert.deepEqual(revisar(uso,entidad), [],uso);
  for (const uso of ['public DateTime? ExpiresAt { get; }','TimeZoneInfo.Local','instant.ToLocalTime();','clock.GetLocalNow();'])
    assert.deepEqual(revisar(uso,entidad), [[fecha,true,1]],uso);
});

test('números protege la precisión de entidades sin prohibir medidas técnicas ni pares monto y moneda', () => {
  for (const tipo of ['double','float?','System.Double','Single'])
    assert.deepEqual(revisar('class Order : Entity {\n public '+tipo+' Price { get; set; }\n}',entidad), [[numero,false,2]]);
  for (const uso of ['class Stats { public double Ratio { get; } }','class A : Entity { public double Elapsed() => 0; }',
    'class A : Entity { public decimal Amount { get; } public CurrencyCode Currency { get; } }',
    'class A : Entity { public Money Price { get; } }','class A : Entity {} class Metric { public double Seconds { get; } }'])
    assert.deepEqual(revisar(uso,entidad), [],uso);
  assert.deepEqual(revisar('class Order : Entity { public decimal Price { get; } }',entidad), [[numero,true,1]]);
});

test('redondeos distingue decimal de píxeles, modos variables y la fórmula de Formularios', () => {
  for (const uso of ['decimal.Round(amount)', 'Decimal.Round(Calculate(x, y), 2)', 'Math.Round(1.225m, 2)',
    'decimal.Round(value, decimals: 3)'])
    assert.deepEqual(revisar(uso), [[numero,false,1]],uso);
  for (const uso of ['Math.Round(width * scale)', 'decimal.Round(value, mode)', 'Math.Round(amount, 2, mode)',
    'decimal.Round(value, MidpointRounding.AwayFromZero)', 'money.Round(minorUnits)'])
    assert.deepEqual(revisar(uso), [],uso);
  assert.deepEqual(revisar('Math.Round(price.Amount, 2)'), [[numero,true,1]]);
  assert.deepEqual(revisar('decimal.Round(total, minorUnits)'), [[numero,true,1]]);
  assert.deepEqual(revisar('Math.Round(amount, currency.MinorUnits)'), [[numero,true,1]]);
  const formula = 'decimal.Round(values.Pop(), formula.Decimals, MidpointRounding.ToEven)';
  assert.deepEqual(revisar(formula,'src/App.Domain/Forms/FormFormulaEvaluator.cs'), []);
  assert.deepEqual(revisar(formula), [[numero,true,1]]);
});

test('avisos por formatos de presentación sin confundir GUID, conversiones JSON o el formateador común', () => {
  assert.deepEqual(revisar('value.ToString("N2")'), [[numero,true,1]]);
  assert.deepEqual(revisar('value.ToString("C", culture)'), [[numero,true,1]]);
  assert.deepEqual(revisar('value.ToString("dd/MM/yyyy")'), [[fecha,true,1]]);
  assert.deepEqual(revisar('id.ToString("N")'), []);
  assert.deepEqual(revisar('value.ToString("yyyy-MM-dd")','src/App.Api/Json/DateOnlyConverter.cs'), []);
  assert.deepEqual(revisar('amount.ToString("N2")','src/App.Application/Common/Formatting/DisplayFormatter.cs'), []);
});

test('el cambio manda incluso en llamadas partidas y al editar un argumento', () => {
  const codigo = 'logger.LogWarning("x");\nDateTime.Now;\ndecimal.Round(x);\nRun();';
  assert.deepEqual(revisar(codigo,servicio,'@@ -4 +4 @@\n-F();\n+Run();'), []);
  assert.deepEqual(revisar('decimal.Round(\n total,\n 2);',servicio,'@@ -3 +3 @@\n- mode);\n+ 2);'), [[numero,false,3]]);
  assert.deepEqual(revisar('DateTime\n .UtcNow;',servicio,'@@ -2 +2 @@\n- .MinValue;\n+ .UtcNow;'), [[fecha,false,2]]);
  assert.deepEqual(revisar('LogSent(logger,\n request.Token);',servicio,'@@ -2 +2 @@\n- id);\n+ request.Token);'), [['logs',true,2]]);
  assert.deepEqual(revisar('/* DateTime.Now */ var s = "decimal.Round(x)"; // logger.LogError(ex);'), []);
  for (const ruta of ['src/App.Infrastructure/Migrations/Old.cs','tests/App.Domain/A.cs','docs/rules/logs.md'])
    assert.deepEqual(revisar(codigo,ruta), []);
});

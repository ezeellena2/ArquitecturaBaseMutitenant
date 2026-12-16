import assert from 'node:assert/strict';
import { test } from 'node:test';
import { revisarArchivo } from './cambio.mjs';

const dominio = 'src/App.Domain/People/Person.cs';
const modelo = 'src/App.Application/Models/Accounts/Signup.cs';
const servicio = 'src/App.Application/Modules/Orders/Services/OrderService.cs';
const fiscal = 'identificacion-fiscal';
const revisar = (codigo, archivo = dominio, diff = '') =>
  revisarArchivo(archivo,codigo,diff).sort((a,b) => a.linea-b.linea).map(h => [h.tipo,h.aviso,h.linea]);

test('correo admite entradas crudas y reconoce la respuesta dentro del mismo archivo', () => {
  const texto = [
    'public record SignupRequest(string? Email);',
    'public class LookupQuery { public string SearchEmail { get; init; } }',
    'public record SignupResponse(',
    '    string? ContactEmail, Email VerifiedEmail);',
    'public class AccountRow { public required string Email { get; init; } }',
  ].join('\n');
  assert.deepEqual(revisar(texto,modelo), [['emails',false,4],['emails',false,5]]);
  assert.deepEqual(revisar(texto,'src/App.Api/Contracts/Signup.cs'), []);
  assert.deepEqual(revisar('public string NormalizedEmail => value;', 'src/App.Infrastructure/Identity/ApplicationUser.cs'),
    [['emails',false,1]]);
  for (const uso of ['private string Email { get; }', 'public static string Email => value;',
    'public string Email() => value;', 'class C(string Email) {}', 'public record R(Email Email) { void Set(string Email) {} }'])
    assert.deepEqual(revisar(uso), [], uso);
});

test('teléfono distingue propiedades, texto de entrada e identificadores externos', () => {
  assert.deepEqual(revisar('internal string? PrimaryPhoneNumber { get; }\npublic record Person(string Phone);'),
    [['telefonos',false,1],['telefonos',false,2]]);
  for (const uso of ['record R(string PhoneNumberId);', 'public PhoneNumber? ContactPhone { get; }',
    'public string Value { get; }', 'void Send(string Phone) {}'])
    assert.deepEqual(revisar(uso), [], uso);
  assert.deepEqual(revisar('record SignupRequest(string ContactPhoneNumber);',modelo), []);
  assert.deepEqual(revisar('public string? PhoneNumber { get; }','src/App.Infrastructure/Identity/User.cs'),
    [['telefonos',false,1]]);
});

test('los atajos de validación solo avisan y se respetan los valores ya normalizados', () => {
  for (const [uso,tipo] of [
    ['request.Email.Trim().ToLowerInvariant();','emails'],
    ['RuleFor(x => x.ContactEmail).EmailAddress();','emails'],
    ['Regex.IsMatch(request.Email, pattern);','emails'],
    ['Regex.IsMatch(request.ContactPhoneNumber, pattern);','telefonos'],
    ['PhoneNumber.Create(request.ContactPhoneNumber);','telefonos'],
    ['PhoneNumberUtil.GetInstance().Parse(number, country);','telefonos'],
    ['TaxId.Restore(request.Country, request.Type, request.Number);',fiscal],
  ]) assert.deepEqual(revisar(uso,servicio), [[tipo,true,1]],uso);
  for (const uso of ['EmailInput.Parse(request.Email, field);','RuleFor(x => x.Email).ValidEmail();',
    'phoneParser.Parse(country, request.Phone, PhoneUsage.Mobile);','PhoneNumber.Create(method.Value);',
    'TaxId.Create(country, type, request.Number);','TaxId.Restore(TaxCountry, TaxType, TaxNumber);'])
    assert.deepEqual(revisar(uso,servicio), [],uso);
  assert.deepEqual(revisar('PhoneNumberUtil.GetInstance();','src/App.Infrastructure/Phones/LibPhoneNumberParser.cs'), []);
});

test('fiscal frena tipos fijos, avisa sobre documentos sueltos y admite columnas de Empresa', () => {
  for (const tipo of ['AR-CUIT','AR-CUIL','AR-DNI'])
    assert.deepEqual(revisar('var type = "'+tipo+'";',servicio), [[fiscal,false,1]]);
  assert.deepEqual(revisar('record Person(string Cuit, long Dni);'), [[fiscal,true,1],[fiscal,true,1]]);
  assert.deepEqual(revisar('record Company(string TaxCountry, string TaxType, string TaxNumber);'), []);
  assert.deepEqual(revisar('record SignupRequest(string TaxId);',modelo), []);
  assert.deepEqual(revisar('var key = "ar-cuit-mod11"; // "AR-CUIT"'), []);
});

test('solo informa lo tocado, sin copiar datos personales ni interpretar ejemplos como código', () => {
  const linea = '  string Phone,';
  const texto = 'record Person(string Email,\n'+linea+'\n  string TaxId);\nvar type = "AR-DNI";';
  assert.deepEqual(revisar(texto,dominio,'@@ -2 +2 @@\n-  PhoneNumber Phone,\n+'+linea), [['telefonos',false,2]]);
  assert.deepEqual(revisar('/* public string Email { get; } */ var text = "record R(string Phone);";'), []);
  const datos = 'public string Email => "privado@example.invalid";';
  const hallazgos = revisarArchivo(dominio,datos,'');
  assert.equal(hallazgos.length,1);
  assert.ok(!JSON.stringify(hallazgos).includes('privado'));
});

test('un atributo cambiado no convierte en nueva la propiedad del record', () => {
  const texto = 'record Person(\n  [Label("a", "b")]\n  string Email, string Circuit);';
  assert.deepEqual(revisar(texto,dominio,'@@ -2 +2 @@\n-  [Label("a")]\n+  [Label("a", "b")]'), []);
  assert.deepEqual(revisar(texto), [['emails',false,3]]);
});

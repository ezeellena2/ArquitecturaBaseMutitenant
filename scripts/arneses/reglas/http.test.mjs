import assert from 'node:assert/strict';
import { test } from 'node:test';
import { revisarArchivo } from './cambio.mjs';

const api = 'src/App.Api/';
const controlador = api+'Modules/Forms/Controllers/ClientesController.cs';
const contrato = api+'Contracts/Clientes/AltaHttpRequest.cs';
const servicio = 'src/App.Application/Services/Clientes/ClienteService.cs';
const validador = 'src/App.Application/Modules/Forms/Validation/AltaRequestValidator.cs';
const revisar = (texto, archivo = controlador, diff = '') =>
  revisarArchivo(archivo, texto, diff).map(h => [h.tipo,h.aviso,h.linea]);

test('dos permisos de organización exigen constantes y advierten si se retira el atributo', () => {
  for (const texto of ['[HasAnyPermission("users.read", Permissions.Roles.Read)]',
    '[HasAnyPermissionAttribute(Permissions.Users.Read, "roles.read")]'])
    assert.deepEqual(revisar(texto), [['permisos',true,1]], texto);
  const declaracion = '[HasAnyPermission(Permissions.Users.Read, Permissions.Roles.Read)]';
  assert.deepEqual(revisar(declaracion), []);
  assert.deepEqual(revisar('[HttpGet]', controlador, '@@ -1 +0,0 @@\n-' + declaracion), [['permisos',true,1]]);
});

test('permisos detecta roles y políticas manuales, incluso si cambia solo el argumento', () => {
  for (const texto of ['[Authorize(Roles = "Admin")]', '[HttpGet, Authorize(Policy = MiPolitica)]',
    '[Authorize(AuthenticationSchemes = "Cookie", Roles = "Admin")]',
    '[Microsoft.AspNetCore.Authorization.AuthorizeAttribute("Admin")]', 'if (User.IsInRole("Admin")) return;'])
    assert.deepEqual(revisar(texto), [['permisos',false,1]], texto);
  assert.deepEqual(revisar('[Authorize(\n Policy = nameof(Policy.Read))]',
    controlador, '@@ -2 +2 @@\n- AuthenticationSchemes = cookie)]\n+ Policy = nameof(Policy.Read))]'),
    [['permisos',false,2]]);
  assert.deepEqual(revisar('[HasPermission("clientes.ver")]'), [['permisos',true,1]]);
  assert.deepEqual(revisar('[HttpGet]', controlador, '@@ -1 +0,0 @@\n-[HasCompanyPermission(Permissions.Company.Read)]'),
    [['permisos',true,1]]);
  assert.deepEqual(revisar('class X {}', controlador,
    '@@ -1,3 +0,0 @@\n-[HttpGet]\n-[HasPermission(Permissions.Read)]\n-public void Read() {}'), []);
  assert.deepEqual(revisar('[HttpPost]', controlador,
    '@@ -1,2 +1 @@\n-[HttpGet]\n-[HasPermission(Permissions.Read)]\n+[HttpPost]'), [['permisos',true,1]]);
  assert.deepEqual(revisar('[Authorize(AuthenticationSchemes = "Cookie")]'), []);
  assert.deepEqual(revisar('Run(x, Authorize(ct));'), []);
  assert.deepEqual(revisar('[Access(Access.Consumer)]\n[HasPermission(Permissions.Users.Read)]\n[HasPlatformPermission(PlatformPermissions.Read)]'), []);
  assert.deepEqual(revisar('public Task Authorize() => service.Authorize(); // [Authorize(Roles="X")]'), []);
  assert.deepEqual(revisar('class HasPermissionAttribute(string p) : AuthorizeAttribute(p);',api+'Authorization/HasPermissionAttribute.cs'), []);
});

test('validación distingue mensajes literales, recursos y validadores de la entrada HTTP', () => {
  for (const texto of ['rule.WithMessage("Inválido");','rule.WithMessage(_ => "Inválido");',
    'rule.WithMessage((x, y) => @"Inválido");'])
    assert.deepEqual(revisar(texto,validador), [['validacion',false,1]], texto);
  assert.deepEqual(revisar('rule.WithMessage(_ => ValidationTexts.Required);',validador), []);
  assert.deepEqual(revisar('await validator.ValidateAsync(request, ct);'), [['validacion',false,1]]);
  assert.deepEqual(revisar('if (!ModelState.IsValid) return;', contrato), [['validacion',false,1]]);
  assert.deepEqual(revisar('[Required] public string Name { get; set; }', contrato), [['validacion',false,1]]);
  assert.deepEqual(revisar('return await service.ValidateAsync(request,ct);'), []);
  assert.deepEqual(revisar('class X(IValidator<AltaRequest> val);',servicio), [['validacion',true,1]]);
  assert.deepEqual(revisar('var val = new AltaRequestValidator();',servicio), [['validacion',false,1]]);
  assert.deepEqual(revisar('class X(IEnumerable<IValidator<AltaRequest>> validators) : IAssistantActionPreparationSource;',servicio),
    [['capas-y-flujo',true,1]]);
  assert.deepEqual(revisar('new ReportQueryValidator(dataset);',servicio), []);
  assert.deepEqual(revisar('await validator.ValidateAsync(request,ct);',servicio), []);
});

test('errores distingue el mapeo de Result, el protocolo, estados exitosos y excepciones técnicas', () => {
  for (const texto of ['return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);',
    'return result.IsSuccess ? Ok() : BadRequest();',
    'return Conflict(result.Error);','return Problem(ex.Message);','return StatusCode(500, exception.Message);',
    'return BadRequest("Inválido");'])
    assert.deepEqual(revisar(texto), [['result-y-errores',false,1]], texto);
  assert.deepEqual(revisar('return result.IsSuccess ? StatusCode(201, result.Value) : result.ToActionResult(this);'), []);
  assert.deepEqual(revisar('return StatusCode(StatusCodes.Status304NotModified);'), []);
  assert.deepEqual(revisar('[OwnProtocol]\nreturn Forbid(ErrorProperties(x), scheme);\nreturn state is null ? NotFound() : Ok(state);'), []);
  assert.deepEqual(revisar('return BadRequest(\n  result.Error);', controlador,
    '@@ -2 +2 @@\n-  error);\n+  result.Error);'), [['result-y-errores',false,2]]);
  assert.deepEqual(revisar('throw new InvalidOperationException("Regla");',servicio), [['result-y-errores',true,1]]);
  assert.deepEqual(revisar('throw Invariant.Broken("bug"); throw; throw new ConcurrencyConflictException();\n_ => throw new Exception();',servicio), []);
  assert.deepEqual(revisar('return Error.NotFound(code, description);', 'src/App.Domain/Roles/RoleErrors.cs'), []);
});

test('el código viejo, los ejemplos en cadenas y las rutas ajenas no producen hallazgos', () => {
  const texto = '[Authorize(Roles = "Owner")]\nreturn BadRequest(result.Error);\n// otro cambio';
  assert.deepEqual(revisar(texto,controlador,'@@ -3 +3 @@\n-// antes\n+// otro cambio'), []);
  assert.deepEqual(revisar('var x = """[Authorize(Roles = "X")] return BadRequest("texto");""";'), []);
  assert.deepEqual(revisar('/* rule.WithMessage("texto"); */',validador), []);
  assert.deepEqual(revisar('return BadRequest("texto");','src/App.Infrastructure/Cliente.cs'), []);
  assert.deepEqual(revisar('return BadRequest("texto");','tests/App.Api/Controllers/AController.cs'), []);
});

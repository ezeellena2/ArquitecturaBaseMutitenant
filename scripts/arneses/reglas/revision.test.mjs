import assert from 'node:assert/strict';
import { test } from 'node:test';
import { revisarArchivo } from './cambio.mjs';

const dominio = 'src/App.Domain/Orders/Contact.cs';
const plantillas = 'src/App.Infrastructure/Modules/WhatsApp/WhatsAppTemplateCatalog.cs';
const avisos = (archivo,texto,diff='') => revisarArchivo(archivo,texto,diff).map(h=>[h.tipo,h.linea,h.aviso]);

test('la limpieza de StoredFiles pertenece al núcleo, la retención del módulo puede liberar vínculos', () => {
  const modulo = 'src/App.Infrastructure/Modules/Orders/Files.cs';
  const trabajo = 'internal sealed class OrderFileCleanupJob : IRecurringJob {}';
  assert.deepEqual(avisos(modulo,trabajo),[['archivos',1,true]]);
  assert.deepEqual(avisos(dominio,'class PendingFileDeletion : Entity {}'),[['archivos',1,true]]);
  assert.deepEqual(avisos(modulo,'class OrderRetentionJob {} // '+trabajo),[]);
  assert.deepEqual(avisos('src/App.Infrastructure/Files/Cleanup.cs',trabajo),[]);
  assert.deepEqual(avisos('src/App.Domain/Files/FileCleanup.cs','class FileCleanup : Entity {}'),[]);
  assert.deepEqual(avisos('src/ArquitecturaBaseMultitenant.Domain/Assistant/AssistantFileCleanup.cs',
    'class AssistantFileCleanup : Entity {}'),[]);
  assert.deepEqual(avisos(modulo,trabajo+'\nclass X {}','@@ -1,0 +2 @@\n+class X {}'),[]);
});

test('las propiedades de la entidad disparan avisos independientes de un país de residencia o una duración', () => {
  const entidad = 'class Contact : Entity {\npublic string? PhoneCountryCode { get; private set; }\n'+
    'public int UtcOffsetMinutes { get; private set; }\npublic string CountryCode { get; set; }\n'+
    'public int ReminderOffsetMinutes { get; set; }\npublic TimeSpan TimeZoneOffset => Compute();\n}';
  assert.deepEqual(avisos(dominio,entidad),[['telefonos',2,true],['datos-de-referencia',3,true]]);
  assert.deepEqual(avisos(dominio,entidad,'@@ -3 +3 @@\n-anterior\n+actual'),[['datos-de-referencia',3,true]]);
  assert.deepEqual(avisos(dominio,entidad,'@@ -4 +4 @@\n-anterior\n+actual'),[]);
  assert.deepEqual(avisos(dominio,entidad.replace(': Entity','')),[]);
  assert.deepEqual(avisos('src/App.Application/Models/ContactRequest.cs',entidad),[]);
});

test('avisa si cambia una firma o categoría del catálogo, sin mostrar variables ni avisar por otra clave', () => {
  const anterior = 'new("Invitation", templates.Invitation, ["Inviter", "Organization"], HasUrlButton: true),';
  const orden = anterior.replace('"Inviter", "Organization"', '"Organization", "Inviter"');
  const categoria = ': WhatsAppTemplateCategory.Utility;';
  const editar = (a,b,ruta=plantillas) => avisos(ruta,b,'@@ -1 +1 @@\n-'+a+'\n+'+b);
  assert.deepEqual(editar(anterior,orden),[['modulos',1,true]]);
  assert.deepEqual(editar(categoria,categoria.replace('Utility','Marketing')),[['modulos',1,true]]);
  assert.deepEqual(editar(anterior,anterior.replaceAll('Invitation','InvitationV2')),[]);
  assert.deepEqual(editar(anterior,anterior.replaceAll(' ', '  ')),[]);
  assert.deepEqual(editar(anterior,orden,dominio),[]);
  assert.deepEqual(editar(anterior,anterior+' // WhatsAppTemplateCategory.Utility'),[]);
  assert.deepEqual(avisos(plantillas,'// orden\n'+orden,'@@ -1 +1,2 @@\n-'+anterior+'\n+// orden\n+'+orden),
    [['modulos',2,true]]);
  assert.deepEqual(avisos(plantillas,categoria,'@@ -0,0 +1 @@\n+'+categoria),[['modulos',1,true]]);
  assert.deepEqual(avisos(plantillas,anterior),[]);
});

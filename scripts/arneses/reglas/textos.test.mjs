import assert from 'node:assert/strict';
import { test } from 'node:test';
import { mkdtemp, mkdir, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { git } from '../comun/git.mjs';
import { controlar, revisarArchivo } from './cambio.mjs';

const servicio = 'src/App.Application/Services/People/PersonService.cs';
const pedido = 'src/App.Api/Contracts/People/EditHttpRequest.cs';
const repo = 'src/App.Infrastructure/Persistence/Repositories/PersonRepository.cs';
const textos = 'textos-libres', datos = 'datos-personales', idioma = 'textos-y-traducciones';
const revisar = (codigo,archivo = servicio,diff = '') =>
  revisarArchivo(archivo,codigo,diff).map(h => [h.tipo,h.aviso,h.linea]);

test('límites escritos a mano, RawText y limpieza de texto humano', () => {
  for (const uso of ['.HasMaxLength(100)', 'MaximumLength(60)', 'Length(1, 30)', '[StringLength(500)]','[MaxLength(20)]'])
    assert.deepEqual(revisar(uso),[[textos,false,1]],uso);
  for (const uso of ['.HasMaxLength(TextLimits.Description)','TextNormalizer.CleanName(request.Name);',
    'search.Trim();','var example = "MaxLength(2)"; // Length(4)'])
    assert.deepEqual(revisar(uso),[],uso);
  assert.deepEqual(revisar('request.FirstName!.Trim();'),[[textos,true,1]]);
  assert.deepEqual(revisar('[property: RawText] string? Description',pedido),[[textos,true,1]]);
  assert.deepEqual(revisar('[property: RawText] string? Code',pedido),[]);
  assert.deepEqual(revisar('Length(\n  50);',servicio,'@@ -2 +2 @@\n-  Limit);\n+  50);'),[[textos,false,2]]);
});

test('traducciones usa los envoltorios propios y deja en paz identificadores y mensajes técnicos', () => {
  assert.deepEqual(revisar('IStringLocalizer<People> localizer;'),[[idioma,false,1]]);
  assert.deepEqual(revisar('throw new Exception("IStringLocalizer");'),[['result-y-errores',true,1]]);
  assert.deepEqual(revisar('return ValidationTexts.Required;'),[]);
});

test('baja conserva la prueba legal y la cuenta, admite limpiar metadatos y liberar contactos', () => {
  for (const uso of ['context.Users.Remove(user);','db.LegalAcceptances.RemoveRange(rows);',
    'context.Set<ApplicationUser>().Remove(user);','db.Set<LegalAcceptance>().Remove(proof);'])
    assert.deepEqual(revisar(uso,repo),[[datos,false,1]],uso);
  for (const uso of ['context.LoginMethods.Remove(method);','acceptance.ClearPersonalMetadata();',
    'group.Users.Remove(member);','bool AcceptedTerms','context.LegalAcceptances.Add(proof);'])
    assert.deepEqual(revisar(uso,repo),[],uso);
  assert.deepEqual(revisar('if (method.Value == value) return;',repo),[[datos,false,1]]);
  assert.deepEqual(revisar('if (method.Value == value) return;','src/App.Infrastructure/Identity/UserLookup.cs'),[]);
  assert.deepEqual(revisar('db.LoginMethods.AsNoTracking();','src/App.Infrastructure/Modules/Forms/Reader.cs'),[[datos,true,1]]);
  const borrado = 'database.LegalAcceptances.Where(x => x.UserId == id)\n.ExecuteDeleteAsync(ct);';
  assert.ok(revisar(borrado,repo).some(([tipo,aviso])=>tipo === datos && !aviso));
  assert.deepEqual(revisar('db.Users.Any(); db.LoginCodes.ExecuteDeleteAsync(ct);',repo),[['guardado',true,1]]);
});

test('la baja usa la transacción y alcance del llamador solo dentro del participante', () => {
  const fuente = 'class Cleanup : IAccountDeletionParticipant {\n void X(){ tenantScope.Enter(id);\n unit.ExecuteInTransactionAsync(work, policy, ct); }\n}\nclass Runner { void X(){ tenantScope.Enter(id); } }';
  assert.deepEqual(revisar(fuente),[[datos,false,2],[datos,false,3]]);
  assert.deepEqual(revisar(fuente,servicio,'@@ -5 +5 @@\n-old\n+class Runner {}'),[]);
  assert.deepEqual(revisar('class Cleanup : AccountDeletionParticipant { void X(){ db.RequireTransaction(); } }'),[]);
});

const es = 'src/App.Application/Modules/Orders/Resources/Texts.resx';
const en = es.replace('.resx','.en.resx');
const entrada = (clave,valor) => '<data name="'+clave+'" xml:space="preserve"><value>'+valor+'</value></data>';
const xml = (...filas) => ['<root>',...filas,'</root>',''].join('\n');

test('solo compara las claves tocadas contra el índice, incluso con bajas, cambios parciales y en CI', async t => {
  const dir = await mkdtemp(join(tmpdir(),'traducciones-'));
  t.after(()=>rm(dir,{recursive:true,force:true}));
  const run = (...args) => git(dir,args);
  const poner = (ruta,valor) => writeFile(join(dir,ruta),valor);
  const commit = () => run('-c','user.name=Test','-c','user.email=test@example.invalid','-c','commit.gpgsign=false','commit','-qm','fixture');
  await run('init','-q');
  await mkdir(dirname(join(dir,es)),{recursive:true});
  const vieja = entrada('Vieja','tenant');
  const original = entrada('A','Hola {name} {0:N2}');
  const ingles = entrada('A','Hi {0} {name}');
  await poner(es,xml(vieja,original));
  await poner(en,xml(ingles));
  await run('add','src');
  await commit();
  await poner(es,xml(vieja,entrada('A','Buen día {name} {0,4} {{1}} {name}')));
  await run('add',es);
  assert.deepEqual(await controlar(dir),[]);
  await poner(en,xml(entrada('A','Hi {0}')));
  await run('add',en);
  await poner(en,xml(ingles));
  const hallazgos = await controlar(dir);
  assert.equal(hallazgos.length,1);
  assert.equal(hallazgos[0].tipo,idioma);
  assert.equal(hallazgos[0].aviso,false);
  assert.match(hallazgos[0].real,/argumentos/i);
  await commit();
  assert.deepEqual(await controlar(dir,['HEAD^','HEAD']),hallazgos);
  await poner(es,xml(vieja,entrada('B','Otro')));
  await run('add',es);
  assert.deepEqual((await controlar(dir)).map(h=>h.tipo),[idioma,idioma]);
  await poner(en,xml(entrada('B','Other')));
  await run('add',en);
  assert.deepEqual(await controlar(dir),[]);
  await commit();
  await run('rm',en);
  assert.equal((await controlar(dir)).length,1);
  await run('rm',es);
  assert.deepEqual(await controlar(dir),[]);
});

test('recursos de un ticket comparan claves nuevas y distinguen texto visible, comentarios y argumentos', async () => {
  const { revisarRecursos } = await import('./recursos.mjs');
  const revisarPar = (a,b) => revisarRecursos('.',[
    {archivo:es,antes:'',despues:xml('<!-- '+entrada('X','tenant')+' -->',entrada('A',a))},
    {archivo:en,antes:'',despues:xml(entrada('A',b))},
  ]);
  assert.deepEqual(await revisarPar('Tu organización {TenantName}', 'Your organization {TenantName}'),[]);
  const errores = await revisarPar('Tu organización', 'Your tenant');
  assert.deepEqual(errores.map(h=>[h.archivo,h.linea,h.aviso]),[[en,2,false]]);
  assert.deepEqual(await revisarPar('Primera línea\n{0} {1}', '{1} {0}'),[]);
});

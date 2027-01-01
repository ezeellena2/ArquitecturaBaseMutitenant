import assert from 'node:assert/strict';
import { test } from 'node:test';
import { mkdir, mkdtemp, rm, writeFile } from 'node:fs/promises';
import { dirname, join } from 'node:path';
import { tmpdir } from 'node:os';
import { git } from '../comun/git.mjs';
import { controlar, revisarArchivo } from './cambio.mjs';

const prueba = 'tests/App.Application.UnitTests/Roles/RoleTests.cs';
const revisar = (texto,diff = '',ruta = prueba) =>
  revisarArchivo(ruta,texto,diff).map(h=>[h.tipo,h.aviso,h.linea]);

test('xUnit detecta pruebas omitidas y async void, sin aplicar reglas de producción a las pruebas', () => {
  for (const codigo of ['[Fact(Skip = "pendiente")]','[Xunit.TheoryAttribute(DisplayName = "x", Skip = Motivo)]',
    '[Fact] public async void Run() {}','using Moq;', 'global using Dobles = NSubstitute;',
    'using static FluentAssertions.AssertionExtensions;'])
    assert.deepEqual(revisar(codigo),[['tests',false,1]],codigo);
  assert.deepEqual(revisar('[Theory(\n  Skip = "privado")]\npublic void Run() {}','@@ -2 +2 @@\n-antes\n+ahora'),[['tests',false,2]]);
  assert.deepEqual(revisar('[Fact(Skip = "x")]\n// cambio','@@ -2 +2 @@\n-antes\n+ahora'),[]);
  assert.deepEqual(revisar('// using Moq;\nvar s = "[Fact(Skip = ...)]"; /* Thread.Sleep(10); */\ndb.SaveChanges();'),[]);
  assert.deepEqual(revisar('[Fact] public async Task Run() => await DoAsync(TestContext.Current.CancellationToken);'),[]);
  assert.deepEqual(revisar('[Fact(Skip = "entorno", SkipUnless = nameof(Disponible))] public void Run() {}'),[]);
  assert.deepEqual(revisar('using Moq;','','tests/App.UnitTests/Helpers/Double.cs'),[['tests',false,1]]);
  assert.deepEqual(revisar('using Moq;','','tests/App/obj/Generated.cs'),[]);
});

test('privacidad avisa por sufijos contra el JSON completo solo en líneas tocadas', () => {
  for (const codigo of ['Assert.DoesNotContain(phone[^4..], raw, StringComparison.Ordinal);',
    'Assert.DoesNotContain(taxDigits[^8..], body);',
    'Assert.DoesNotContain(secretPhone [ ^4 .. ], projection.Raw);',
    'Assert.DoesNotContain(phone[^8..], JsonSerializer.Serialize(data));'])
    assert.deepEqual(revisar(codigo),[['tests',true,1]],codigo);
  const viejo = 'Assert.DoesNotContain(phone[^4..], raw);';
  assert.deepEqual(revisar(viejo+'\n// otra cosa','@@ -2 +2 @@\n-antes\n+ahora'),[]);
  for (const codigo of ['// '+viejo, 'Assert.DoesNotContain(phone[^8..], shown);',
    'Assert.DoesNotContain(phone[^4..], displayName);','Assert.DoesNotContain(phone, raw);'])
    assert.deepEqual(revisar(codigo),[],codigo);
});

test('el reloj, la cancelación y la cuenta de consumidores avisan, sin impedir esperas cancelables o dobles de prueba', () => {
  for (const texto of ['Thread.Sleep(50);','var now = DateTime.UtcNow;','await service.RunAsync(CancellationToken.None);',
    'Assert.Equal(0u, await channel.ConsumerCountAsync("dispatch.files", ct));'])
    assert.deepEqual(revisar(texto),[['tests',true,1]]);
  assert.deepEqual(revisar('await Task.Delay(50, Ct); var clock = new FakeTimeProvider();'),[]);
  assert.deepEqual(revisar('while (await channel.ConsumerCountAsync("dispatch.files", ct) != 0) await Task.Delay(50, ct);'),[]);
  assert.deepEqual(revisar('action(CancellationToken.None);','','tests/App.UnitTests/TestDoubles/FakeWork.cs'),[]);
});

test('la liberación de archivos requiere controlar la entrega si se exige la fila intermedia', () => {
  const ruta = 'tests/App.Api.IntegrationTests/Files/ExampleTests.cs';
  const consulta = 'var file = await db.Set<StoredFile>().AsNoTracking().SingleAsync(f => f.Id == id, ct);';
  const marca = 'Assert.NotNull(file.ReleasedAtUtc);';
  const leer = (texto,diff) => revisar(texto,diff,ruta);
  for (const linea of [marca,'Assert.Equal(present, file.ReleasedAtUtc is null);'])
    assert.deepEqual(leer(consulta+'\n'+linea),[['tests',true,2]]);
  const instalar = 'SignalQueue.Install(builder, TimeSpan.Zero, typeof(DeleteStoredFiles));';
  assert.deepEqual(leer(instalar+'\n'+consulta+'\n'+marca),[]);
  assert.deepEqual(leer(instalar.replace('DeleteStoredFiles','Other')+'\n'+consulta+'\n'+marca),[['tests',true,3]]);
  assert.deepEqual(leer(consulta+'\nAssert.Null(file.ReleasedAtUtc);'),[]);
  assert.deepEqual(leer(consulta.replace('SingleAsync','SingleOrDefaultAsync')+'\n'+marca),[]);
  assert.deepEqual(leer(consulta+'\n'+marca+'\nOtro();','@@ -3 +3 @@\n-Antes();\n+Otro();'),[]);
});

async function entorno(t) {
  const dir = await mkdtemp(join(tmpdir(),'calidad-'));
  t.after(()=>rm(dir,{recursive:true,force:true}));
  const run = (...args) => git(dir,args);
  const escribir = async (ruta,texto,agregar = true) => {
    await mkdir(dirname(join(dir,ruta)),{recursive:true});
    await writeFile(join(dir,ruta),texto+'\n');
    if (agregar) await run('add','--',ruta);
  };
  const commit = () => run('-c','user.name=Prueba','-c','user.email=test@example.invalid','-c','commit.gpgsign=false','commit','-qm','Base');
  await run('init','-q');
  return {dir,run,escribir,commit};
}

const ficha = '# Ficha\n**Regla:** algo\n## Cómo se hace\n## Prohibido\n## Copiá de\n## Lo verifica\n## Detalle';
const regla = 'docs/rules/ejemplo.md';
const guia = 'docs/guides/guia.md';

test('una parte de la spec que contiene la matriz avisa si queda solo la plantilla', async t=>{
  const {dir,escribir,commit} = await entorno(t);
  const parte = 'docs/plans/formularios/soporte-parte-matriz.md';
  const texto = '# Soporte\n**Estado:** pendiente\n## Matriz por operación\n'+
    '| Operación | Permiso | Acción | Reporte | MCP | Prueba |\n|---|---|---|---|---|---|\n';
  await escribir(parte,texto+'| Ver | Leer | Consulta | Solo propios | Lectura | A |');
  await commit();
  await escribir(parte,texto);
  await escribir('docs/plans/formularios/99-cerrada.md',texto.replace('pendiente','cerrado'));
  assert.deepEqual((await controlar(dir)).map(h=>h.archivo),[parte]);
  // También vale con una columna por canal, si están todos: sin WhatsApp no dice por dónde no anda.
  const porCanal = '# Soporte\n**Estado:** pendiente\n## Matriz por operación\n'+
    '| Operación | Quién | Pantalla | Asistente | WhatsApp del empleado | MCP externo | Prueba y tarea |\n|---|---|---|---|---|---|---|\n'+
    '| Ver | Leer | La lista | Consulta | Resumen | Lectura | A · B1 |';
  await escribir(parte,porCanal);
  assert.deepEqual(await controlar(dir),[]);
  await escribir(parte,porCanal.replace('WhatsApp del empleado','Otro'));
  assert.deepEqual((await controlar(dir)).map(h=>h.archivo),[parte]);
});

test('una spec o ficha nueva necesita su matriz, también si se retira la última fila', async t=>{
  const {dir,escribir,commit} = await entorno(t);
  const spec = 'docs/plans/formularios/30-pagos.md', ficha = 'docs/features/pagos.md';
  const base = '# Pagos\n**Estado:** pendiente\n## Acciones del asistente\n';
  const resumen = '# Pagos\n## Carpetas\nÁrea\n## Lo verifica\nCaso de pago\n';
  const tabla = '| Operación | Acceso y permiso | Acción y confirmación | Lectura y reporte | MCP externo | Prueba |\n'+
    '|---|---|---|---|---|---|\n';
  const fila = '| Pagar | Empresa | Confirmar | Saldo | Excluido por alcance | Caso A |';
  await escribir(spec,base+'~~~\n'+tabla+fila+'\n~~~');
  await escribir(ficha,resumen);
  await escribir('docs/features/pagos/consulta.md','# Detalle');
  await escribir('docs/features/pagos-canales.md','# Subpágina del módulo');
  await escribir('docs/plans/formularios/30-parte-canal.md',base);
  assert.deepEqual((await controlar(dir)).map(h=>[h.archivo,h.tipo,h.aviso]),[[ficha,'modulos',true],[spec,'modulos',true]]);
  await escribir(spec,base+tabla+fila);
  await escribir(ficha,resumen+'[Matriz por operación](pagos/consulta.md)');
  assert.deepEqual(await controlar(dir),[]);
  await commit();
  await escribir(spec,base+tabla);
  await escribir(ficha,resumen.replace('## Carpetas\nÁrea\n','')+'[Matriz por operación](pagos/consulta.md)');
  const cambios = await controlar(dir);
  assert.deepEqual(cambios.map(h=>[h.archivo,h.tipo]),[[ficha,'documentacion'],[spec,'modulos']]);
  assert.match(cambios[0].real,/Carpetas/);
  await commit();
  await escribir(spec,base+tabla+'\nAclaración');
  assert.deepEqual(await controlar(dir),[]);
});

test('una ficha nueva o con criterios modificados recuerda revisar el test y el arnés del cambio', async t=>{
  const {dir,escribir,commit,run} = await entorno(t);
  const inicial = ficha.replace('## Copiá de','No repetir.\n## Copiá de');
  await escribir(regla,inicial);
  await escribir('docs/rules/README.md','# Índice');
  const altas = await controlar(dir);
  assert.deepEqual(altas.map(h=>[h.archivo,h.tipo,h.aviso]),[[regla,'tests',true]]);
  assert.match(altas[0].real,/test.*arnés.*Lo verifica/);
  await commit();
  await escribir(regla,inicial.replace('No repetir.\n',''));
  await escribir(regla,inicial,false);
  const salida = await controlar(dir);
  assert.deepEqual(salida.map(h=>[h.archivo,h.linea]),[[regla,5]]);
  await commit();
  assert.deepEqual(await controlar(dir,['HEAD^','HEAD']),salida);
  await escribir(regla,ficha.replace('## Detalle','Nueva prueba\n## Detalle'));
  assert.deepEqual(await controlar(dir),[]);
  await run('rm','-f',regla);
  assert.deepEqual(await controlar(dir),[]);
});

test('solo lo preparado, incluso si se quita una sección sin agregar líneas o hay una deuda anterior',async t=>{
  const {dir,escribir,commit} = await entorno(t);
  await escribir(regla,ficha);
  await escribir(guia,'# Guía\n[Anterior](viejo.md)');
  await escribir(prueba,'using Moq;');
  await commit();
  await escribir(regla,ficha.replace('## Prohibido\n',''));
  await escribir(regla,ficha,false);
  await escribir(guia,'# Guía\n[Anterior](viejo.md)\nTexto nuevo');
  await escribir(prueba,'using Moq;\n[Fact(Skip = "dato privado")]');
  await escribir(prueba,'// sin preparar',false);
  const salida = await controlar(dir);
  assert.deepEqual(salida.map(h=>[h.archivo,h.linea,h.tipo,h.aviso]),
    [[regla,4,'documentacion',false],[prueba,2,'tests',false]]);
  assert.doesNotMatch(JSON.stringify(salida),/dato privado/);
  await commit();
  assert.deepEqual(await controlar(dir,['HEAD^','HEAD']),salida);
});

test('el formato distingue fichas, índices, planes, documentos vivos y tareas del manual', async t=>{
  const {dir,escribir} = await entorno(t);
  await escribir(regla,ficha+'\ntexto'.repeat(54));
  await escribir('docs/rules/README.md','# Índice');
  await escribir('docs/plans/area/a.md','# Plan');
  await escribir('docs/plans/area/b.md','# Material\n**Estado:** insumo · se retira cuando se apruebe');
  await escribir('docs/manual/a/index.mdx','# Área');
  await escribir('docs/manual/a/tarea.mdx','## Para probar\n\n## Seguí con\nVer la lista.');
  await escribir('docs/manual/a/otra.mdx','## Para probar\nVerificá el resultado.');
  await escribir(guia,'# Guía\n**Estado:** en curso');
  const avisos = await controlar(dir);
  assert.deepEqual(avisos.map(h=>[h.archivo,h.aviso]),[[guia,true],['docs/manual/a/tarea.mdx',false],
    ['docs/plans/area/a.md',false],[regla,false]]);
  assert.match(avisos.at(-1).real,/60/);
});

test('el dibujo de una ficha no cuenta como renglones ni como un cambio de la regla', async t=>{
  const {dir,escribir,commit} = await entorno(t);
  const larga = ficha+'\ntexto'.repeat(60-ficha.split('\n').length);
  await escribir(regla,larga); await commit();
  const dibujo = '**Qué pasa al guardar:**\n\n```mermaid\nflowchart TD\n  A --> B\n```\n\n';
  await escribir(regla,larga.replace('## Cómo se hace',dibujo+'## Cómo se hace'));
  assert.deepEqual(await controlar(dir),[]);
});

test('los enlaces nuevos se resuelven en el índice o commit, con anclas, espacios y bloques de ejemplo',async t=>{
  const {dir,escribir,commit,run} = await entorno(t);
  const destino = 'docs/guides/otra guía.md';
  await escribir(destino,'# Otra');
  await commit();
  await escribir(guia,'# Guía\n[Otra](otra%20gu%C3%ADa.md)\n[Ver](#guía)\n[Web](https://ejemplo.com)\n~~~\n[Ejemplo](inexistente.md)\n~~~');
  assert.deepEqual(await controlar(dir),[]);
  await commit();
  await run('rm',destino);
  await escribir(destino,'# Todavía local',false);
  await escribir(guia,'# Guía\n[Otra](otra%20gu%C3%ADa.md#otra)\n[Ver](#ausente)\n[Mal](%xx.md)');
  const salida = await controlar(dir);
  assert.deepEqual(salida.map(h=>[h.linea,h.tipo,h.aviso]),[[2,'documentacion',false],[3,'documentacion',false],[4,'documentacion',false]]);
  await commit();
  await run('add',destino);
  assert.deepEqual(await controlar(dir,['HEAD^','HEAD']),salida);
});

test('los planes nuevos tienen área y las tres entradas generales siguen disponibles', async () => {
  const {revisarDocumento} = await import('./documentacion.mjs');
  const revisar = ruta=>revisarDocumento('docs/plans/'+ruta,null,'# Plan\n\n**Estado:** pendiente').salida;
  assert.ok(revisar('2026-12-20-etapa-otra.md').some(h=>!h.aviso && h.real.includes('área')));
  for (const ruta of ['README.md','plantilla.md','plan-de-desarrollo.md','soporte/plan.md'])
    assert.deepEqual(revisar(ruta),[]);
});

test('H01 acepta la adopción sobre las tablas previas y solo permite reducir candidatas sin marca', async () => {
  const { revisarDocumento } = await import('./documentacion.mjs');
  const archivo = 'docs/plans/almacenamiento/10-almacenamiento-hibrido/inventario.md';
  const fila = (tablas,familia) => '| '+tablas+' | central | Motivo | Propios |'+(familia ? ' '+familia+' |' : '');
  const anterior = fila('`tenant.A`, `tenant.B`');
  const candidata = fila('`tenant.A`, `tenant.B`','Eventos?');
  const vigente = fila('`tenant.A`','Eventos?')+'\n'+fila('`tenant.B`','Eventos');
  const evaluar = (a,b) => revisarDocumento(archivo,a,b).salida.filter(h=>h.tipo==='ciclo-de-vida');
  assert.deepEqual(evaluar(anterior,candidata),[]);
  assert.deepEqual(evaluar(candidata,vigente),[]);
  assert.equal(evaluar(vigente,candidata)[0]?.aviso,false);
  assert.match(evaluar(candidata,fila('`tenant.A`, `tenant.C`','Eventos?'))[0]?.real,/tenant\.C/);
  assert.equal(evaluar(null,candidata).length,2);
});

test('un lector nuevo sin cambio de plan pide revisar el paso 3 sin frenar un arreglo', async t => {
  const {dir,escribir,commit} = await entorno(t);
  await escribir('docs/rules/ciclo-de-vida.md',ficha);
  await commit();
  const ruta = 'src/App.Infrastructure/Persistence/Readers/EventsReader.cs';
  const evaluar = async (...args) => (await controlar(dir,...args)).filter(h=>h.tipo==='ciclo-de-vida');
  await escribir(ruta,'class EventsReader {}');
  const avisos = await evaluar();
  assert.equal(avisos.length,1);
  assert.equal(avisos[0].aviso,true);
  await commit();
  assert.deepEqual(await evaluar(['HEAD^','HEAD']),avisos);
  await escribir(ruta,'class EventsReader { /* ajuste */ }');
  assert.deepEqual(await evaluar(),[]);
});

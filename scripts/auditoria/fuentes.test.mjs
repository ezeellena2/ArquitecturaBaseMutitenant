import { test } from 'node:test';
import assert from 'node:assert/strict';
import { leerPruebas, controlesCI, entradasDe, integracion, cobertura, extraer, sumarEnsayos, vitestDe } from './fuentes.mjs';
import { zipSync, strToU8 } from 'fflate';

test('el teclado de portada complementa el primer foco sin aprobar la interfaz privada', () => {
  const id = 'A12.2';
  const inicial = {id, estado:'pendiente', esperaTeclado:true, fuente:'navegador.json'};
  const privado = {id, estado:'falla', ensayo:'teclado-privado', motivo:'Menú de cuenta'};
  const filas = [390,1440].flatMap(width=>['es-AR','en-US'].map(idioma=>({
    width,idioma,controles:8,ida:8,vuelta:8,nombres:8,foco:8,busqueda:true,menu:width===390,violaciones:0,
  })));
  const juntar = (teclado,otros=[privado])=>sumarEnsayos([inicial],[
    {id,estado:'cumple',ensayo:'teclado-portada',teclado},...otros]);
  assert.deepEqual(juntar(filas).map(c=>c.estado),['cumple','cumple','falla']);
  assert.equal(juntar(filas,[])[0].estado,'pendiente');
  const publica={id,estado:'cumple',ensayo:'teclado-portada',teclado:filas};
  assert.ok(sumarEnsayos([], [publica]).some(c=>c.estado==='pendiente'));
  assert.ok(sumarEnsayos([{...inicial,estado:'falla'}], [publica,privado]).every(c=>c.estado!=='pendiente'));
  assert.equal(juntar(filas.with(0,filas[1]))[0].estado,'pendiente');
  for(const cambio of [{foco:7},{vuelta:7},{nombres:7},{menu:false},{busqueda:false},{violaciones:1},{controles:0}])
    assert.equal(juntar(filas.with(0,{...filas[0],...cambio}))[0].estado,'pendiente');
  assert.equal(inicial.estado,'pendiente');
});

test('el ensayo de convivencia complementa solo la integración aprobada y conserva los dos orígenes', () => {
  const id = 'A07.3';
  const nombres = ['A_previous_binary_releases_the_primary_use_without_deleting_a_retained_copy',
    'An_old_version_envelope_only_wakes_its_row_and_the_turn_runs_it',
    'The_shared_permission_cache_keeps_a_code_that_only_the_next_version_knows'];
  const ci = ultimo => integracion(new Map(nombres.map((n,i)=>[n,i===2?ultimo:'Pass'])),'CI').filter(c=>c.id===id);
  const ensayo = {id,estado:'cumple',ensayo:'convivencia',fuente:'informe local',motivo:'Versión anterior sobre esquema nuevo'};
  const original = ci('Pass');
  const resultado = sumarEnsayos(original,[ensayo]);
  assert.deepEqual(resultado.map(c=>[c.estado,c.fuente]),[['cumple','CI'],['cumple','informe local']]);
  assert.ok(resultado[0].motivo.includes(nombres[0]) && !resultado[0].motivo.includes('Falta'));
  assert.equal(original[0].estado,'pendiente');
  for (const valor of ['Fail','Skip',undefined]) {
    assert.equal(sumarEnsayos(ci(valor),[ensayo])[0].estado,valor==='Fail'?'falla':'pendiente');
  }
  assert.equal(sumarEnsayos(original,[{...ensayo,ensayo:'reconexion'}])[0].estado,'pendiente');
  assert.equal(sumarEnsayos([],[ensayo])[0].estado,'pendiente');
  assert.equal(sumarEnsayos(original,[{...ensayo,estado:'falla'}])[1].estado,'falla');
  assert.deepEqual(sumarEnsayos(original,[]),original);
});

test('cuenta resultados reales, conserva fallos repetidos y no aprueba una clase salteada', () => {
  const nombre = 'Second_edit_with_stale_xmin_returns_conflict_without_overwriting_first';
  const resultados = leerPruebas(['<test name="Demo.'+nombre+'" result="Pass" /><test name="Demo.'+nombre+'" result="Fail" /><test name="Demo.Otro" result="Skip"/>']);
  assert.equal(resultados.get(nombre),'Fail');
  assert.equal(integracion(resultados,'CI').some(c=>c.id==='A09.1' && c.estado==='cumple'),false);
  assert.equal(integracion(resultados,'CI').find(c=>c.id==='A03.1').estado,'falla');
  assert.equal(integracion(new Map([['Otro','Skip']]),'CI').some(c=>c.estado==='falla'),false);
});

test('solo puntúa los pasos ejecutados y el contrato de los dos commits verificados', () => {
  const f = { pasos: { 'Verificar contratos generados':'success', 'Compilar':'success','Verificar lint':'skipped' }, fuente:'CI' };
  const b = { pasos: {}, fuente:'CI' };
  assert.equal(controlesCI(b,f).some(c=>c.id==='A02.1'||c.id==='A02.4'),false);
  assert.ok(controlesCI(b,{...f,pareja:true}).some(c=>c.id==='A02.4'));
  assert.ok(controlesCI(b,{...f,pareja:true,obsoleto:'validation.ts',pasos:{'Verificar contratos generados':'failure'}})
    .some(c=>c.id==='A02.4' && c.estado==='falla'));
});

test('suma Vitest entre los trabajos y no inventa un total si falta uno', () => {
  const parte = (archivos,casos)=>'2026-12-24T07:00:00Z  \x1B[2m Test Files \x1B[22m '+archivos+'\n2026-12-24T07:00:00Z       Tests  '+casos+'\n';
  assert.deepEqual(vitestDe([parte('10 passed (10)','80 passed (80)'),parte('1 failed | 9 passed (10)','2 failed | 70 passed (72)')]),{fallos:2,aprobados:150,total:152});
  assert.equal(vitestDe([parte('10 passed (10)','80 passed (80)'),'se cortó']),undefined);
  assert.equal(vitestDe([]),undefined);
  assert.deepEqual(entradasDe('2026-12-24T07:00:00Z bien  Ingreso: 120.5 kB de 130 kB\n'),[{nombre:'Ingreso',kb:120.5,tope:130}]);
});

test('la arquitectura cuenta desde su trabajo propio', () => {
  const back = {pasos:{'Probar la arquitectura':'success',Compilar:'success'},arquitectura:true,fuente:'u'};
  assert.ok(controlesCI(back,{pasos:{}}).some(c=>c.id==='A01.2' && c.estado==='cumple'));
  assert.ok(controlesCI({...back,pasos:{'Probar la arquitectura':'failure'}},{pasos:{}}).some(c=>c.id==='A03.1' && c.estado==='falla'));
});

test('lee los informes de todas las partes de la integración y nada más', () => {
  const zip = zipSync({'integracion-1.xml':strToU8('uno'),'integracion-12.xml':strToU8('doce'),
    'integracion.xml':strToU8('sin parte'),'../integracion-2.xml':strToU8('otra ruta')});
  assert.deepEqual(extraer(zip,'integracion'),['uno','doce']);
});

test('cobertura exige un informe con totales válidos y no extrae rutas de un zip', () => {
  const zip = zipSync({'coverage-summary.json':strToU8('{"total":{"lines":{"covered":3,"total":4}}}'),'../cosa':strToU8('otro')});
  const archivos = extraer(zip,'cobertura-front');
  assert.equal(archivos.length,1);
  assert.equal(cobertura([],archivos)[0].cubiertas,3);
  assert.throws(()=>cobertura([],['{"total":{"lines":{"covered":8,"total":4}}}']));
});

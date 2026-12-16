import { test } from 'node:test';
import assert from 'node:assert/strict';
import { leerPruebas, controlesCI, integracion, cobertura, extraer } from './fuentes.mjs';
import { zipSync, strToU8 } from 'fflate';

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

test('cobertura exige un informe con totales válidos y no extrae rutas de un zip', () => {
  const zip = zipSync({'coverage-summary.json':strToU8('{"total":{"lines":{"covered":3,"total":4}}}'),'../cosa':strToU8('otro')});
  const archivos = extraer(zip,'cobertura-front');
  assert.equal(archivos.length,1);
  assert.equal(cobertura([],archivos)[0].cubiertas,3);
  assert.throws(()=>cobertura([],['{"total":{"lines":{"covered":8,"total":4}}}']));
});

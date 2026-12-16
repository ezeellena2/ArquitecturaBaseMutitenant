import test from 'node:test';
import assert from 'node:assert/strict';
import { html, csv, markdown, pendientesCsv } from './informe.mjs';
import { evaluar } from './motor.mjs';

test('exporta las metas del perfil aunque falten mediciones y protege la lista de pendientes',()=>{
  const r=evaluar({},[{id:'A12.4',estado:'pendiente',motivo:'Datos parciales',fuente:'muestra',
    siguiente:'=prueba',valores:{filtroMs:610}}]);
  const pendientes=pendientesCsv(r);
  assert.match(pendientes,/"'=prueba"/);
  assert.match(pendientes,/A12.4/);
  assert.match(markdown(r),/Operadores simultáneos/);
  assert.match(markdown(r),/Filtrar p95 · 610 · meta ≤ 750 ms/);
});

test('el informe local escapa texto activo y neutraliza fórmulas en CSV', () => {
  const datos={hallazgos:[{id:'A01.1',motivo:'=2+2',propuesta:'</script><img onerror=x>'}]};
  assert.doesNotMatch(html(datos),/<img onerror=x>/);
  assert.match(csv(datos),/"'=2\+2"/);
});

test('el resumen conserva las mediciones sin umbral y las separa de los fallos',()=>{
  const salida=markdown({corte:{},areas:[],total:{revisados:1,evaluados:0,aplicables:1},hallazgos:[],
    medidas:[{titulo:'Laboratorio',filas:[{nombre:'Memoria',valor:'23 MiB',detalle:'Portada'}]}],
    controles:[{id:'A12.4',estado:'pendiente',nombre:'Memoria',tickets:['KAN-12'],
      pruebas:[{motivo:'Falta acordar el límite.',siguiente:'Definir el presupuesto.'}]}]});
  assert.match(salida,/1 de 1 revisados/);
  assert.match(salida,/Definir el presupuesto/);
  assert.match(salida,/KAN-12/);
  assert.match(csv({hallazgos:[{tickets:['KAN-12','KAN-13']}]}),/KAN-12.*KAN-13/);
  assert.match(salida,/Memoria · 23 MiB/);
  assert.match(salida,/A12.4 · Memoria/);
  assert.match(salida,/Falta acordar el límite/);
});

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { metas, perfiles } from '../carga/escenarios/logica.js';
import { seccion } from '../carga/lib/informe.mjs';
import { integracion, controlesCI } from './fuentes.mjs';
import { carga, navegador, comprobarActualizacion } from './mediciones.mjs';

test('una caída de red no elimina mediciones que ya llegaron al tablero',()=>{
  const previo={partes:4,indicadores:[{proyecto:'Domain'}],casos:[{id:'A12.1',estado:'cumple'}]};
  assert.doesNotThrow(()=>comprobarActualizacion(previo,previo));
  for (const cambio of [{partes:3},{indicadores:[{proyecto:'Front'}]},{casos:[]},
    {casos:[{id:'A12.1',estado:'pendiente'}]}])
    assert.throws(()=>comprobarActualizacion(previo,{...previo,...cambio}));
  assert.doesNotThrow(()=>comprobarActualizacion(previo,{...previo,casos:[{id:'A12.1',estado:'falla'}]}));
});

test('las muestras de laboratorio no aprueban el recorrido ni inventan topes de memoria',()=>{
  const muestra={width:390,idioma:'es-AR',tiempos:[120,50,60,180,95],memoria:[123,142,154,143,120],
    desborde:false,foco:true,violaciones:[],revisar:1,aprobadas:42};
  const datos={chrome:'1',axe:'1',muestras:[muestra]};
  assert.ok(navegador(datos).casos.every(c=>c.estado==='pendiente'));
  assert.match(navegador(datos).medidas[0].valor,/95 ms/);
  assert.throws(()=>navegador({...datos,muestras:[{...muestra,memoria:[null]}]}));
});

const informe = Object.keys(perfiles).map(nombre=>{
  const metrics = Object.fromEntries(Object.entries(metas(nombre)).map(([m,[cond]])=>
    [m,{thresholds:{[cond]:{ok:true}}}]));
  metrics.http_reqs={values:{count:10,rate:1}};
  metrics.http_req_duration={values:{'p(95)':123}};
  return seccion(nombre,{metrics},null,0).texto;
}).join('\n');

test('k6 requiere todos los escenarios del control, las condiciones exactas y muestras',()=>{
  assert.deepEqual(carga(informe).casos.map(c=>c.estado),['cumple','cumple','cumple','pendiente']);
  for (const texto of [informe.replace('800','801'),informe+informe,
    informe.replace('10 pedidos','0 pedidos'),informe.replace('## bandeja','## otro'),
    informe.replace('## bandeja','## bandeja\n- k6 terminó con el código 1')])
    assert.equal(carga(texto).casos[0].estado,'pendiente');
  const rojo=carga(informe.replace(/(org:chica.*)verde/,'$1rojo'));
  assert.equal(rojo.casos[2].estado,'falla');
  assert.equal(rojo.casos[1].estado,'cumple');
  assert.equal(rojo.medidas.length,5);
});

test('tamaño exige las tres entradas medidas y CI exitoso',()=>{
  const filas = tamano=>controlesCI({pasos:{}},{pasos:{},tamano,fuenteTamano:'CI',
    entradas:['Portada pública','Ingreso','App de la organización'].map(nombre=>({nombre,kb:320,tope:410}))});
  assert.ok(filas('success').some(c=>c.id==='A12.1'));
  assert.equal(filas('cancelled').length,0);
});

test('un caso faltante queda pendiente y un fallo queda asociado al control',()=>{
  const m = new Map([['The_model_has_no_changes_outside_the_snapshot','Skip']]);
  const caso=()=>integracion(m,'CI').find(c=>c.id==='A07.1');
  assert.equal(caso().estado,'pendiente');
  m.set([...m.keys()][0],'Fail');
  assert.equal(caso().estado,'falla');
});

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

test('A12.3 exige las cuatro combinaciones por recorrido y la relectura de la edición',()=>{
  const muestras=[390,1440].flatMap(width=>['es-AR','en-US'].map(idioma=>({
    width,idioma,tiempos:Array(5).fill(20),memoria:Array(5).fill(100),desborde:false,
    foco:true,violaciones:[],revisar:0,aprobadas:20,
  })));
  const datos={chrome:'1',axe:'1',muestras};
  const consultas=['directorio','mensajes','catalogos','organizaciones','avisos','reporte','integraciones','formularios'];
  const matriz=muestras.flatMap(({width,idioma})=>{
    const base={width,idioma,lang:idioma.slice(0,2),desborde:false,completo:true};
    return [...consultas.map(flujo=>({...base,flujo})),
      {...base,flujo:'edicion',http:200,lectura:200,persistido:true,api:true}];
  });
  const estado=(filas,portada=datos)=>navegador(portada,filas).casos.find(c=>c.id==='A12.3').estado;
  const teclado=filas=>navegador({...datos,muestras:filas}).casos.find(c=>c.id==='A12.2').esperaTeclado;
  assert.equal(teclado(muestras),true);
  for (const cambio of [{foco:false},{violaciones:['label']},muestras[1]])
    assert.ok(!teclado(muestras.with(0,{...muestras[0],...cambio})));
  assert.equal(estado(matriz),'cumple');
  assert.equal(estado(matriz.slice(1)),'pendiente');
  assert.equal(estado(matriz.with(0,matriz[1])),'pendiente');
  assert.equal(estado(matriz,{...datos,muestras:muestras.slice(1)}),'pendiente');
  for(const cambio of [{persistido:false},{api:false},{lectura:500},{http:409},{lang:'es'},
    {desborde:true},{completo:false},{idioma:'en-GB'}])
    assert.equal(estado(matriz.with(-1,{...matriz.at(-1),...cambio})),'pendiente');
  assert.deepEqual(navegador(datos,matriz).casos.map(c=>c.estado),['pendiente','cumple','pendiente']);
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

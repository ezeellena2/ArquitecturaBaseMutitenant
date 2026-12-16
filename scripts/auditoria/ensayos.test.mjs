import test from 'node:test';
import assert from 'node:assert/strict';
import { alertaLocal, medirCiclos, medirCarga, incorporarSeries } from './ensayos.mjs';

test('ventana, escalamiento, recepción y recuperación se comprueban sin avisar afuera',async()=>{
  const salida=await alertaLocal();
  assert.equal(salida.eventos.length,26);
  assert.ok(salida.eventos.every(e=>e.recibido && e.procedimiento));
  assert.equal(salida.valores.procedimiento,true);
  assert.ok(salida.valores.entregaMs>=0);
});

test('ciclos descarta calentamiento y exige 20 repeticiones sin duplicar series',()=>{
  const fila={id:'frm-catalogos-todos',width:390,locale:'es-AR',completo:true,errors:[],unmocked:[],
    estados:Array.from({length:21},(_,it)=>({it,filtrar:it===0?5000:it,volver:800,desdeEscritura:200,
      js:1048576+it,dom:20,jsEventListeners:8}))};
  const {valores}=medirCiclos([fila]);
  assert.equal(valores.series,1);
  assert.equal(valores.filtroMs,19);
  assert.equal(valores.estable,false);
  assert.throws(()=>medirCiclos([fila,fila]));
  assert.throws(()=>medirCiclos([{...fila,estados:fila.estados.slice(1)}]));
  assert.throws(()=>medirCiclos([{...fila,completo:false}]));
});
test('las conexiones sin actividad cuentan como cero, una serie corta o incompleta no vale',()=>{
  const prueba={limits:{app:4,cache:1,messaging:4,jobs:2,health:1},intervalMs:500,
    probe:{open:[1,12],sql:[45],errors:0,timeouts:0,elapsed:61,cpu:30},
    samples:Array.from({length:121},(_,i)=>({t:i/2,pools:i===120?{}:{app:{busy:3}}}))};
  const r=medirCarga(prueba);
  assert.equal(r.minutoPct,75);
  assert.equal(r.esperaMs,12);
  assert.throws(()=>medirCarga({...prueba,samples:prueba.samples.slice(0,5)}));
  assert.throws(()=>medirCarga({...prueba,probe:{...prueba.probe,sql:[]}}));
  const c={id:'A11.4',serie:true,valores:{libres:2,sqlMs:0}};
  const corte={back:'b',front:'f',horizonte:'Hoy',perfil:'p',catalogo:'c'};
  const cargar=()=>({...corte,muestreo:prueba});
  const [resultado]=incorporarSeries(corte,[c],cargar);
  assert.equal(resultado.valores.libres,2);
  assert.equal(resultado.valores.sqlMs,45);
  assert.throws(()=>incorporarSeries({...corte,front:'otro'},[c],cargar));
  assert.throws(()=>incorporarSeries(corte,[{...c,id:'A04.2'}],cargar));
});

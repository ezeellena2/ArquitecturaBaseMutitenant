import test from 'node:test';
import assert from 'node:assert/strict';
import { evaluar, comparar } from './motor.mjs';
import { contrastar, nivelAlerta, plazoHoras, presupuesto } from './limites.mjs';

const ejemplos = {
  'A04.2':{backPct:100,frontPct:100,revisadasPct:100,defectos:0},
  'A04.3':{inventarioPct:100,clasificadosPct:100,avisos:[]},
  'A04.4':{identificadasPct:100,desconocidas:0,sinAutorizar:0,revision:true},
  'A11.4':{planes:true,mediaPct:70,minutoPct:85,esperaMs:50,sqlMs:100,agotamientos:0,libres:2},
  'A12.4':{filtroMs:750,retornoMs:1000,teclaMs:250,crecimientoMiB:5,heapMiB:25,estable:true,series:12},
  'A15.4':{recuperacionMs:3600000,perdidaMs:300000,perdidasReplica:0,consistente:true},
  'A16.3':{errores:true,cola:true,saturacion:true,disponibilidad:true,procedimiento:true,entregaMs:120000},
  'A16.4':{mensualUsd:150,librePct:30,operadores:50,erroresPct:0.99,costoMilUsd:0.12,variables:true}
};
test('los ocho controles requieren el conjunto de evidencia y aceptan los bordes inclusivos',()=>{
  for(const [id,datos] of Object.entries(ejemplos)){
    assert.equal(contrastar(id,datos).estado,'cumple',id);
    for(const clave of Object.keys(datos))
      assert.equal(contrastar(id,{...datos,[clave]:null}).estado,'pendiente',id+' '+clave);
  }
  assert.equal(contrastar('A16.4',{erroresPct:1}).estado,'falla');
  assert.equal(contrastar('A12.4',{crecimientoMiB:-1}).estado,'pendiente');
  assert.equal(contrastar('A11.4',{esperaMs:50.001}).estado,'falla');
  assert.equal(contrastar('A15.4',{perdidasReplica:1}).estado,'falla');
  assert.equal(contrastar('A04.4',{revision:false}).estado,'falla');
  for(const valor of ['30',-1,NaN,Infinity,101])assert.throws(()=>contrastar('A11.4',{mediaPct:valor}));
  assert.throws(()=>contrastar('A12.4',{tiempo:1}));
});
test('un aviso abierto falla aunque esté en plazo y una corrección tardía queda señalada',()=>{
  assert.deepEqual(Object.values(plazoHoras),[24,168,720,2160]);
  const datos=ejemplos['A04.3'];
  const medir=(horas,tratado)=>contrastar('A04.3',{...datos,avisos:[{gravedad:'Alta',horas,tratado}]}).estado;
  assert.equal(medir(168,true),'cumple');
  assert.equal(medir(2,false),'falla');
  assert.equal(medir(169,true),'falla');
  assert.throws(()=>contrastar('A04.3',{avisos:[{}]}));
});
test('las alertas consideran nivel, duración, ventana de fallidos y presupuesto',()=>{
  assert.equal(nivelAlerta('cpu',90,299),'normal');
  assert.equal(nivelAlerta('cpu',90,300),'crítico');
  assert.equal(nivelAlerta('memoria',75,300),'advertencia');
  assert.equal(nivelAlerta('conexiones',85,60),'crítico');
  assert.equal(nivelAlerta('errores',5,300),'crítico');
  assert.equal(nivelAlerta('redis',75,0),'advertencia');
  assert.equal(nivelAlerta('cola',120,0),'crítico');
  assert.equal(nivelAlerta('fallidos5m',5,0),'crítico');
  assert.equal(nivelAlerta('caida',1,59),'normal');
  assert.equal(nivelAlerta('caida',1,60),'crítico');
  assert.equal(nivelAlerta('gasto',120,0),'advertencia');
  assert.equal(nivelAlerta('gasto',150,0),'crítico');
  assert.equal(presupuesto.ideal,100);
});
test('la medición reemplaza solo la espera automática y respeta el fallo independiente y el historial',()=>{
  const p={id:'A11.4',motivo:'Carga',fuente:'b1ms.json',estado:'pendiente'};
  const real={...p,valores:ejemplos[p.id],siguiente:'Contrastar'};
  const casos=[{...p,esperaPerfil:true},real];
  const informe=evaluar({},casos);
  assert.equal(informe.total.cumplen,1);
  assert.equal(evaluar({},[...casos,p]).total.evaluados,0);
  assert.equal(evaluar({},[...casos,{...p,estado:'falla'}]).total.cumplen,0);
  assert.equal(comparar(informe,{...informe,perfilLimites:null})[10],null);
  assert.equal(comparar(informe,informe)[10],0);
});

test('no acepta aprobación sin valores y conserva el panel de límites en un corte vacío',()=>{
  const p={id:'A16.4',estado:'cumple',motivo:'Estimación',fuente:'ejemplo'};
  assert.throws(()=>evaluar({},[p]),/valores/);
  const control=evaluar({},[]).controles.find(c=>c.id===p.id);
  assert.equal(control.criterios.length,6);
  assert.equal(control.revisado,false);
  assert.equal(contrastar('A12.4',{...ejemplos['A12.4'],series:11}).estado,'pendiente');
});

test('el tablero muestra magnitudes legibles sin esconder un exceso pequeño',()=>{
  const {criterios}=contrastar('A11.4',{mediaPct:0.123456,sqlMs:100.001});
  assert.equal(criterios.find(c=>c.nombre==='Ocupación media').valor,'0,12');
  assert.equal(criterios.find(c=>c.nombre==='SQL interactivo p95').valor,'100,001');
});

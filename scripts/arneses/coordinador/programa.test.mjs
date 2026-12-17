import assert from 'node:assert/strict';
import { test } from 'node:test';
import { incidencia } from './fixtures/corte.mjs';
import { preparar, ordenar } from './cola.mjs';
import { evaluar, programa, porPlan, comprobarPlan } from './programa.mjs';

test('rechaza un plan desconocido o bloqueado y conserva las trece claves exactas',()=>{
  assert.throws(()=>comprobarPlan('inexistente.md'),/sin registrar/);
  assert.throws(()=>comprobarPlan('2026-12-16-etapa-soporte.md'),/S1 espera N12/);
  assert.throws(()=>comprobarPlan('2026-12-16-etapa-n0-cimientos.md'),/E10, MS/);
  assert.equal(programa.filter(f=>/^N\d+$/.test(f.id)).length,13);
  assert.equal(porPlan('2026-12-15-etapa-n1-bandeja.md').id,'N1');
});

test('el grafo conserva las ramas de Avisos y la dependencia de Soporte sin inventar un orden total', () => {
  const filas = evaluar(programa);
  const fila = id => filas.find(f => f.id === id);
  assert.deepEqual(fila('N11').requiere, ['N4','N6','N8']);
  assert.deepEqual(fila('N12').requiere, ['N9','N10','N11']);
  assert.deepEqual(fila('S1').faltan, ['N12']);
  assert.deepEqual(fila('N0').faltan, ['E10','MS']);
  assert.equal(porPlan('docs/plans/2026-12-16-etapa-soporte.md').id,'S1');
  assert.equal(porPlan('2026-12-15-etapa-n10-fuentes-externas.md').id,'N10');
  assert.ok(!fila('SQL-K0').requiere.includes('MCP-CLIENTE'));
  assert.ok(fila('COBRO').faltan.includes('FACTURA'));
  assert.ok(fila('AZURE').faltan.includes('COSTOS'));
  assert.ok(!fila('MS-PRUEBA').requiere.includes('FACTURA'));
  assert.ok(!fila('H01').requiere.includes('AZURE'));
});

test('ni código listo ni diseño aprobado habilitan la entrega siguiente', () => {
  const a={id:'A',estado:'código listo',requiere:[]};
  const b={id:'B',estado:'pendiente',requiere:['A']};
  assert.deepEqual(evaluar([a,b])[1].faltan,['A']);
  assert.deepEqual(evaluar([{...a,estado:'verificada'},b])[1].faltan,[]);
  assert.throws(()=>evaluar([a,a]),/repetid/i);
  assert.throws(()=>evaluar([b]),/desconocid/i);
  assert.throws(()=>evaluar([{...a,requiere:['B']},b]),/ciclo/i);
});

test('sin bloqueo en Jira, un pedido de soporte igual espera al Centro',()=>{
  const r=ordenar(preparar([incidencia(811),incidencia(773)],[]));
  assert.deepEqual(r.listos.map(t=>t.key),['KAN-773']);
  assert.deepEqual(r.todos.find(t=>t.key==='KAN-811').etapas,['N12']);
});

test('las nuevas asignaciones exigen tres cierres y conservan los requisitos técnicos del programa',()=>{
  const porId=new Map(evaluar(programa).map(f=>[f.id,f]));
  assert.deepEqual(porId.get('ASIGNAR')?.requiere,['REV-AUD','RABBIT','ARNESES']);
  assert.deepEqual(porId.get('RABBIT').requiere,['J3','R3']);
  assert.equal(porId.get('RABBIT').estado,'verificada');
  for (const id of ['J1','J2','J3','R3','RABBIT']) assert.deepEqual(porId.get(id).faltan,[],id);
  assert.ok(porId.get('319').requiere.includes('J3'));
  assert.ok(!porId.get('R1').requiere.includes('I2'));
  assert.ok(porId.get('RETIRO-BD').requiere.includes('I2'));
  assert.equal(porId.get('V3B').estado,'verificada');
  assert.ok(porId.has('V3C') && porId.has('MINT') && porId.has('IA-DAB'));
  assert.ok(!porId.get('IA-ROUTER').requiere.includes('SQL-K0'));
});

test('la decisión 313 exige verificar E12 y la revisión externa al cerrar, no al iniciar KAN-274',()=>{
  const filas=evaluar(programa);
  const inicio=filas.find(f=>f.tickets.includes('KAN-274'));
  const cierre=filas.find(f=>f.id==='INTEGRAL');
  assert.ok(inicio.requiere.includes('RABBIT'));
  assert.deepEqual(inicio.faltan,['REV-AUD']);
  for (const id of [inicio.id,'E12','EXTERNA','ACCIONES','COSTURAS']) assert.ok(cierre.requiere.includes(id));
  assert.ok(filas.find(f=>f.id==='H01').faltan.includes(cierre.id));
});

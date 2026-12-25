import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { incidencia } from './fixtures/corte.mjs';
import { preparar, ordenar } from './cola.mjs';
import { evaluar, programa, porPlan, porSpec, comprobarPlan, declaraciones, pausa } from './programa.mjs';
import { flujo } from './ticket.mjs';

test('rechaza un plan desconocido o bloqueado y conserva las trece claves exactas',()=>{
  assert.throws(()=>comprobarPlan('inexistente.md'),/sin registrar/);
  assert.throws(()=>comprobarPlan('2026-12-16-etapa-soporte.md'),/S1 espera N12/);
  assert.throws(()=>comprobarPlan('2026-12-16-etapa-n0-cimientos.md'),/E10, MS/);
  assert.equal(programa.filter(f=>/^N\d+$/.test(f.id)).length,13);
  assert.equal(porPlan('2026-12-15-etapa-n1-bandeja.md').id,'N1');
});

test('323 espera el control de emergencia de WhatsApp y SQL no depende del laboratorio de IA', () => {
  const emergencia = programa.find(f => f.tickets.includes('KAN-497'));
  assert.ok(emergencia);
  const faltan = estado => evaluar(programa.map(f => f === emergencia ? { ...f, estado } : f))
    .find(f => f.id === '323').faltan;
  assert.ok(faltan('código listo').includes(emergencia.id));
  assert.ok(!faltan('verificada').includes(emergencia.id));
  assert.ok(!programa.find(f => f.id === 'SQL-K1').requiere.includes('IA-DAB'));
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
  assert.deepEqual(porId.get('REV-AUD').requiere,['AUD']);
  assert.deepEqual(porId.get('ASIGNAR').faltan,[]);
  assert.deepEqual(pausa,[]);
  assert.deepEqual(porId.get('RABBIT').requiere,['J3','R3']);
  assert.equal(porId.get('RABBIT').estado,'verificada');
  for (const id of ['J1','J2','J3','R3','RABBIT']) assert.deepEqual(porId.get(id).faltan,[],id);
  assert.ok(porId.get('JP0').requiere.includes('J3'));
  assert.ok(!porId.get('R1').requiere.includes('I2'));
  assert.ok(porId.get('RETIRO-BD').requiere.includes('I2'));
  assert.equal(porId.get('V3B').estado,'verificada');
  assert.ok(porId.has('V3C') && porId.has('MINT') && porId.has('IA-DAB'));
  assert.ok(!porId.get('IA-ROUTER').requiere.includes('SQL-K0'));
});

for (const [id,ticket,requisitos,siguientes] of [
  ['324','KAN-664',['T22','RABBIT'],['OPENAI','321']],
  ['ENVIO','KAN-667',['RABBIT'],['321']],
]) {
  test(id+' verificada deja de bloquear sus entregas sin adelantar Catálogos',()=>{
    const entrega=programa.find(f=>f.id===id);
    assert.deepEqual(entrega.tickets,[ticket]);
    assert.deepEqual(entrega.requiere,requisitos);
    assert.equal(entrega.estado,'verificada');
    const pendientes=programa.map(f=>f.id==='320' ? {...f,estado:'pendiente'} : f);
    const actual=evaluar(pendientes);
    const sinEntrega=evaluar(pendientes.map(f=>f.id===id ? {...f,estado:'código listo'} : f));
    for (const siguiente of siguientes) {
      assert.deepEqual(actual.find(f=>f.id===siguiente).faltan,['320']);
      assert.deepEqual(sinEntrega.find(f=>f.id===siguiente).faltan,[id,'320']);
    }
  });
}

for (const falta of ['REV-AUD','RABBIT','ARNESES']) {
  test('sin '+falta+' se frenan el inicio y la devolución antes de reservar',async ()=>{
    const filas=evaluar(programa.map(f=>{
      if (f.id===falta) return {...f,estado:'en curso'};
      if (falta==='RABBIT' && ['324','ENVIO'].includes(f.id)) return {...f,estado:'pendiente'};
      return f;
    }));
    const pendientes=filas.find(f=>f.id==='ASIGNAR').faltan;
    assert.deepEqual(pendientes,[falta]);
    const inicio=filas.find(f=>f.tickets.includes('KAN-274'));
    assert.deepEqual(inicio.faltan,falta==='ARNESES' ? [] : [falta]);
    // La pausa debe actuar antes de consultar siquiera el directorio de reservas.
    const ruta='back/docs/guia.md';
    for (const args of [[ruta],['--devolucion=1'],['--retomar=back/0123456789','--motivo=Falta la guía',ruta]]) {
      await assert.rejects(flujo({},['iniciar','KAN-90001',...args],undefined,pendientes),
        new RegExp('No iniciar .*pausa .*faltan '+falta));
    }
  });
}

test('319 permite planificar ahora, programar en paralelo tras K1 y probar en destino solo en I1',()=>{
  const porId=new Map(evaluar(programa).map(f=>[f.id,f]));
  const requiere=id=>porId.get(id).requiere;
  assert.deepEqual(requiere('JP0'),['T22','J3']);
  assert.deepEqual(porId.get('JP0').faltan,[]);
  assert.deepEqual(requiere('JP1'),['JP0']);
  assert.deepEqual(requiere('JP2'),['JP1','K1']);
  assert.ok(requiere('K1').includes('H01'));
  assert.deepEqual(requiere('JP3'),['JP2']);
  assert.deepEqual(requiere('JP4'),['JP3']);
  assert.deepEqual(requiere('JP5'),['JP2']);
  assert.deepEqual(requiere('JP6'),['JP4','JP5']);
  assert.deepEqual(requiere('JP7'),['JP6']);
  assert.deepEqual(requiere('319'),['JP7','CONTINUIDAD']);
  assert.ok(requiere('I1').includes('319') && requiere('I1').includes('AZURE'));
  assert.ok(!requiere('ASIGNAR').includes('319'));
});

test('el plan de jobs usa la spec compartida de T22 y no adelanta la implementación',()=>{
  const ruta='docs/plans/trabajos-de-fondo/10-tareas-de-plataforma/plan.md';
  assert.equal(porPlan(ruta)?.id,'JP2');
  const spec=programa.find(f=>f.id==='T22').spec;
  const leer=nombre=>readFileSync(new URL('../../../'+nombre,import.meta.url),'utf8');
  const plan=leer(ruta);
  assert.ok(declaraciones(plan,spec,ruta).propias);
  assert.match(leer('docs/plans/traspasos/22/spec.md'),/319 · E10/);
  for(const id of programa.filter(f=>/^JP\d+$/.test(f.id)).map(f=>f.id)) assert.ok(plan.includes(id),id);
  assert.throws(()=>comprobarPlan(ruta),/JP2 espera JP1, K1/);
});

test('la decisión 313 exige verificar E12 y la revisión externa al cerrar, no al iniciar KAN-274',()=>{
  const filas=evaluar(programa);
  const inicio=filas.find(f=>f.tickets.includes('KAN-274'));
  const cierre=filas.find(f=>f.id==='INTEGRAL');
  assert.equal(inicio.id,'PASADA');
  assert.deepEqual(inicio.requiere,['E25','RABBIT','REV-AUD']);
  assert.deepEqual(inicio.faltan,[]);
  assert.deepEqual(ordenar(preparar([incidencia(274)],[])).listos.map(t=>t.key),['KAN-274']);
  assert.deepEqual(cierre.requiere,[inicio.id,'E12','ACCIONES','COSTURAS','EXTERNA','TRABAJOS']);
  assert.deepEqual(cierre.faltan,cierre.requiere);
  assert.deepEqual(filas.find(f=>f.id==='H01').faltan,[cierre.id]);
  assert.deepEqual(filas.find(f=>f.id==='S1').faltan,['N12']);
});

// V7B a V7G cerraron con el código integrado y sus planes se retiraron. Se controla lo que el registro sigue diciendo.
const rediseno = {
  V7B: { carpeta: 'v7b-usuarios', requiere: ['BASE12', 'V7A'] },
  V7C: { carpeta: 'v7c-accesos', requiere: ['V7B-INTEGRADO'] },
  V7D: { carpeta: 'v7d-inicio-configuracion', requiere: ['V7C-INTEGRADO'] },
  V7E: { carpeta: 'v7e-identidad-cuenta', requiere: ['V7D-INTEGRADO'] },
  V7F: { carpeta: 'v7f-comunicaciones', requiere: ['V7E-INTEGRADO'] },
  V7G: { carpeta: 'v7g-formularios', requiere: ['V7E-INTEGRADO'] },
};

test('V7B a V7G quedan con el código listo, sin dar por hecha la verificación física', () => {
  const filas = evaluar(programa);
  for (const [id, { requiere }] of Object.entries(rediseno)) {
    const fase = filas.find(f => f.id === id);
    assert.equal(fase?.estado, 'código listo', id);
    assert.deepEqual(fase.requiere, requiere, id);
    assert.deepEqual(fase.faltan, [], id);
  }
});

test('un plan retirado del rediseño no se vuelve a ejecutar y V7A sigue siendo un insumo', () => {
  const raiz = 'docs/plans/modernizacion-visual/etapas/';
  for (const [id, { carpeta }] of Object.entries(rediseno)) {
    const plan = raiz + carpeta + '/plan.md';
    assert.equal(existsSync(raiz + carpeta), false, id);
    assert.equal(porPlan(plan), undefined, id);
    assert.equal(porSpec(raiz + carpeta + '/spec.md'), undefined, id);
    assert.throws(() => comprobarPlan(plan), /sin registrar/, id);
  }
  assert.ok(existsSync(raiz + 'v7a-modernizacion-visual/spec.md'));
  assert.equal(porSpec(raiz + 'v7a-modernizacion-visual/spec.md'), undefined);
});

test('cada entrega del rediseño espera la integración de la anterior', () => {
  const integradas = ['V7B-INTEGRADO', 'V7C-INTEGRADO', 'V7D-INTEGRADO', 'V7E-INTEGRADO'];
  const sin = ids => programa.map(f => ids.includes(f.id) ? { ...f, estado: 'pendiente' } : f);
  for (const [i, integrada] of integradas.entries()) {
    const siguiente = integradas[i + 1];
    if (siguiente) assert.throws(() => evaluar(sin([integrada])),
      new RegExp(siguiente + ' verificada con requisitos pendientes: ' + integrada));
    const frenadas = evaluar(sin(integradas.slice(i))).filter(f => rediseno[f.id] && f.faltan.includes(integrada));
    assert.deepEqual(frenadas.map(f => f.id), Object.keys(rediseno).filter(id => rediseno[id].requiere.includes(integrada)));
    assert.ok(frenadas.length, integrada);
  }
});

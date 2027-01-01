// Que el registro de etapas no deje empezar algo antes de lo que necesita, ni frene lo que ya no espera a nadie.
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { incidencia } from './fixtures/corte.mjs';
import { preparar, ordenar } from './cola.mjs';
import { evaluar, programa, porPlan, porSpec, comprobarPlan, declaraciones, pausa } from './programa.mjs';
import { flujo } from './ticket.mjs';

test('SEG-01 · la seguridad transversal arranca tras AUD con su contrato entero',()=>{
  const dir = 'docs/plans/auditoria/seguridad/';
  const ruta = dir+'plan.md';
  const fase = porPlan(ruta);
  assert.equal(fase?.id,'SEG');
  assert.deepEqual(fase.requiere,['AUD']);
  assert.equal(comprobarPlan(ruta),'SEG');
  const partes = ['spec.md','spec-parte-casos.md','spec-parte-canales.md','spec-parte-preguntas.md'];
  for (const archivo of partes) assert.equal(porSpec(dir+archivo),fase);
  const texto = lista=>'**Spec:** '+lista.map(p=>'[texto]('+p+')').join(' ');
  assert.equal(declaraciones(texto(partes),fase.spec,ruta).propias,true);
  for (const parte of partes) {
    const incompleto = declaraciones(texto(partes.filter(p=>p!==parte)),fase.spec,ruta);
    assert.equal(incompleto.propias,false);
    assert.deepEqual(incompleto.faltantes,[dir+parte]);
  }
  assert.equal(porPlan('docs/plans/otra/seguridad/plan.md'),undefined);
});

test('Pantallas MCP tiene una sola clave para el plan, el contrato y los casos, sin acreditar la etapa',()=>{
  const ruta = 'docs/plans/inteligencia-artificial/etapas/ia-pantallas-mcp/';
  const fase = porPlan(ruta+'plan.md');
  assert.equal(fase?.id,'IA-PANTALLAS-MCP');
  assert.equal(fase.plan,'ia-pantallas-mcp');
  assert.equal(fase.estado,'en curso');
  for (const archivo of ['spec.md','spec-parte-casos.md']) {
    assert.ok(existsSync(new URL('../../../'+ruta+archivo,import.meta.url)));
    assert.equal(porSpec(ruta+archivo),fase);
  }
  assert.equal(porPlan(ruta.replace('inteligencia-artificial','otra')+'plan.md'),undefined);
  assert.equal(porSpec(ruta.replace('inteligencia-artificial','otra')+'spec.md'),undefined);
  assert.equal(porPlan(ruta.replace('ia-pantallas-mcp','ia-p5-mcp')+'plan.md'),undefined);
  assert.equal(porSpec(ruta.replace('ia-pantallas-mcp','ia-base-comun')+'spec.md')?.id,'IA-BASE');
});

test('rechaza un plan desconocido o bloqueado y conserva las trece claves exactas',()=>{
  assert.throws(()=>comprobarPlan('inexistente.md'),/sin registrar/);
  assert.equal(comprobarPlan('2026-12-16-etapa-soporte.md'),'S1');
  assert.equal(comprobarPlan('2026-12-15-etapa-n1-bandeja.md'),'N1');
  assert.throws(()=>comprobarPlan('2026-12-16-etapa-n0-cimientos.md'),/N0 ya verificada$/);
  assert.throws(()=>comprobarPlan('2026-12-15-etapa-n2-escalamientos.md'),/N2 espera N1$/);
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
  assert.deepEqual(fila('N11').requiere, ['N3','N4']);
  assert.deepEqual(fila('N12').requiere, ['N5','N6','N7','N9','N10','N11']);
  for (const id of ['S1','N1']) {
    assert.deepEqual(fila(id).requiere, ['N0']);
    assert.deepEqual(fila(id).faltan, []);
  }
  assert.equal(fila('N0').estado, 'verificada');
  assert.deepEqual(fila('N0').faltan, []);
  assert.equal(porPlan('docs/plans/2026-12-16-etapa-soporte.md').id,'S1');
  assert.equal(porPlan('2026-12-15-etapa-n10-fuentes-externas.md').id,'N10');
  assert.ok(!fila('SQL-K0').requiere.includes('MCP-CLIENTE'));
  assert.ok(fila('COBRO').faltan.includes('FACTURA'));
  assert.ok(fila('AZURE').faltan.includes('COSTOS'));
  assert.ok(!fila('MS-PRUEBA').requiere.includes('FACTURA'));
  assert.ok(!fila('H01').requiere.includes('AZURE'));
});

test('el período de membresía se entrega solo: hasta verificarlo frena la bandeja y Soporte', () => {
  assert.deepEqual(programa.find(f => f.id === 'N0').requiere, []);
  const faltan = (id, estado) => evaluar(programa.map(f => f.id === 'N0' ? { ...f, estado } : f))
    .find(f => f.id === id).faltan;
  assert.deepEqual(faltan('S1','código listo'), ['N0']);
  assert.deepEqual(faltan('S1','verificada'), []);
  assert.deepEqual(faltan('N1','código listo'), ['N0']);
  assert.deepEqual(faltan('N1','verificada'), []);
});

// Todo lo que espera un hito, también a través de otros.
function previos(id, vistos = new Set()) {
  for (const previo of programa.find(f => f.id === id).requiere) if (!vistos.has(previo)) previos(previo, vistos.add(previo));
  return [...vistos];
}

test('ningún paso de un desarrollo se puede saltear antes de darlo por terminado', () => {
  for (const [grupo, cierre] of [['Trabajos de Plataforma', '319'], ['Módulos y suscripciones', 'MS'],
    ['Centro de avisos', 'N12'], ['Soporte', 'ARCA1']]) {
    const llegan = [cierre, ...previos(cierre)];
    assert.deepEqual(programa.filter(f => f.grupo === grupo && !llegan.includes(f.id)).map(f => f.id), [], grupo);
  }
});

test('Módulos, Avisos, Soporte, Carpetas, Marca y la consulta de trabajos no esperan la etapa 10', () => {
  const porId = new Map(programa.map(f => [f.id, f]));
  const espera = (id, grupo) => previos(id).filter(previo => porId.get(previo).grupo === grupo);
  const de = grupo => programa.filter(f => f.grupo === grupo).map(f => f.id);
  const modulos = de('Módulos y suscripciones');
  const demas = [...de('Centro de avisos'), ...de('Soporte'), 'E26','MARCA','IA-BASE','JP2','JP4','JP5'];
  for (const cierre of ['MS','N12','S7']) assert.ok([...modulos, ...demas].includes(cierre), cierre);
  for (const id of [...modulos, ...demas]) assert.deepEqual(espera(id, 'E10 · operación'), [], id);
  for (const id of demas) assert.deepEqual(espera(id, 'Módulos y suscripciones'), [], id);
  // Conservan su espera guardar un horario y el pase de clientes.
  for (const [id, previo] of [['JP3','K1'],['PASE','E10']])
    assert.ok(previos(id).includes(previo), id);
});

test('nadie espera la herramienta que muda organizaciones de base, frenada hasta que un cliente la necesite', () => {
  const frenadas = programa.map(f => f.id).filter(id => /^H(0[2-9]|10)$/.test(id));
  assert.equal(frenadas.length, 9);
  assert.deepEqual(programa.filter(f => !frenadas.includes(f.id) && f.requiere.some(id => frenadas.includes(id))).map(f => f.id), []);
});

test('Soporte se abre en ramas, ARCA las espera a todas y nadie espera a la Base de IA', () => {
  const porId = new Map(programa.map(f => [f.id, f]));
  const requiere = id => porId.get(id).requiere;
  for (const [id, previo] of [['S2','S1'],['S2B','S2'],['S4','S2'],['S6','S2'],['S3','S1'],['S5','S1']])
    assert.deepEqual(requiere(id), [previo], id);
  const soporte = programa.filter(f => f.grupo === 'Soporte');
  const ultimas = soporte.filter(f => !soporte.some(otra => otra.requiere.includes(f.id))).map(f => f.id);
  assert.deepEqual(ultimas.filter(id => !requiere('ARCA1').includes(id)), []);
  // Las pantallas salen sin ella. Lo que se pregunta y se hace por chat entra con cada una de sus entregas.
  assert.deepEqual(requiere('IA-BASE'), ['INTEGRAL']);
  assert.deepEqual(programa.filter(f => f.requiere.includes('IA-BASE')), []);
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

test('tras verificar N0 se puede pedir soporte, pero conversar sigue esperando S1',()=>{
  const r=ordenar(preparar([incidencia(811),incidencia(812),incidencia(773)],[]));
  assert.deepEqual(r.listos.map(t=>t.key).sort(),['KAN-773','KAN-811']);
  assert.deepEqual(r.todos.find(t=>t.key==='KAN-811').etapas,[]);
  assert.deepEqual(r.todos.find(t=>t.key==='KAN-812').etapas,['S1']);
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

test('320 verificada deja arrancar OpenAI y las plantillas fuera de ventana',()=>{
  assert.equal(programa.find(f=>f.id==='320').estado,'verificada');
  for (const siguiente of ['OPENAI','321']) {
    assert.deepEqual(evaluar(programa).find(f=>f.id===siguiente).faltan,[]);
    assert.deepEqual(evaluar(reabrir('320')).find(f=>f.id===siguiente).faltan,['320']);
  }
});

// Una entrega verificada no puede apoyarse en algo que falta: al reabrirlo se reabren también las que lo usan.
function reabrir(id) {
  const abiertas=new Set([id]);
  for (let antes=0; antes!==abiertas.size;) {
    antes=abiertas.size;
    for (const f of programa) if (f.requiere.some(previo=>abiertas.has(previo))) abiertas.add(f.id);
  }
  return programa.map(f=>f.id===id ? {...f,estado:'en curso'}
    : abiertas.has(f.id) && f.estado==='verificada' ? {...f,estado:'pendiente'} : f);
}

for (const falta of ['REV-AUD','RABBIT','ARNESES']) {
  test('sin '+falta+' se frenan el inicio y la devolución antes de reservar',async ()=>{
    const filas=evaluar(reabrir(falta));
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

test('los paneles muestran qué corre y qué está trabado sin K1, y solo guardar un horario lo espera',()=>{
  const porId=new Map(evaluar(programa).map(f=>[f.id,f]));
  const requiere=id=>porId.get(id).requiere;
  assert.deepEqual(requiere('JP0'),['T22','J3']);
  assert.deepEqual(porId.get('JP0').faltan,[]);
  assert.deepEqual(requiere('JP1'),['JP0']);
  assert.deepEqual(requiere('JP2'),['JP1']);
  assert.ok(requiere('K1').includes('H01'));
  assert.deepEqual(requiere('JP3'),['JP2','K1']);
  assert.deepEqual(requiere('JP4'),['JP2']);
  assert.deepEqual(requiere('JP5'),['JP2']);
  assert.deepEqual(requiere('JP6'),['JP4','JP5']);
  assert.deepEqual(requiere('JP7'),['JP6']);
  assert.deepEqual(requiere('319'),['JP3','JP7']);
  assert.ok(requiere('I1').includes('319') && requiere('I1').includes('AZURE'));
  assert.ok(!requiere('ASIGNAR').includes('319'));
});

test('el plan de los paneles declara su spec completa y nombra todos sus pasos',()=>{
  const ruta='docs/plans/trabajos-de-fondo/10-tareas-de-plataforma/plan.md';
  assert.equal(porPlan(ruta)?.id,'JP2');
  assert.equal(porSpec(ruta.replace('plan.md','spec-parte-contrato.md'))?.id,'JP2');
  const plan=readFileSync(new URL('../../../'+ruta,import.meta.url),'utf8');
  assert.ok(declaraciones(plan,porPlan(ruta).spec,ruta).propias);
  for(const id of programa.filter(f=>/^JP\d+$/.test(f.id)).map(f=>f.id)) assert.ok(plan.includes(id),id);
  // Carpetas ya dejó en `main` el menú y el contrato que toca: nada lo frena.
  assert.deepEqual(evaluar(programa).find(f=>f.id==='JP2').faltan,[]);
});

test('la integral cerró con E12 y la revisión externa verificadas (decisión 313) y soltó lo que la esperaba',()=>{
  const filas=evaluar(programa);
  const inicio=filas.find(f=>f.tickets.includes('KAN-274'));
  const cierre=filas.find(f=>f.id==='INTEGRAL');
  assert.equal(inicio.id,'PASADA');
  assert.deepEqual(inicio.requiere,['E25','RABBIT','REV-AUD']);
  assert.deepEqual(cierre.requiere,[inicio.id,'E12','ACCIONES','COSTURAS','EXTERNA','TRABAJOS']);
  assert.equal(cierre.estado,'verificada');
  for (const id of ['H01','E26-K1','MARCA','IA-BASE']) {
    assert.deepEqual(filas.find(f=>f.id===id).faltan,[],id);
    for (const parte of ['E12','EXTERNA'])
      assert.deepEqual(evaluar(reabrir(parte)).find(f=>f.id===id).faltan,[cierre.id],parte+' frena '+id);
  }
  assert.deepEqual(filas.find(f=>f.id==='S1').requiere,['N0']);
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

test('E10-R vincula almacenamiento, spec y plan sin esperar una mudanza ni condicionar E10', () => {
  const ruta = 'docs/plans/almacenamiento/10-historicos/';
  const fase = porPlan(ruta+'plan.md');
  assert.equal(fase?.id,'E10-R');
  assert.equal(porSpec(ruta+'spec.md'),fase);
  assert.equal(comprobarPlan(ruta+'plan.md'),'E10-R');
  assert.deepEqual(fase.requiere,['H01']);
  assert.equal(porPlan(ruta.replace('almacenamiento','despliegue')+'plan.md'),undefined);
  assert.ok(!programa.find(f=>f.id==='E10').requiere.includes('E10-R'));
  const plan = readFileSync(new URL('../../../'+ruta+'plan.md',import.meta.url),'utf8');
  assert.ok(declaraciones(plan,fase.spec,ruta+'plan.md').propias);
});

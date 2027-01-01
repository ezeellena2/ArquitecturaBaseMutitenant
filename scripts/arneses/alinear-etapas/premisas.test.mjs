import assert from 'node:assert/strict';
import { test } from 'node:test';
import { spawnSync } from 'node:child_process';
import { mkdir, mkdtemp, readdir, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { git } from '../comun/git.mjs';
import { porPlan } from '../coordinador/programa.mjs';
import { controlar } from '../reglas/cambio.mjs';
import { detectar } from './detectores/premisas.mjs';
import { plantilla, piezas, cierre, catalogo, cobertura, evaluar } from './preguntas.mjs';
import { generar, ejecutar } from './premisas.mjs';

const ruta = 'docs/plans/ejemplo/plan.md';
const leer = archivo => readFile(new URL('../../../' + archivo, import.meta.url), 'utf8');
const formato = await leer(plantilla);
const lista = catalogo(formato);
const tarea = 'T1 · Comprobar el aislamiento';
const fila = '| Sí | ' + tarea + ' | Reader.cs | El ajeno recibe 404 |';
const motivo = 'No genera ni consulta datos crecientes · Solo lectura de la paleta estática';
const negativa = '| No | '+motivo+' | — | — |';
const posterior = '| Después | KAN-23 · Avisar al dueño | — | — |';
const crear = (texto = '', opciones = {}) => generar(texto, lista, {ruta, titulo:'Ejemplo', ...opciones});
const filas = crear().split('\n').filter(l => l.startsWith('| ') && l.includes(' |  |  |'));
const completo = crear().replaceAll('|  |  |  |  |  |', negativa + '  |');
const control = (texto, cerrar = false) => evaluar(texto, lista, cerrar);

test('la plantilla reparte cada ficha, pieza vigente y regla de cierre una sola vez como fuente', async () => {
  const reglas = await readdir(new URL('../../../docs/rules/', import.meta.url));
  const comun = await leer(piezas), guia = await leer(cierre);
  assert.deepEqual(cobertura(lista, reglas, comun, guia), []);
  assert.match(cobertura(lista, [...reglas,'nueva.md'], comun, guia).join(), /nueva/);
  assert.match(cobertura(lista, reglas, comun.replace('`preguntar`','`nueva`'), guia).join(), /nueva/);
  assert.match(cobertura(lista, reglas, comun, guia.replace('**Pruebas**','**Nueva**')).join(), /Nueva/);
  assert.throws(()=>catalogo('sin preguntas'));
  assert.equal(lista.length, 10);
  assert.ok(lista.every(p=>p.preguntas.length));
  assert.ok(JSON.parse(await leer('scripts/arneses/alinear-etapas/arnes.json')).detectores.includes('premisas'));
});

test('vista es obligatoria en el paso 7 y el área no decide por una pantalla nueva', async () => {
  const vista = lista[6].preguntas.filter(p=>p.piezas.includes('vista'));
  assert.equal(vista.length,1);
  const titulo = vista[0].titulo;
  assert.equal(titulo,'Usarlo desde Claude u otra IA');
  assert.ok(lista[6].preguntas.some(p=>p.titulo==='MCP'));
  for (const path of [plantilla,'docs/guides/nuevo-desarrollo.md','.agents/skills/nuevo-desarrollo/SKILL.md','.agents/skills/plan-etapa/SKILL.md']) {
    const texto = await leer(path);
    assert.ok(texto.includes(titulo),path);
    assert.match(texto,/Paso 2[^\n]+Claude[^\n]+Asistente/i,path);
  }
  const sinVista = completo.split('\n').filter(l=>!l.includes(titulo)).join('\n');
  assert.deepEqual(control(sinVista).errores.map(e=>e.real),[titulo+' · sin respuesta']);
  const registro = await leer('tests/ArquitecturaBaseMultitenant.ArchitectureTests/CommonPieces.txt');
  for (const area of ['usuarios','cuenta']) {
    const actualizado = crear(sinVista,{area,registro});
    assert.equal(control(actualizado).errores.length,1);
    assert.ok(control(actualizado).errores[0].real.startsWith(titulo));
    assert.match(actualizado,/Usarlo desde Claude.*Área · (no|pendiente) ·/);
    const afirmativo = actualizado.replace(/(Usarlo desde Claude.*?\|)  \|  \| (Área .*?) \|  \|/, '$1 Sí | V1 · Revisar | $2 | Probar |');
    assert.match(control(afirmativo).errores[0].real,/archivo de ejemplo/);
    assert.deepEqual(control(crear(completo,{area,registro})),{errores:[],avisos:[]});
  }
  assert.ok(control(completo,true).errores.some(e=>e.real.startsWith(titulo)));
});

test('diez pasos, resumen visible, rojo obligatorio, amarillo optativo y completo verde', () => {
  const borrador = crear();
  assert.equal(filas.length, lista.flatMap(p=>p.preguntas).length);
  assert.match(borrador, /🔴 \d+.*🟡 \d+/);
  assert.equal(control(borrador).errores.length, lista.flatMap(p=>p.preguntas).filter(p=>!p.opcional).length);
  assert.deepEqual(control(completo), {errores:[], avisos:[]});
  const quitar = marca => completo.split('\n').filter(l=>!l.includes(marca)).join('\n');
  assert.ok(control(quitar('Qué puede fallar')).errores.length);
  assert.equal(control(quitar('Reportes')).errores.length,0);
  assert.equal(control(quitar('Reportes')).avisos.length,1);
  assert.ok(control(quitar('## 4.')).errores.length);
  assert.ok(control(completo.replace('## 5.', '## 3.')).errores.length);
  assert.ok(control('~~~md\n'+completo+'\n~~~').errores.length);
});

test('sí crea una tarea identificable sin inventar la respuesta, «no» requiere motivo y después exige tarea', () => {
  for (const mala of [fila.replace(tarea,''), fila.replace('Reader.cs','—'), fila.replace('El ajeno recibe 404','pendiente'),
    negativa.replace(motivo,'—'), posterior.replace('KAN-23 · Avisar al dueño',''), '| Quizás | Algo | — | — |']) {
    assert.ok(control(completo.replace(negativa,mala)).errores.length, mala);
  }
  const texto = completo.replace(negativa, fila.replace('T1 · ',''));
  const actualizado = crear(texto);
  assert.match(actualizado,/T\d+ · Comprobar el aislamiento/);
  assert.equal(control(actualizado).errores.length,0);
  assert.equal(crear(actualizado),actualizado);
  assert.ok(control(completo.replace(negativa,fila).replace(negativa,fila)).errores.length);
});

const ciclo = 'Crecimiento e históricos a diez años';
const anterior = completo.split('\n').filter(l=>!l.includes(ciclo)).join('\n');
const estrategia = 'Crecimiento ilimitado de eventos, 500/día, 300 B/fila · Escala 10 años, 1,8 M por organización · '+
  'Operación estado vigente por cursor · Historia rango UTC y resumen diario · Índices organización, fecha e Id · '+
  'Retención conservar según política y restaurar por lote · Aislamiento RLS por empresa y cuotas';
const conCiclo = (valor,texto=completo)=>texto.split('\n').map(l=>l.includes(ciclo)?l.replace(negativa,valor):l).join('\n');
const siCiclo = '| Sí | R02 · '+estrategia+' | Reader.cs | Volumen 1 M con sesgo, contrastar p95 del vecino |';

test('HR-01 · el paso 3 exige evaluar el crecimiento antes de programar, también al retomar', () => {
  const pregunta = lista[2].preguntas.find(p=>p.titulo===ciclo);
  assert.deepEqual(pregunta?.fuentes,['ciclo-de-vida.md']);
  assert.equal(pregunta.opcional,false);
  assert.deepEqual(control(anterior).errores.map(e=>e.real),[ciclo+' · sin respuesta']);
  const retomado = crear(anterior);
  assert.equal(control(retomado).errores.length,1);
  assert.ok(retomado.includes(motivo));
  assert.equal(crear(retomado),retomado);
  assert.deepEqual(control(completo).errores,[]);
  for (const valor of [posterior, fila, negativa.replace(motivo,'Solo lectura'), negativa.replace(motivo,'No aplica'),
    negativa.replace('Solo lectura de la paleta estática','motivo concreto'),
    negativa.replace('Solo lectura de la paleta estática','se resolverá en el futuro')]) {
    assert.equal(control(conCiclo(valor)).errores.length,1,valor);
  }
});

test('HR-01 · ni un índice omitido ni un ensayo de volumen vacío cuentan como estrategia', () => {
  const plan = conCiclo(siCiclo);
  assert.deepEqual(control(plan).errores,[]);
  for (const campo of estrategia.split(' · ')) {
    assert.equal(control(plan.replace(campo,campo.split(' ')[0]+' pendiente')).errores.length,1,campo);
  }
  for (const faltante of ['ilimitado','300 B','10 años','Volumen']) {
    assert.equal(control(plan.replace(faltante,'')).errores.length,1,faltante);
  }
  assert.equal(control(plan.replace('rango UTC y resumen diario','se resolverá en el futuro')).errores.length,1);
  const revisado = plan.replaceAll(negativa+'  |',negativa+' Revisado · Solo paleta |');
  assert.equal(control(revisado,true).errores.length,1);
  const prueba = 'scripts/carga/escenarios/vecino-ruidoso.js';
  const cerrado = revisado.replace(siCiclo+'  |',siCiclo+' Hecho · src/Reader.cs · '+prueba+' · p95 dentro de la meta |');
  assert.deepEqual(control(cerrado,true).errores,[]);
  assert.equal(control(cerrado.replace(prueba,'docs/guides/nuevo-desarrollo.md'),true).errores.length,1);
  assert.equal(control(cerrado.replace('p95 dentro de la meta','se resolverá en el futuro'),true).errores.length,1);
});

test('importa solo el área pedida, preserva respuestas, secciones, saltos y preguntas nuevas', () => {
  const registro = 'preguntar | usuarios | sí | Reader\nayuda | usuarios | pendiente | Artículo KAN-22\narchivos | usuarios | no | Sin adjuntos\nayuda | otra | sí | Ajeno';
  const opciones = {area:'usuarios', registro};
  const antes = '# Uno\r\n**Estado:** en curso\r\n\r\n## Tareas\r\nHistorial\r\n';
  const texto = crear(antes, opciones);
  assert.match(texto,/Preguntar.*Reader/);
  assert.match(texto,/Ayuda.*Después.*KAN-22/);
  assert.match(texto,/Archivos.*No.*Sin adjuntos/);
  assert.doesNotMatch(texto,/Ajeno|(?<!\r)\n/);
  assert.ok(texto.includes('## Tareas\r\nHistorial'));
  const editado = texto.replace('Sin adjuntos','Otro motivo');
  assert.equal(crear(editado,opciones),editado);
  assert.throws(()=>crear('',{area:'inventada',registro}));
  const mas = structuredClone(lista);
  mas[0].preguntas.push({...mas[0].preguntas[0],titulo:'Nueva'});
  assert.match(evaluar(completo,mas).errores[0].real,/Nueva/);
  const ampliado = generar(completo,mas,{ruta});
  assert.ok(ampliado.includes('Nueva') && ampliado.includes('Solo lectura'));
  for(const estado of ['cerrado','insumo']) assert.throws(()=>crear(antes.replace('en curso',estado)));
});

test('el cierre exige evidencia del sí, revisar el no y conservar la referencia diferida', () => {
  const abierto = completo.replace(negativa,fila).replace(negativa,posterior);
  assert.equal(control(abierto).errores.length,0);
  assert.equal(control(abierto,true).errores.length,filas.length);
  const cerrado = abierto.replaceAll(negativa+'  |',negativa+' Revisado · sigue sin escritura |')
    .replace(fila+'  |',fila+' Hecho · src/Reader.cs · AjenoTest devolvió 404 |')
    .replace(posterior+'  |',posterior+' Derivado · KAN-23 |');
  assert.equal(control(cerrado,true).errores.length,1, 'el nombre de la prueba sin su archivo no alcanza');
  const respaldado = cerrado.replace('AjenoTest devolvió', 'tests/ReaderTests.cs · AjenoTest devolvió');
  assert.equal(control(respaldado,true).errores.length,0);
  for (const sinPrueba of ['src/Reader.cs','src/Otro.cs','../tests/ReaderTests.cs','pendiente'])
    assert.equal(control(respaldado.replace('tests/ReaderTests.cs',sinPrueba),true).errores.length,1);
  for(const [bien,mal] of [['AjenoTest devolvió 404','pendiente'], ['src/Reader.cs','—'], ['Derivado · KAN-23','Derivado · otro'], ['Revisado · sigue sin escritura','OK']])
    assert.equal(control(respaldado.replace(bien,mal),true).errores.length,1);
});

test('alinear-etapas separa alertas, omite cerrados y no habilita trabajos por su cuenta', async () => {
  const datos = {[plantilla]:formato, [ruta]:completo.replace(negativa,'| No | — | — | — |'),
    'docs/plans/otro/plan.md':'**Estado:** cerrado','docs/plans/otro/spec.md':'## Pendiente'};
  const avisos = [];
  const ctx = {archivos:{archivos:Object.keys(datos)}, leer:async r=>datos[r], crear:h=>h, avisar:a=>avisos.push(a)};
  const fallos = await detectar(ctx);
  assert.equal(fallos.length,1);
  assert.equal(fallos[0].archivo,ruta);
  datos[ruta]=completo.split('\n').filter(l=>!l.includes('Reportes')).join('\n');
  assert.deepEqual(await detectar(ctx),[]);
  assert.match(avisos.join(),/Reportes/);
  datos[ruta]='# Anterior\n**Estado:** en curso';
  assert.deepEqual(await detectar(ctx),[]);
  assert.equal(avisos.filter(a=>a.includes('--actualizar')).length,1);
});

async function repositorio(t) {
  const raiz = await mkdtemp(join(tmpdir(),'premisas-'));
  t.after(()=>rm(raiz,{recursive:true,force:true}));
  const guardar = async (archivo,texto)=>{
    await mkdir(dirname(join(raiz,archivo)),{recursive:true});
    await writeFile(join(raiz,archivo),texto);
  };
  const confirmar = async ()=>git(raiz,['-c','user.name=Prueba','-c','user.email=prueba@example.invalid','-c','commit.gpgsign=false','commit','-qm','Plan']);
  await git(raiz,['init','-q']);
  await guardar(plantilla,formato);
  await guardar('docs/plans/otro/plan.md','# Existente\n**Estado:** en curso');
  const preparar = async ()=>git(raiz,['add','.']);
  const rojos = async revisiones=>(await controlar(raiz,revisiones)).filter(h=>!h.aviso && /Premisas/.test(h.real));
  return {raiz,guardar,preparar,confirmar,rojos};
}

test('HR-01 · la deuda anterior avisa al editar, bloquea al empezar y no habilita un plan nuevo sin la fila', async t=>{
  const {raiz,guardar,preparar,confirmar,rojos} = await repositorio(t);
  const datos = {[plantilla]:formato,[ruta]:anterior};
  const avisos = [];
  const ctx = {archivos:{archivos:Object.keys(datos)},leer:async r=>datos[r],crear:h=>h,avisar:a=>avisos.push(a)};
  assert.deepEqual(await detectar(ctx),[]);
  assert.ok(avisos.some(a=>a.includes(ciclo) && a.includes('--actualizar')));
  await guardar(ruta,anterior);
  await preparar();
  await confirmar();
  await guardar(ruta,anterior+'\nNota editorial');
  await preparar();
  assert.deepEqual(await rojos(),[]);
  assert.equal(await ejecutar(raiz,[ruta,'--verificar'],()=>{}),2);
  const spec = ruta.replace('/plan.md','/spec.md');
  await guardar(spec,'# Nueva especificación\n\n**Estado:** pendiente');
  await preparar();
  assert.ok((await rojos()).some(h=>h.archivo===ruta && h.real.includes(ciclo)));
  const nuevo = 'docs/plans/nuevo/plan.md';
  await guardar(nuevo,anterior);
  await guardar(ruta,anterior.replace('pendiente','en curso'));
  await preparar();
  const rechazos = async revisiones=>(await rojos(revisiones)).filter(h=>h.real.includes(ciclo)).map(h=>h.archivo).sort();
  assert.deepEqual(await rechazos(),[ruta,nuevo]);
  await confirmar();
  assert.deepEqual(await rechazos(['HEAD^','HEAD']),[ruta,nuevo]);
  await guardar(ruta,completo);
  await guardar(nuevo,conCiclo(siCiclo));
  await preparar();
  assert.deepEqual(await rojos(),[]);
  await confirmar();
  await guardar(nuevo,anterior.replace(/^> Premisas .+$/m,''));
  await preparar();
  assert.deepEqual(await rechazos(),[nuevo]);
});

test('HR-01 · una parte nueva de la spec exige el paso 3 y una edición de la parte anterior no lo exige', async t=>{
  const {guardar,preparar,confirmar,rojos} = await repositorio(t);
  const parte = ruta.replace('plan.md','spec-parte-datos.md');
  const texto = '# Datos\n\n**Estado:** pendiente';
  await guardar(ruta,anterior);
  await guardar(parte,texto);
  await preparar();
  await confirmar();
  await guardar(parte,texto+'\n\nAclaración editorial.');
  await preparar();
  assert.deepEqual(await rojos(),[]);
  await guardar(ruta.replace('plan.md','spec-parte-historial.md'),texto);
  await preparar();
  const bloquea = async revisiones=>(await rojos(revisiones)).some(h=>h.archivo===ruta && h.real.includes(ciclo));
  assert.ok(await bloquea());
  await confirmar();
  assert.ok(await bloquea(['HEAD^','HEAD']));
  await guardar(ruta,conCiclo(siCiclo));
  await preparar();
  assert.deepEqual(await rojos(),[]);
});

test('el comando limita la escritura al plan y el hook y el PR leen índice y commit, nunca cambios sueltos', async t=>{
  const {raiz,guardar,confirmar,rojos}=await repositorio(t);
  await git(raiz,['add','.']);
  await confirmar();
  await assert.rejects(ejecutar(raiz,['../afuera/plan.md']));
  await assert.rejects(ejecutar(raiz,['docs/plans/test/spec.md']));
  assert.equal(await ejecutar(raiz,[ruta,'--crear','Ejemplo'],()=>{}),2);
  await git(raiz,['add',ruta]);
  await guardar(ruta,completo);
  assert.ok((await rojos()).length);
  await confirmar();
  assert.ok((await rojos(['HEAD^','HEAD'])).length);
  await git(raiz,['add',ruta]);
  assert.deepEqual(await rojos(),[]);
  await confirmar();
  await guardar(ruta,completo.replace('pendiente','cerrado'));
  await git(raiz,['add',ruta]);
  assert.ok((await rojos()).length);
  assert.equal(await ejecutar(raiz,[ruta,'--cierre'],()=>{}),2);
  const cerrado = completo.replace('pendiente','cerrado').replaceAll(negativa+'  |',negativa+' Revisado · sigue sin escritura |');
  const evidencia = cerrado.replace(negativa+' Revisado · sigue sin escritura |',fila+' Hecho · src/Reader.cs · AjenoTest devolvió 404 |');
  await guardar(ruta,evidencia.replace('AjenoTest devolvió', 'tests/ReaderTests.cs · AjenoTest devolvió'));
  await git(raiz,['add',ruta]);
  assert.ok((await rojos()).some(h=>h.real.includes('src/Reader.cs')));
  await guardar('src/Reader.cs','// referencia del ejemplo');
  await git(raiz,['add','src/Reader.cs']);
  await guardar('tests/ReaderTests.cs','// caso de prueba');
  assert.ok((await rojos()).some(h=>h.real.includes('tests/ReaderTests.cs')));
  assert.equal(await ejecutar(raiz,[ruta,'--cierre'],()=>{}),0);
  await git(raiz,['add','tests/ReaderTests.cs']);
  assert.deepEqual(await rojos(),[]);
  await guardar(ruta,cerrado);
  await git(raiz,['add',ruta]);
  assert.deepEqual(await rojos(),[]);
  await guardar(ruta,completo.replace('pendiente','insumo'));
  await git(raiz,['add',ruta]);
  assert.ok((await rojos()).length);
  await git(raiz,['rm','-q','-f',ruta]);
  assert.ok((await rojos()).length);
  await guardar('docs/plans/nuevo/spec.md','# Algo\n**Estado:** pendiente');
  await git(raiz,['add','docs/plans/nuevo']);
  assert.ok((await rojos()).some(h=>h.archivo.endsWith('/spec.md')));
});

test('una entrega verificada no excluye un plan en curso del generador ni del detector', async t=>{
  const ruta = 'docs/plans/modulos-y-suscripciones/plan.md';
  const entrega = porPlan(ruta), previo = entrega.estado;
  t.after(()=>{ entrega.estado=previo; });
  const texto = '# Módulos\n**Estado:** en curso · faltan cuatro entregas\n';
  const datos = {[plantilla]:formato,[ruta]:texto,'docs/plans/antes/plan.md':'**Estado:** insumo'};
  const ctx = {archivos:{archivos:Object.keys(datos)},leer:async r=>datos[r],crear:h=>h};
  for (const estado of ['código listo','verificada']) {
    entrega.estado=estado;
    datos[ruta]=crear(texto,{ruta});
    const errores=await detectar(ctx);
    assert.ok(errores.length && errores.every(h=>h.archivo===ruta));
  }
});

test('cerrar un hito no sustituye revisar las evidencias del plan antes de retirarlo', async t=>{
  const {raiz,guardar,preparar,confirmar,rojos}=await repositorio(t);
  const ruta = 'docs/plans/soporte/plan.md';
  const hito = porPlan(ruta), previo = hito.estado;
  t.after(()=>{ hito.estado=previo; });
  await guardar(ruta,completo.replace('pendiente','en curso'));
  const historico = 'docs/plans/antiguo/plan.md', insumo = 'docs/plans/fuente/plan.md';
  await guardar(historico,'**Estado:** cerrado\n');
  await guardar(insumo,'**Estado:** insumo\n');
  await preparar();
  await confirmar();
  hito.estado='verificada';
  const cerrado = completo.replace('pendiente','cerrado');
  await guardar(ruta,cerrado);
  await guardar(historico,'**Estado:** cerrado\nNota antigua');
  await guardar(insumo,'**Estado:** insumo\nReferencia');
  await preparar();
  assert.deepEqual(new Set((await rojos()).map(h=>h.archivo)),new Set([ruta]));
  await git(raiz,['rm','-q','-f',ruta]);
  assert.ok((await rojos()).some(h=>h.archivo===ruta));
  await guardar(ruta,cerrado.replaceAll(negativa+'  |',negativa+' Revisado · sigue sin escritura |'));
  await preparar();
  assert.deepEqual(await rojos(),[]);
  await confirmar();
  await git(raiz,['rm','-q',ruta]);
  assert.deepEqual(await rojos(),[]);
  await confirmar();
  assert.deepEqual(await rojos(['HEAD^','HEAD']),[]);
  assert.ok((await rojos(['HEAD~2','HEAD'])).length, 'el PR debe partir de un cierre ya integrado');
});

test('de insumo a cerrado se exigen los diez pasos y ambas referencias en el índice y en el PR', async t=>{
  const {guardar,preparar,confirmar,rojos}=await repositorio(t);
  const viejo = 'docs/plans/viejo/plan.md', falta = 'docs/plans/falta/plan.md';
  const insumo = completo.replace('pendiente','insumo');
  await guardar(viejo,'**Estado:** insumo');
  await guardar(falta,insumo);
  await guardar(ruta,insumo);
  await preparar();
  await confirmar();
  const cierre = completo.replace('pendiente','cerrado')
    .replace(negativa+'  |',fila+' Hecho · src/Reader.cs · tests/ReaderTests.cs · AjenoTest devolvió 404 |')
    .replaceAll(negativa+'  |',negativa+' Revisado · sigue sin escritura |');
  await guardar(viejo,'**Estado:** cerrado');
  await guardar(falta,cierre.replaceAll('Reader','Ausente'));
  await guardar(ruta,cierre);
  await guardar('src/Reader.cs','// referencia del ejemplo');
  await guardar('tests/ReaderTests.cs','// caso de prueba');
  await preparar();
  const indice = await rojos();
  await confirmar();
  for (const errores of [indice,await rojos(['HEAD^','HEAD'])]) {
    assert.deepEqual(new Set(errores.map(h=>h.archivo)),new Set([viejo,falta]));
    for (const archivo of ['src/Ausente.cs','tests/AusenteTests.cs'])
      assert.ok(errores.some(h=>h.archivo===falta && h.real.includes(archivo)));
  }
});

test('cada ficha nueva exige su vínculo, aunque cambie otro plan en el índice o en el PR',async t=>{
  const {guardar,preparar,confirmar,rojos}=await repositorio(t);
  const pagos='docs/features/pagos.md', marca='docs/plans/marca/plan.md';
  const ficha='# Pagos\n## Carpetas\nÁrea\n## Lo verifica\nPrueba de lectura\n';
  await guardar('docs/plans/pagos/plan.md',completo);
  await guardar(marca,completo);
  await preparar();
  await confirmar();
  await guardar(marca,completo+'\n## Cambios de Marca\n');
  await guardar(pagos,ficha);
  await guardar('docs/features/pagos-canales.md','# Canales de Pagos');
  await guardar('docs/features/pagos/consulta.md',ficha);
  await preparar();
  await guardar(pagos,ficha+'[Plan de Pagos](../plans/pagos/plan.md)');
  assert.deepEqual((await rojos()).map(h=>h.archivo),[pagos]);
  await confirmar();
  assert.deepEqual((await rojos(['HEAD^','HEAD'])).map(h=>h.archivo),[pagos]);
  await preparar();
  assert.deepEqual(await rojos(),[]);
  await confirmar();
  assert.deepEqual(await rojos(['HEAD~2','HEAD']),[]);
});

test('las referencias de baja y fin de membresía se conservan juntas y el autor decide si corresponden',()=>{
  const opciones={area:'usuarios',registro:'baja-de-cuenta | usuarios | sí | cuenta/MembershipDeletionParticipant\n'+
    'fin-de-membresia | usuarios | sí | OrganizationUserAccessRemover, ExpiredInvitationRemover'};
  const texto=crear('',opciones);
  assert.match(texto,/Datos personales.*MembershipDeletionParticipant.*OrganizationUserAccessRemover.*ExpiredInvitationRemover/);
  const cambio=texto.replace('OrganizationUserAccessRemover','Mi referencia');
  assert.equal(crear(cambio,opciones),cambio);
  const mixto=crear('',{...opciones,registro:opciones.registro.replace('sí | OrganizationUserAccessRemover','no | Sin altas')});
  assert.match(mixto,/Datos personales.*\|  \|.*MembershipDeletionParticipant.*Sin altas/);
});

test('el arranque local indica el comando y el cierre desde el índice y las dos skills', async ()=>{
  assert.match(await leer('CLAUDE.md'),/@AGENTS\.md/);
  for(const ruta of ['AGENTS.md','.agents/skills/nuevo-desarrollo/SKILL.md','.agents/skills/plan-etapa/SKILL.md']) {
    const guia = await leer(ruta);
    assert.match(guia,/premisas\.mjs/);
    assert.match(guia,/--cierre/);
  }
});

test('el coordinador rechaza un plan viejo al empezar y al retomar, sin modificarlo', async t=>{
  const {raiz,guardar} = await repositorio(t);
  // El CLI y sus controles son los reales. Solo el catálogo del repositorio temporal es de prueba.
  const plan = 'docs/plans/notificaciones/etapas/n99-premisas/plan.md';
  const cli = 'scripts/arneses/coordinador/programa.mjs';
  for (const archivo of [cli, 'scripts/arneses/comun/planes.mjs', 'scripts/arneses/comun/markdown.mjs',
    'scripts/arneses/estado-docs/clases.mjs', 'scripts/arneses/alinear-etapas/preguntas.mjs',
    'scripts/arneses/alinear-etapas/premisas.mjs']) {
    await guardar(archivo,await leer(archivo));
  }
  const etapas = [
    {id:'ASIGNAR',requiere:[],estado:'verificada',tickets:[]},
    {id:'PRUEBA',requiere:['ASIGNAR'],estado:'pendiente',tickets:[],plan:'n99-premisas',spec:'n99-premisas'}
  ];
  await guardar('scripts/arneses/coordinador/etapas.mjs','export const programa = '+JSON.stringify(etapas)+';\n');
  const iniciar = () => spawnSync(process.execPath,[cli,'--plan',plan],{cwd:raiz,encoding:'utf8'});
  await guardar(plan.replace('plan.md','spec.md'),'# Contrato');
  const spec = '\nSpec: [Contrato](spec.md)\n';
  for (const estado of ['pendiente','en curso']) {
    const viejo = '# Anterior\n**Estado:** '+estado+spec;
    await guardar(plan,viejo);
    const r = iniciar();
    assert.notEqual(r.status,0);
    assert.match(r.stderr,/--actualizar/);
    assert.doesNotMatch(r.stdout,/Habilitado/);
    assert.equal(await readFile(join(raiz,plan),'utf8'),viejo);
  }
  assert.equal(await ejecutar(raiz,[plan,'--actualizar'],()=>{}),2);
  assert.notEqual(iniciar().status,0);
  for (const estado of ['cerrado','insumo']) {
    await guardar(plan,completo.replace('pendiente',estado)
      .replaceAll(negativa+'  |',negativa+' Revisado · sigue sin escritura |')+spec);
    assert.notEqual(iniciar().status,0,estado);
  }
  await guardar(plan,completo+spec);
  const r = iniciar();
  assert.equal(r.status,0,r.stderr);
  assert.match(r.stdout,/Habilitado PRUEBA/);
  assert.equal(await readFile(join(raiz,plan),'utf8'),completo+spec);
});

test('el índice y el PR frenan el paso a en curso, sin barrer cambios editoriales', async t=>{
  const {guardar,preparar,confirmar,rojos}=await repositorio(t);
  await guardar(ruta,'# Viejo\n**Estado:** pendiente');
  await preparar();
  await confirmar();
  await guardar(ruta,'# Editado\n**Estado:** pendiente');
  await preparar();
  assert.deepEqual(await rojos(),[]);
  await guardar(ruta,'# Editado\n**Estado:** cerrado');
  await preparar();
  assert.ok((await rojos()).some(h=>h.archivo===ruta));
  await guardar(ruta,'# Editado\n**Estado:** en curso');
  await preparar();
  assert.ok((await rojos()).some(h=>h.archivo===ruta));
  await confirmar();
  assert.ok((await rojos(['HEAD^','HEAD'])).some(h=>h.archivo===ruta));
});

test('el cierre local verifica el archivo y la prueba del front en el clon vecino', async t=>{
  const carpeta = await mkdtemp(join(tmpdir(),'premisas-web-'));
  t.after(()=>rm(carpeta,{recursive:true,force:true}));
  const raiz = join(carpeta,'back'), web = join(carpeta,'ArquitecturaBaseMutitenantFront','src');
  await mkdir(dirname(join(raiz,ruta)),{recursive:true});
  await mkdir(web,{recursive:true});
  await writeFile(join(raiz,plantilla),formato);
  const texto = completo.replace(negativa+'  |',fila+' Hecho · front/src/Button.tsx · front/src/Button.test.tsx · Se deshabilitó al confirmar |')
    .replaceAll(negativa+'  |',negativa+' Revisado · sigue sin escritura |');
  await git(raiz,['init','-q']);
  await writeFile(join(raiz,ruta),texto.replace('pendiente','cerrado'));
  await git(raiz,['add','.']);
  const errores = async ()=>(await controlar(raiz)).filter(h=>!h.aviso && /Premisas/.test(h.real));
  const cierre = () => ejecutar(raiz,[ruta,'--cierre'],()=>{});
  assert.equal(await cierre(),2);
  await writeFile(join(web,'Button.tsx'),'');
  assert.equal(await cierre(),2);
  assert.ok((await errores()).some(h=>h.real.includes('front/src/Button.test.tsx')));
  await writeFile(join(web,'Button.test.tsx'),'');
  assert.equal(await cierre(),0);
  assert.deepEqual(await errores(),[]);
});

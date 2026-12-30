import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdir, mkdtemp, rm, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import { git } from '../comun/git.mjs';
import { controlar } from '../reglas/cambio.mjs';
import { listaVigente } from './entregas.mjs';
import { PLAN } from './etapas.mjs';
import { detectar } from './detectores/premisas.mjs';

const plan = 'docs/plans/soporte/plan.md';
const tabla = `**Estado:** en curso
| Entrega | Estado |
|---|---|
| S1 · Ver | Integrada |
| S2 · Conversar | Pendiente |
| S2b · Avisos | Espera |
| S3 · Video | En curso |
| S4 · Parecidos | Pendiente |`;
const hoja = '[Soporte](soporte/plan.md) · S2 y S3 a S4';
const revisar = async (texto, ruta, archivo=plan)=>{
  const avisos = [];
  const archivos = [archivo,PLAN];
  await detectar({archivos:{archivos,existe:a=>archivos.includes(a)},
    leer:async a=>a===archivo?texto:ruta,avisar:a=>avisos.push(a)});
  return avisos.filter(a=>a.includes('Hoja de ruta'));
};

test('una etapa citada y el enlace al plan no cubren las demás entregas ni los sufijos', async ()=>{
  const avisos = await revisar(tabla,hoja+'\n~~~\nS2b\n~~~\n- 🟢 S2b');
  assert.equal(avisos.length,1);
  assert.match(avisos[0],/soporte\/plan.md:6 .*S2b/);
  assert.deepEqual(await revisar(tabla,hoja+' y S2B'),[]);
  for (const estado of ['pendiente','cerrado','insumo'])
    assert.deepEqual(await revisar(tabla.replace('en curso',estado).replace('Integrada','Pendiente'),''),[]);
});

test('las entregas numéricas pertenecen al plan correcto y se cuentan una sola vez',async ()=>{
  const texto = '**Estado:** en curso\n## Entrega 1 · Ver\n## Entrega 2 · Editar';
  const ruta = '[Soporte](soporte/plan.md) · entrega 1\n[Otra](otra/plan.md) · entrega 2';
  const avisos = await revisar(texto,ruta);
  assert.equal(avisos.length,1);
  assert.match(avisos[0],/Entrega 2/);
});

test('un hito verificado del área inicia el plan, sin dar por terminadas sus otras entregas',async ()=>{
  const texto = `**Estado:** pendiente
| # | Entrega | Espera |
|---|---|---|
| 1 | [N0 · Base](etapas/n00-cimientos/plan.md) | — |
| 2 | [N2 A · Recordatorios](etapas/n02-escalamientos/plan.md) | N1 |
| 3 | [N2 B · Demoras](etapas/n02-escalamientos/plan.md) | N1 |`;
  const avisos = await revisar(texto,'[Avisos](notificaciones/plan.md) · N2 A','docs/plans/notificaciones/plan.md');
  assert.equal(avisos.length,1);
  assert.match(avisos[0],/N2 B/);
});

async function repositorio(t) {
  const raiz = await mkdtemp(join(tmpdir(),'entregas-'));
  t.after(()=>rm(raiz,{recursive:true,force:true}));
  await git(raiz,['init','-q']);
  await mkdir(join(raiz,'docs/plans/soporte'),{recursive:true});
  const guardar = (ruta,texto)=>writeFile(join(raiz,ruta),texto);
  const commit = ()=>git(raiz,['-c','user.name=Prueba','-c','user.email=prueba@example.invalid','-c','commit.gpgsign=false','commit','-qm','Documentos']);
  const avisos = async revisiones=>(await controlar(raiz,revisiones)).filter(a=>a.real.includes('Hoja de ruta'));
  return {raiz,guardar,commit,avisos,preparar:()=>git(raiz,['add','.'])};
}

test('aviso en índice y PR al cambiar el plan o retirar una entrega solo en la hoja',async t=>{
  const {raiz,guardar,commit,avisos} = await repositorio(t);
  await guardar(PLAN,hoja);
  await guardar(plan,tabla.replace('S2b','S2'));
  await git(raiz,['add','.']);
  await commit();
  for (const [ruta,texto] of [[plan,tabla],[PLAN,hoja.replace('S2 y ','')]]) {
    await guardar(ruta,texto);
    await git(raiz,['add',ruta]);
    await guardar(PLAN,hoja+' y S2b');
    const indice = await avisos();
    if (ruta===PLAN) assert.equal(indice.length,1,'no repite los avisos ajenos al retiro');
    assert.ok(indice.some(a=>a.aviso && a.archivo===plan && a.real.includes(ruta===plan?'S2b':'S2 ·')));
    await commit();
    assert.deepEqual(await avisos(['HEAD~1','HEAD']),indice);
  }
  await git(raiz,['add',PLAN]);
  assert.deepEqual(await avisos(),[]);
});

test('la lista local distingue los pendientes de lo verde, el historial y lo posterior al corte',async ()=>{
  const guia = listaVigente(`### Terminar lo empezado · esta semana
**1. Soporte** · [plan](../../../docs/plans/soporte/plan.md)

- 🟢 S2b
- 🔵 S2, S3 y S4
**2. Otra** · [plan](../../../docs/plans/otra/plan.md)
- 🔵 S2b
### Después del corte
- 🔵 S2b`);
  const avisos = await revisar(tabla,guia);
  assert.equal(avisos.length,1);
  assert.match(avisos[0],/S2b/);
});

test('se distinguen subentregas conjuntas y un código de tarea dentro de otro plan',async ()=>{
  const texto = '**Estado:** en curso\n| Entrega | Resultado |\n|---|---|\n| N3 A · Preferencias | A |\n| N3 B · Envío | B |';
  assert.deepEqual(await revisar(texto,'[Soporte](soporte/plan.md) · N3 A y B'),[]);
  assert.equal((await revisar(texto,'[Soporte](soporte/plan.md) · N3 A\n[Otro](otro/plan.md) · N3 B')).length,1);
});

test('un estado integrado no tapa lo pendiente aunque coincida el identificador',async ()=>{
  const texto = tabla.replace('S1 · Ver | Integrada','S1 · Ver | Pendiente').replace('S2b · Avisos','S1 · Canal');
  const avisos = await revisar(texto,hoja+' y S1 · Ver');
  assert.equal(avisos.length,1);
  assert.match(avisos[0],/S1 · Canal/);
});

test('un plan en curso sin entregas identificables pide revisión y un plan pendiente no arranca solo por una tarea',async ()=>{
  const texto = '**Estado:** en curso\n| Tarea | Estado |\n|---|---|\n| F2 | Pendiente |';
  assert.match((await revisar(texto,''))[0],/a mano/);
  assert.deepEqual(await revisar(texto.replace('en curso','pendiente'),''),[]);
});

test('cada ticket de la tabla de entregas se contrasta por separado y las fases se acotan a su plan',async ()=>{
  const pendientes = '**Estado:** en curso\n| Ticket | Tipo y prioridad | Alcance |\n|---|---|---|\n| KAN-212 | Tarea | Uno |\n| KAN-216 | Tarea | Dos |';
  const avisos = await revisar(pendientes, '[Soporte](soporte/plan.md) · 212, 2160');
  assert.equal(avisos.length,1);
  assert.match(avisos[0],/KAN-216/);
  const fases = '**Estado:** en curso\n| Fase | Acción |\n|---|---|\n| 2 · Probar | Algo |';
  assert.deepEqual(await revisar(fases,'[Soporte](soporte/plan.md) · fase 2'),[]);
});

test('el mismo código requiere el nombre de cada parte y cuenta junto al título de la guía',async ()=>{
  const texto = tabla.replace('S1 · Ver | Integrada','S1 · Ver | Pendiente').replace('S2b · Avisos','S1 · Canal');
  assert.deepEqual(await revisar(texto,hoja+'\n- 🔵 Canal (S1)\n- 🔵 Ver (S1)'),[]);
});

test('una referencia sin el sufijo de la etapa y un título numérico de otro grupo no alcanzan',async ()=>{
  const texto = '**Estado:** en curso\n| Entrega | Estado |\n|---|---|\n| **1 · Atención** | Pendiente |\n| **2 · Canales** | Pendiente |';
  assert.equal((await revisar(texto,'[Soporte](soporte/plan.md) · entrega 1\n[Otra](otra/plan.md) · entrega 2')).length,1);
  assert.deepEqual(await revisar(texto,'[Soporte](soporte/plan.md) · entregas 1 y 2'),[]);
});

test('un cierre con rangos no se atribuye a los tickets en espera',async ()=>{
  const texto = '**Estado:** en curso · KAN-201 a 203 integrados. Solo se corrigió KAN-205.\n| Ticket | Alcance |\n|---|---|\n| KAN-202 | Primero |\n| KAN-204 | Segundo |\n| KAN-205 | Tercero |';
  const avisos = await revisar(texto,'');
  assert.equal(avisos.length,1);
  assert.match(avisos[0],/KAN-204/);
});

test('una integración parcial y dos tramos con el mismo código no se dan por cerrados',async ()=>{
  const texto = `**Estado:** en curso
| Entrega | Estado |
|---|---|
| [N1 · Preguntar](preguntar.md) (B1 y B2) | Integrada |
| [N1 · Historial](historial.md) (B3 a B10) | Integrada parcialmente |`;
  const ruta = '[Soporte](soporte/plan.md) · N1 · Preguntar';
  assert.equal((await revisar(texto,ruta)).length,1);
  assert.deepEqual(await revisar(texto,ruta+'\n- 🔵 Historial (N1, B3 a B10)'),[]);
});

test('revisión del resumen antes de decidir el inicio y sin cerrar otras entregas',async ()=>{
  const sinEstado = '**Estado:** pendiente · S1 integrada\n| Entrega | Alcance |\n|---|---|\n| S1 · Ver | Uno |\n| S2 · Editar | Dos |';
  for (const resumen of ['S1 integrada','S1 integrada y S2 en curso','S1 integrada y S2 pendiente']) {
    const avisos = await revisar(sinEstado.replace('S1 integrada',resumen),'');
    assert.equal(avisos.length,1);
    assert.match(avisos[0],/S2 · Editar/);
  }
  assert.deepEqual(await revisar(sinEstado.replace('S1 integrada','S1 no integrada'),''),[]);
  const numericas = sinEstado.replace('S1 integrada','entrega 1 integrada y entrega 2 integrada parcialmente')
    .replace('S1 · Ver','1 · Ver').replace('S2 · Editar','2 · Editar');
  assert.match((await revisar(numericas,''))[0],/Entrega 2 · Editar/);
  const explicita = tabla.replace('en curso','en curso · S1 integrada y S2 en curso');
  for (const texto of [explicita,explicita.replace('S2 en curso','S2 integrada')]) {
    const avisos = await revisar(texto,'S2b y S3 a S4');
    assert.equal(avisos.length,1);
    assert.match(avisos[0],/S2 · Conversar/);
  }
});

test('revisión de la guía hasta el siguiente corte de nivel dos o tres',async ()=>{
  for (const h of ['##','###']) {
    const vigente = listaVigente('S2b\n'+h+' Terminar lo empezado\n'+hoja+'\n'+h+' Después del corte\nS2b');
    const avisos = await revisar(tabla,vigente);
    assert.equal(avisos.length,1);
    assert.match(avisos[0],/S2b/);
  }
});

test('revisión de una hoja con varios enlaces en la misma línea, sin tomar referencias ajenas',async t=>{
  const {guardar,preparar,commit,avisos} = await repositorio(t);
  const soporte = '**Estado:** en curso · S1 integrada y S2 en curso\n| Entrega | Estado |\n|---|---|\n| S1 · Ver | Integrada |\n| S2 · Editar | Pendiente |\n| S2b · Avisos | Pendiente |\n## Entrega 1 · Nuevo\n## Entrega 2 · Publicar';
  const otra = ' y [Otra](otra/plan.md) · entrega 2 y S2 y S2b';
  const propia = '[Soporte](soporte/plan.md) · entrega 1';
  const completa = propia+' y entrega 2 y S2 y S2b'+otra;
  await guardar(plan,soporte);
  await guardar(PLAN,completa);
  await preparar();
  await commit();
  for (const ruta of [propia+otra,completa]) {
    await guardar(PLAN,ruta);
    await preparar();
    await guardar(PLAN,ruta===completa?propia+otra:completa);
    const preparados = await avisos();
    await commit();
    assert.deepEqual(await avisos(['HEAD~1','HEAD']),preparados);
    if (ruta===completa) assert.deepEqual(preparados,[]);
    else {
      assert.equal(preparados.length,3);
      for (const nombre of ['Entrega 2','S2 ·','S2b ·'])
        assert.ok(preparados.some(a=>a.aviso && a.real.includes(nombre)));
    }
  }
});

test('revisión de hijos en Git sin importar el catálogo ni los cambios sin preparar',async t=>{
  const {raiz,guardar,preparar,commit,avisos} = await repositorio(t);
  const maestro = 'docs/plans/notificaciones/plan.md';
  const hijo = 'docs/plans/notificaciones/etapas/n00-cimientos/plan.md';
  await mkdir(join(raiz,'docs/plans/notificaciones/etapas/n00-cimientos'),{recursive:true});
  const ruta = '[Notificaciones](notificaciones/plan.md)';
  await guardar(PLAN,ruta+' · N0 y N1');
  await guardar(maestro,'**Estado:** pendiente\n| Entrega | Espera |\n|---|---|\n| [N0 · Base](etapas/n00-cimientos/plan.md) | — |\n| N1 · Bandeja | N0 |');
  await guardar(hijo,'**Estado:** en curso');
  await preparar();
  await commit();
  await guardar(PLAN,ruta);
  await preparar();
  await guardar(hijo,'**Estado:** cerrado');
  const preparados = await avisos();
  await commit();
  await preparar();
  assert.deepEqual(await avisos(['HEAD~1','HEAD']),preparados);
  assert.equal(preparados.length,2);
  assert.ok(preparados.every(a=>a.aviso && a.archivo===maestro));
});

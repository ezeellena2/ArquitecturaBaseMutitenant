import assert from 'node:assert/strict';
import { test } from 'node:test';
import * as markdown from '../comun/markdown.mjs';
import { detectar } from './detectores/escenarios.mjs';

const base = 'docs/plans/notificaciones/etapas/n01-bandeja/';
const caso = '## Aceptación de contrato\n### AV-01A · Bandeja\n**Prueba.** Abrir.\n**Resultado exigido.** Muestra el historial.';
const plan = '**Spec:** [Bandeja](spec.md)\n| [AV-01A · Bandeja](spec.md#aceptación-de-contrato) | B1–B3, F1 |\n' +
  '| Pendiente · B1 (R) | K1 |\n| Pendiente · B2 | B1 |\n| Pendiente · B3 | B2 |\n| F1 · pendiente | K1 |';

async function revisar(datos) {
  const avisos = [];
  const ctx = { markdown, archivos:{ archivos:Object.keys(datos), existe:r=>Object.hasOwn(datos,r) },
    leer:async r=>datos[r], avisar:a=>avisos.push(a) };
  assert.deepEqual(await detectar(ctx), []); // El piloto solo avisa.
  return avisos.join('\n');
}
const bandeja = (s=caso,p=plan) => revisar({[base+'spec.md']:s, [base+'plan.md']:p});

test('lee las dos variantes, ignora ejemplos y comprueba tareas intermedias', async () => {
  const ejemplo = '\n~~~md\n'+caso+'\n~~~';
  for (const s of [caso,caso.replace('Prueba.** Abrir.\n**Resultado exigido.', 'Prueba y resultado exigido.')])
    assert.match(await bandeja(s+ejemplo), /1 caso.*0 avisos/);
  assert.match(await bandeja(caso,plan.replace('· B2 |','· B20 |')), /AV-01A.*B2\b/);
  assert.match(await bandeja(caso,plan.replace('B1–B3','B3–B1')), /rango/);
});

test('un plan puede separar sus tareas por entrega, y sus letras no se leen en los demás', async () => {
  const porEntrega = plan.replace('B1–B3, F1','A1, W5, F1')+'\n| A1 · El contrato (R) | K1 |\n| W5 · Ida y vuelta | A1 |';
  assert.match(await bandeja(caso,porEntrega), /1 caso.*0 avisos/);
  assert.match(await bandeja(caso,porEntrega.replace('A1, W5','A1, W6')), /AV-01A.*W6\b/);
  // En un plan sin tareas H, «H6» es un hallazgo.
  assert.match(await bandeja(caso,plan.replace('B1–B3, F1','B1–B3, F1 (H6)')), /1 caso.*0 avisos/);
});

test('ubica resultados vacíos, casos duplicados y asociaciones ausentes en ambos sentidos', async () => {
  assert.match(await bandeja(caso.split('Muestra')[0]), /spec.md:2.*AV-01A.*resultado/);
  assert.match(await bandeja(caso+'\n'+caso), /AV-01A.*repetido/);
  assert.match(await bandeja(caso,plan.replace('AV-01A','AV-01B')+'\nMencionar AV-01A'), /AV-01A.*sin fila/);
  assert.match(await bandeja('',plan), /AV-01A.*sin caso/);
  assert.match(await bandeja(caso,plan.replace('B1–B3, F1','pendiente')), /AV-01A.*sin tareas/);
  assert.match(await bandeja(caso,plan.replace('](spec.md#','](otra.md#')), /AV-01A.*destino/);
});

test('ninguna omisión convierte un área sin formato en cobertura comprobada', async () => {
  assert.match(await bandeja('', ''), /sin casos/);
  assert.doesNotMatch(await revisar({'docs/plans/legacy/plan.md':'Solo texto'}), /sin casos/);
});

test('los paneles exigen su especificación, el enlace a JP4 y los criterios de JP6', async () => {
  const raiz = 'docs/plans/trabajos-de-fondo/';
  const ruta = raiz+'10-tareas-de-plataforma/plan.md';
  const tareas = '**Spec:** [principal](spec.md)\n| Paso | Espera | Salida comprobable | Esfuerzo |\n|---|---|---|---|\n| JP6 · Pruebas | JP4 | Relevo | 1 |\n### JP4 · Job 15 · Plantillas';
  const datos = {[ruta]:tareas,[raiz+'10-tareas-de-plataforma/spec.md']:'# Paneles',
    [raiz+'10-mensajeria/plan.md']:'[Job 15](../10-tareas-de-plataforma/plan.md#jp4--job-15--plantillas)'};
  assert.match(await revisar(datos), /0 avisos/);
  datos[ruta]=tareas.replace('Relevo',' ').replace('Job 15','Job 16').replace('(spec.md)','(otra.md)');
  const salida = await revisar(datos);
  assert.match(salida,/JP6.*salida/i);
  assert.match(salida,/jp4--job-15/);
  assert.match(salida,/JP2.*especificación/);
});

test('controla el anexo real de Soporte y admite tareas desglosadas por letra', async () => {
  const ruta='docs/plans/soporte/';
  const anexo='spec-parte-contratos-y-pruebas.md';
  const datos = {[ruta+'plan.md']:'**Spec:** [H1–H2 y X1–X1]('+anexo+')\n| B1a · pendiente | A |\n| F1 · pendiente | K1 |',
    [ruta+anexo]:'### H1 · Retiro · B1/F1\nEjercicio.\n### H2 · Otro · F1\nEjercicio.\n### X1 · Relevo · B1\nEjercicio.'};
  assert.match(await revisar(datos), /0 avisos/);
  datos[ruta+anexo]=datos[ruta+anexo].replace('H2 · Otro · F1','H3 · Otro · F9');
  const salida=await revisar(datos);
  assert.match(salida,/H2.*falta/);
  assert.match(salida,/H3.*F9/);
});

test('la matriz de Módulos y las tablas de aceptación se leen donde ya viven', async () => {
  const matriz='docs/features/modulos-operacion.md';
  const datos = {'docs/plans/modulos-y-suscripciones/plan.md':'MS-01–02\n| B1 · Lista | K1 |',
    [matriz]:'| MS-01 | B1, N0–N3 | Verificar alta |\n| MS-02 | B2 | |',
    'docs/plans/auditoria/plan.md':'| Tarea | Archivos | Prueba dirigida |\n|---|---|---|\n| K1 · Alta | x | |\n\n| Otra | Cosa |'};
  const salida = await revisar(datos);
  assert.match(salida,/MS-02.*B2/);
  assert.match(salida,/MS-02.*resultado/);
  assert.match(salida,/K1.*Prueba dirigida/);
  assert.doesNotMatch(salida,/N0|Otra/);
});

test('un caso nuevo puede declararse en un anexo sin repetir el requisito en el plan', async () => {
  const dir='docs/plans/ejemplo/';
  const datos = {[dir+'spec-parte-uno.md']:caso.replace('AV-01A','EJ-01'),
    [dir+'plan.md']:plan.replaceAll('spec.md','spec-parte-uno.md').replace('AV-01A','EJ-01')};
  assert.match(await revisar(datos),/1 caso.*0 avisos/);
  datos[dir+'plan.md']=datos[dir+'plan.md'].replace('B1–B3','B1–F3');
  assert.match(await revisar(datos), /rango/);
});

test('Soporte resuelve las entregas agrupadas y avisa si falta la intermedia', async () => {
  const ruta = 'docs/plans/soporte/';
  const anexo = ruta+'spec-parte-contratos-y-pruebas.md';
  const revisarGrupo = grupo=>revisar({[ruta+'plan.md']:'| S1 | alta |\n| '+grupo+' | avisos |',
    [anexo]:'### H3 · Entregas · S1–S3\nEjercicio.'});
  assert.match(await revisarGrupo('S2–S3'), /0 avisos/);
  assert.match(await revisarGrupo('S3'), /H3.*S2/);
});

test('las etiquetas de cambio son opcionales para los casos anteriores y controladas cuando se declaran', async () => {
  assert.match(await bandeja(caso+'\n**Cambio.** Modificado'),/0 avisos/);
  assert.match(await bandeja(caso+'\n**Cambio.** Listo'),/AV-01A.*tipo de cambio/);
  assert.match(await bandeja(caso,plan.replace('#aceptación-de-contrato','#no-existe')), /AV-01A.*destino/);
  assert.match(await bandeja(caso.replace('AV-01A','sin-id')),/identificador/);
});

test('un enlace válido a otra sección y los marcadores vacíos no acreditan el caso', async () => {
  const spec = caso.replace('Muestra el historial.', '—')+'\n## Otro tema';
  const salida = await bandeja(spec,plan.replace('#aceptación-de-contrato','#otro-tema'));
  assert.match(salida,/AV-01A.*resultado/);
  assert.match(salida,/AV-01A.*destino/);
});

test('las áreas con anexos comparten claves dentro de su etapa, sin cruzarse con otra', async () => {
  const par = dir=>({[dir+'plan.md']:plan,[dir+'spec.md']:caso});
  const datos = {...par(base),...par('docs/plans/otro/')};
  assert.match(await revisar(datos), /2 casos.*0 avisos/);
  datos[base+'spec-parte-uno.md']=caso;
  assert.match(await revisar(datos), /AV-01A.*repetido/);
});

test('el plan y la matriz distinguen una prueba escrita de una fila pendiente', async () => {
  const datos={'docs/plans/ejemplo/plan.md':'| Tarea | Prueba dirigida |\n|---|---|\n| B1 | Pendiente |\n| F1 | Abrir |'};
  assert.match(await revisar(datos),/1 fila de pruebas completada/);
});

test('E10-R conserva los ceros de las tareas y detecta faltantes en el rango', async () => {
  const ruta = 'docs/plans/almacenamiento/10-historicos/';
  const revisarPlan = p => revisar({[ruta+'spec.md']:caso, [ruta+'plan.md']:p});
  const baseR = plan.replace('B1–B3, F1','R01–R03')+'\n| R01 | Inventario |\n| R02 | Regla |\n| R03 | Consultas |';
  assert.match(await revisarPlan(baseR), /1 caso.*0 avisos/);
  assert.match(await revisarPlan(baseR.replace('| R02 |','| R04 |')), /falta la tarea R02/);
});

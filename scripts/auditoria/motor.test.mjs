import test from 'node:test';
import assert from 'node:assert/strict';
import { evaluar, comparar, validarRevision, resumir } from './motor.mjs';

const caso = (estado, id = 'A01.1') => ({ id, estado, motivo: 'Prueba de ejemplo', fuente: 'fixture' });
const corte = { back: 'a'.repeat(40), front: 'b'.repeat(40), perfil: 'CI', catalogo: 'v1', horizonte: 'Hoy' };

test('la revisión documentada cuenta una vez sin aprobar ni evaluar al pendiente', () => {
  const pendiente = {...caso('pendiente','A01.2'), siguiente:'Acordar el límite y comparar la medición.'};
  const casos = [caso('falla'),pendiente,pendiente,caso('pendiente','A01.3'),caso('excluido','A01.4')];
  const r = evaluar(corte,casos,{'A01.1':['KAN-12','KAN-13'],'A01.3':['KAN-14']});
  assert.equal(r.total.revisados,2);
  assert.equal(r.areas[0].revision,100*2/3);
  assert.equal(r.areas[0].avance,100/3);
  assert.equal(r.areas[0].cumplimiento,0);
  assert.equal(r.controles[1].estado,'pendiente');
  assert.equal(r.controles[2].revisado,false);
  assert.equal(r.areas[1].revision,0);
  assert.deepEqual(r.hallazgos[0].tickets,['KAN-12','KAN-13']);
  assert.equal(evaluar(corte,[1,2,3,4].map(i=>caso('excluido','A01.'+i))).areas[0].revision,null);
});

test('rechaza pasos vacíos, referencias inválidas y tickets de controles inexistentes', () => {
  assert.throws(()=>evaluar(corte,[{...caso('pendiente'),siguiente:' '}]));
  assert.throws(()=>evaluar(corte,[{...caso('cumple'),siguiente:'Definir meta'}]));
  for (const mapa of [{'A01.1':['https://otro']},{'A99.9':['KAN-9']},{'A01.1':'KAN-9'}])
    assert.throws(()=>evaluar(corte,[],mapa));
});

test('distingue ausencia de medición, cero, reservas y exclusiones', () => {
  assert.equal(resumir(['pendiente']).cumplimiento, null);
  assert.equal(resumir(['falla']).cumplimiento, 0);
  assert.equal(resumir(['excluido']).avance, null);
  assert.deepEqual(resumir(['cumple','cumple','falla','pendiente']), {
    aplicables: 4, evaluados: 3, cumplen: 2, avance: 75, cumplimiento: 50
  });
  assert.equal(resumir(['cumple','reserva','excluido']).avance, 100);
});

test('consolida una vez por control y no oculta un bloqueo crítico', () => {
  const casos = [caso('cumple'), caso('cumple'), { ...caso('falla'), gravedad: 'Crítica' }];
  const r = evaluar(corte, casos);
  assert.equal(r.areas.length, 16);
  assert.equal(r.controles.length, 64);
  assert.equal(r.areas[0].avance, 25);
  assert.equal(r.areas[0].cumplimiento, 0);
  assert.equal(r.bloqueado, true);
  assert.equal(r.hallazgos.length, 1);
  assert.equal(evaluar(corte, [caso('cumple'), caso('pendiente')]).total.evaluados, 0);
});

test('rechaza evidencia inválida o de otra revisión', () => {
  assert.throws(() => evaluar(corte, [caso('cumple','A23.2')]));
  assert.throws(() => evaluar(corte, [{...caso('excluido'), motivo:''}]));
  assert.throws(() => validarRevision(corte, {...corte, front:'c'.repeat(40), casos:[]}));
  assert.throws(() => evaluar(corte, [caso('verde')]));
});

test('muestra dos causas distintas de un control y agrupa la misma causa repetida', () => {
  const a = caso('falla');
  const r = evaluar(corte, [a,a,{...a,motivo:'Otra causa',gravedad:'Crítica'}]);
  assert.equal(r.hallazgos.length,2);
  assert.equal(r.hallazgos[0].gravedad,'Crítica');
  assert.equal(r.total.evaluados,1);
});

test('compara solo la misma cobertura de casos y perfil, sin redondeo intermedio', () => {
  const a = [caso('cumple'),caso('falla','A01.2')];
  const antes = evaluar(corte, a);
  const despues = evaluar({...corte, front:'c'.repeat(40)},[caso('cumple'),caso('cumple','A01.2')]);
  assert.equal(comparar(despues, antes)[0], 25);
  assert.equal(comparar(evaluar({...corte,perfil:'otro'}, a),antes)[0], null);
  assert.equal(comparar(evaluar(corte,[caso('cumple')]), antes)[0], null);
});

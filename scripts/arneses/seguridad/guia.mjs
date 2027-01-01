// Proyección de solo lectura para el plan y para quien programa sin tener SEG abierto.
import { catalogo } from './catalogo.mjs';
import { seleccionar, validar } from './politica.mjs';

function pregunta(q) {
  const ids = catalogo.casos.filter(c => c.pregunta === q.id).map(c => c.id);
  return [
    '## ' + q.id + ' · ' + q.pregunta,
    '**Paso ' + q.paso + '.** ' + q.aplica + ' Casos principales ' + ids.join(', ') + '.',
    '**Respuesta exigida.** ' + q.respuesta,
    '**Comprobación.** ' + q.comprobacion,
    '**Señales.** ' + q.senales.join(', ') + ' · `' + q.regla + '`',
  ].join('\n\n');
}

function ficha(c) {
  const referencias = c.antecedentes.map(r => r.startsWith('front/') ? '`' + r + '`'
    : '[' + r.split('/').at(-1) + '](../../../../' + r + ')');
  return [
    '## ' + c.id + ' · ' + c.titulo,
    ['Orden ' + c.orden, c.pregunta, c.tarea, c.perfil, ...referencias].join(' · '),
    '**Control permitido.** ' + c.permitido,
    '**Prueba.** ' + c.prueba,
    '**Resultado exigido.** ' + c.esperado,
    '**Fallo que debe identificar.** ' + c.fallo,
  ].join('\n\n');
}

export function seccion(parte) {
  if (parte === 'preguntas') return catalogo.preguntas.map(pregunta).join('\n\n');
  const corte = catalogo.casos.findIndex(c => c.id === 'A17');
  const filas = parte === 'casos' ? catalogo.casos.slice(0, corte) : catalogo.casos.slice(corte);
  return filas.map(ficha).join('\n\n');
}

if (import.meta.main) {
  const args = process.argv.slice(2);
  const errores = validar(catalogo);
  if (errores.length) throw new Error(errores.join(', '));
  if (args.length === 1 && ['preguntas', 'casos', 'canales'].includes(args[0])) {
    console.log(seccion(args[0]));
  } else {
    const casos = args.length ? seleccionar(catalogo, args) : catalogo.casos;
    for (const q of catalogo.preguntas) {
      const grupo = casos.filter(c => c.pregunta === q.id);
      if (grupo.length) console.log([pregunta(q), ...grupo.map(ficha)].join('\n\n') + '\n');
    }
  }
}

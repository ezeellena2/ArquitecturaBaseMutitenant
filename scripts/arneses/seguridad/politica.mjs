// Reglas puras del contrato v1. No resuelven rutas ni lanzan pruebas.
const serie = (prefijo, n) => Array.from({ length: n }, (_, i) => prefijo + String(i + 1).padStart(2, '0'));
const preguntas = serie('Q', 13);
const casos = [...serie('V', 12), ...serie('A', 40)];
const primeraTanda = new Set(['V02', 'V08', 'V09', 'V10', 'V12', 'A02', 'A07', 'A26', 'A30']);
const perfiles = new Set(['Integración', 'Unidad', 'Integración y destino', 'CI', 'PostgreSQL',
  'Réplicas', 'Navegador', 'Proveedor simulado', 'Adaptador simulado', 'Cola de prueba',
  'CI y revisión', 'Ensayo aislado', 'Simulacro']);
const texto = t => typeof t === 'string' && t.trim().length > 0;
const lista = (l, acepta) => Array.isArray(l) && l.length > 0 && l.every(x => texto(x) && acepta(x));
const referencia = r => /^(?:(?:tests|src|front\/src)\/(?:[\w.-]+\/)*[\w.-]+\.(?:cs|tsx?)|(?:front\/)?\.github\/workflows\/(?:ci|secretos)\.yml|docs\/(?:operations|features|rules|architecture)\/[a-z-]+\.md)$/.test(r)
  && !r.split('/').some(p => p === '.' || p === '..');

export function validar(c) {
  const errores = [];
  if (c?.version !== 1) return ['Versión de catálogo incompatible'];
  for (const [filas, ids] of [[c.preguntas, preguntas], [c.casos, casos]]) {
    if (!Array.isArray(filas)) return ['Falta una tabla del catálogo'];
    const presentes = new Set(filas.map(f => f?.id));
    for (const id of ids) if (!presentes.has(id)) errores.push('Falta ' + id);
    if (presentes.size !== filas.length || filas.length !== ids.length) errores.push('Hay IDs repetidos o sin registrar');
  }
  if (errores.length) return errores;
  for (const q of c.preguntas) {
    if (![q.pregunta, q.aplica, q.respuesta, q.comprobacion].every(texto)
      || !Number.isInteger(q.paso) || q.paso < 1 || q.paso > 10
      || !lista(q.senales, s => /^[a-z]+$/.test(s)) || !/^docs\/rules\/[a-z-]+\.md$/.test(q.regla)
      || !c.casos.some(f => f.pregunta === q.id)) errores.push(q.id + ' sin regla, señal, respuesta o caso válido');
  }
  for (const f of c.casos) {
    if (!preguntas.includes(f.pregunta) || !perfiles.has(f.perfil) || !/^(B[3-9]|F1)$/.test(f.tarea)
      || ![1, 2, 3].includes(f.orden) || (f.orden === 1) !== primeraTanda.has(f.id)
      || (f.tarea === 'B3') !== (f.orden === 1) || f.selector !== 'SEG-' + f.id
      || ![f.titulo, f.permitido, f.prueba, f.esperado, f.fallo].every(texto)
      || f.fallo === f.esperado || !lista(f.antecedentes, referencia)) errores.push(f.id + ' tiene un contrato inválido');
  }
  return errores;
}

export function seleccionar(c, senales) {
  const errores = validar(c);
  if (errores.length) throw new Error(errores.join(', '));
  if (!lista(senales, s => c.preguntas.some(q => q.senales.includes(s)))) throw new Error('Falta clasificar la operación');
  const activas = c.preguntas.filter(q => q.senales.some(s => senales.includes(s)));
  return c.casos.filter(f => activas.some(q => q.id === f.pregunta));
}

// Solo compara muestras sintéticas. No acepta una autoevaluación como resultado del producto.
// La revisión independiente se entrega por separado, nunca sale de la muestra.
export function contrastar(caso, revision, datos, control) {
  if (!texto(revision) || datos?.revision !== revision || datos.id !== caso.id
    || datos.selector !== caso.selector || datos.perfil !== caso.perfil) return 'incompleto';
  const pares = [[datos.permitido, caso.permitido], [datos.denegado, caso.esperado]];
  if (pares.some(([valor, esperado]) => texto(valor) && valor !== esperado)) return 'falló';
  if (datos.exclusion !== undefined) {
    const revisada = texto(datos.exclusion) && control?.motivo === datos.exclusion
      && control.revision === revision && control.id === caso.id && control.aplicable === false
      && texto(control.autor) && texto(control.revisor) && control.autor.trim() !== control.revisor.trim();
    return revisada ? 'excluido' : 'incompleto';
  }
  if (datos.omitido !== false || !Number.isSafeInteger(datos.cantidad) || datos.cantidad < 1
    || pares.some(([valor]) => !texto(valor))) return 'incompleto';
  return 'coincide';
}

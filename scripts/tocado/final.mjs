// El control obligatorio del CI (build-and-test): verde solo si cada trabajo terminó como tenía que terminar. Un trabajo
// salteado vale si «alcance» decidió saltearlo, nunca por un error.
import { appendFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

/**
 * Lo que recibe del yml son textos cortos, no la lista de pruebas: Linux corta una variable de entorno en 131.072 bytes y
 * la pasada completa ya ocupaba 116.000.
 * @param elegido { tipo, conFormato: 'true' | 'false', partes: la cantidad de trabajos de integración }
 */
export function esperadoDe({ tipo, conFormato, partes }) {
  if (['manual', 'repetido', 'hecho'].includes(tipo)) return { formato: 'skipped', compilar: 'skipped', arquitectura: 'skipped', integracion: 'skipped' };
  if (!['cambio', 'completo'].includes(tipo) || !['true', 'false'].includes(conFormato) || !/^\d+$/.test(partes ?? '')) return null;
  if (tipo === 'completo' && partes === '0') return null;
  return { formato: conFormato === 'true' ? 'success' : 'skipped', compilar: 'success', arquitectura: 'success', integracion: partes === '0' ? 'skipped' : 'success' };
}

/** Los problemas de la corrida; ninguno es verde. */
export function problemasDe(elegido, resultados) {
  if (resultados.alcance !== 'success') return ['No se pudo elegir qué probar.'];
  const esperado = esperadoDe(elegido);
  if (!esperado) return ['No se entiende qué se eligió probar.'];
  const nombres = { formato: 'Verificar formato', compilar: 'Compilar y tests rápidos', arquitectura: 'Reglas de arquitectura', integracion: 'Integración' };
  return Object.entries(esperado).filter(([id, resultado]) => resultados[id] !== resultado)
    .map(([id, resultado]) => `${nombres[id]}: terminó en ${resultados[id] || 'nada'} y se esperaba ${resultado}.`);
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const e = process.env;
  const problemas = problemasDe({ tipo: e.TIPO, conFormato: e.CON_FORMATO, partes: e.PARTES },
    { alcance: e.ALCANCE, formato: e.FORMATO, compilar: e.COMPILAR, arquitectura: e.ARQUITECTURA, integracion: e.INTEGRACION });
  const texto = problemas.length
    ? ['### No pasó', '', ...problemas.map((p) => `- ${p}`), '', 'El resumen de cada trabajo en rojo dice qué falló y con qué comando se repite en la PC.'].join('\n')
    : '### Pasó todo lo que había que probar';
  appendFileSync(e.GITHUB_STEP_SUMMARY, `${texto}\n`);
  console.log(texto);
  if (problemas.length) process.exitCode = 1;
  else if (process.argv[2]) writeFileSync(process.argv[2], JSON.stringify({ arbol: e.ARBOL, commit: e.GITHUB_SHA, corrida: e.GITHUB_RUN_ID }));
}

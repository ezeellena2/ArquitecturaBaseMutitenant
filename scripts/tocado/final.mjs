// El control obligatorio del CI (build-and-test): verde solo si cada trabajo terminó como tenía que terminar. Un trabajo
// salteado vale si «alcance» decidió saltearlo, nunca por un error.
import { appendFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

export function esperadoDe({ tipo, formato, partes }) {
  if (['manual', 'repetido', 'hecho'].includes(tipo)) return { formato: 'skipped', compilar: 'skipped', arquitectura: 'skipped', integracion: 'skipped' };
  if (!['cambio', 'completo'].includes(tipo) || !Array.isArray(partes) || (tipo === 'completo' && !partes.length)) return null;
  return { formato: formato === 'nada' ? 'skipped' : 'success', compilar: 'success', arquitectura: 'success', integracion: partes.length ? 'success' : 'skipped' };
}

/** Los problemas de la corrida; ninguno es verde. */
export function problemasDe(trabajos) {
  const { alcance } = trabajos;
  if (alcance?.result !== 'success') return ['No se pudo elegir qué probar.'];
  let partes = null;
  try { partes = JSON.parse(alcance.outputs.partes || '[]'); } catch { /* sin partes legibles no hay verde */ }
  const esperado = esperadoDe({ ...alcance.outputs, partes });
  if (!esperado) return ['No se entiende qué se eligió probar.'];
  const nombres = { formato: 'Verificar formato', compilar: 'Compilar y tests rápidos', arquitectura: 'Reglas de arquitectura', integracion: 'Integración' };
  return Object.entries(esperado).filter(([id, resultado]) => trabajos[id]?.result !== resultado)
    .map(([id, resultado]) => `${nombres[id]}: terminó en ${trabajos[id]?.result ?? 'nada'} y se esperaba ${resultado}.`);
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const trabajos = JSON.parse(process.env.TRABAJOS);
  const problemas = problemasDe(trabajos);
  const texto = problemas.length
    ? ['### No pasó', '', ...problemas.map((p) => `- ${p}`), '', 'El resumen de cada trabajo en rojo dice qué falló y con qué comando se repite en la PC.'].join('\n')
    : '### Pasó todo lo que había que probar';
  appendFileSync(process.env.GITHUB_STEP_SUMMARY, `${texto}\n`);
  console.log(texto);
  if (problemas.length) process.exitCode = 1;
  else if (process.argv[2]) writeFileSync(process.argv[2], JSON.stringify({ arbol: trabajos.alcance.outputs.arbol, commit: process.env.GITHUB_SHA, corrida: process.env.GITHUB_RUN_ID }));
}

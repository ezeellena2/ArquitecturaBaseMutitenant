import { controlar, describir } from '../cambio.mjs';

export const nombre = 'cambio';

export async function detectar(ctx) {
  if (!ctx.opciones.detectar) throw new Error('Usá reglas --detectar.');
  const hallazgos = await controlar(ctx.raiz);
  for (const h of hallazgos.filter(h => h.aviso)) ctx.avisar(describir(h));
  return hallazgos.filter(h => !h.aviso).map(h => ctx.crear({
    ...h, accion:'humano', clave:h.linea + '-' + h.tipo,
  }));
}

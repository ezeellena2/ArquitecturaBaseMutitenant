/** Solo informa. El PR usa las mismas comprobaciones sobre los planes de su cambio. */
import { esPlan } from '../../comun/planes.mjs';
import { adoptado, catalogo, evaluar, plantilla, resumen, terminado } from '../preguntas.mjs';

export const nombre = 'premisas';

export async function detectar(ctx) {
  const errores = [];
  let lista;
  for (const archivo of ctx.archivos.archivos.filter(esPlan)) {
    const texto = await ctx.leer(archivo);
    if (terminado(archivo,texto)) continue;
    if (!adoptado(texto)) {
      ctx.avisar?.(archivo+' · Premisas · plan anterior al formato, retomalo con --actualizar');
      continue;
    }
    lista ??= catalogo(await ctx.leer(plantilla));
    const resultado = evaluar(texto,lista);
    ctx.avisar?.(archivo+' · '+resumen(resultado));
    for (const a of resultado.avisos) ctx.avisar?.(archivo+':'+a.linea+' · 🟡 '+a.real);
    for (const {linea,real} of resultado.errores)
      errores.push(ctx.crear({archivo,linea,tipo:nombre,clave:real,real,accion:'humano'}));
  }
  return errores;
}

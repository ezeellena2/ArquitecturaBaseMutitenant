/** Solo informa. El PR usa las mismas comprobaciones sobre los planes de su cambio. */
import { readFile } from 'node:fs/promises';
import { PLAN } from '../etapas.mjs';
import { faltantes, listaVigente } from '../entregas.mjs';
import { esPlan } from '../../comun/planes.mjs';
import { adoptado, catalogo, evaluar, plantilla, resumen, terminado } from '../preguntas.mjs';

export const nombre = 'premisas';

export async function detectar(ctx) {
  const errores = [];
  let lista;
  const guia = ctx.opciones?.guia;
  const hoja = guia ? listaVigente(await readFile(guia,'utf8')) :
    ctx.archivos.existe?.(PLAN) ? await ctx.leer(PLAN) : '';

  for (const archivo of ctx.archivos.archivos.filter(esPlan)) {
    const texto = await ctx.leer(archivo);
    if (terminado(texto)) continue;
    for (const a of faltantes(archivo,texto,hoja)) ctx.avisar?.(archivo+':'+a.linea+' · 🟡 '+a.real);
    if (!adoptado(texto)) {
      ctx.avisar?.(archivo+' · Premisas · plan anterior al formato, retomalo con --actualizar');
      continue;
    }
    lista ??= catalogo(await ctx.leer(plantilla));
    // En el barrido se informa la deuda previa. El cambio verifica la base y el coordinador exige la fila al iniciar.
    const resultado = evaluar(texto,lista,false,undefined,true);
    ctx.avisar?.(archivo+' · '+resumen(resultado));
    for (const a of resultado.avisos) ctx.avisar?.(archivo+':'+a.linea+' · 🟡 '+a.real);
    for (const {linea,real} of resultado.errores)
      errores.push(ctx.crear({archivo,linea,tipo:nombre,clave:real,real,accion:'humano'}));
  }
  return errores;
}

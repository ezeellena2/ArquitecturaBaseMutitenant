import { carpeta, esPlan, propuestaIA } from '../../comun/planes.mjs';
import { programa, porPlan, declaraciones } from '../../coordinador/programa.mjs';
import { PLAN, CARPETA } from '../etapas.mjs';
import { revisarCatalogos } from '../catalogos.mjs';

export const nombre = 'programa';

// Un plan que se referencia a sí mismo o a un anexo no sustituye a la spec principal.
export async function contrastar(ctx, fases, prefijo = 'etapa-', indice = PLAN) {
  const errores = [];
  function anotar(archivo, tipo, clave, real) {
    errores.push(ctx.crear({archivo,linea:1,tipo,clave,real,accion:'humano'}));
  }
  const planes = ctx.archivos.archivos.filter(a=>/^docs\/plans\/\d{4}-\d\d-\d\d-[^/]+\.md$/.test(a));
  for (const f of fases) {
    if (!f.plan || f.estado==='verificada') continue;
    const dir = carpeta(f.plan);
    const candidatos = planes.filter(p=>p.replace(/^docs\/plans\/\d{4}-\d\d-\d\d-/,'')===prefijo+f.plan+'.md');
    if (dir && ctx.archivos.existe(dir+'/plan.md')) candidatos.push(dir+'/plan.md');
    if (!candidatos.length) anotar(indice,'falta-plan',f.id,'Falta el plan de '+f.id+' · '+f.plan);
    if (candidatos.length>1) anotar(indice,'plan-repetido',f.id,candidatos.join(', '));
    const actual = candidatos.some(esPlan) || (!candidatos.length && dir && !ctx.archivos.existe(CARPETA+'/'+f.spec+'.md'));
    const base = actual ? carpeta(f.spec)+'/spec' : CARPETA+'/'+f.spec;
    const principal = base+'.md';
    if (!ctx.archivos.existe(principal)) {
      anotar(indice,'falta-spec',f.id,'Falta '+principal);
      continue;
    }
    for (const ruta of candidatos) {
      const {propias,nombres:declaradas,faltantes = []} = declaraciones(await ctx.leer(ruta),f.spec,ruta);
      if (!propias)
        anotar(ruta,'spec-ajena',f.id,faltantes.length ? 'La línea Spec debe incluir '+faltantes.join(', ')
          : 'La línea Spec debe identificar '+principal+' y solo sus partes');
      for (const parte of ctx.archivos.archivos.filter(a=>a.startsWith(base+'-parte-') && a.endsWith('.md'))) {
        if (!faltantes.includes(parte) && !declaradas.includes(f.spec+parte.slice(base.length,-3)))
          anotar(ruta,'parte-sin-declarar',parte,'La línea Spec no incluye '+parte);
      }
      for (const parte of declaradas.filter(s=>s.startsWith(f.spec+'-parte-'))) {
        const archivo = base+parte.slice(f.spec.length)+'.md';
        if (!ctx.archivos.existe(archivo)) anotar(ruta,'falta-parte',parte,'Falta '+archivo);
      }
    }
  }
  return errores;
}

export async function detectar(ctx, leerFront) {
  const fases = programa.filter(f=>f.plan && f.spec);
  const errores = await contrastar(ctx,fases);
  errores.push(...await revisarCatalogos(ctx,leerFront));
  for (const archivo of ctx.archivos.archivos) {
    if ((/^docs\/plans\/\d{4}-\d\d-\d\d-etapa-[^/]+\.md$/.test(archivo) || (esPlan(archivo) && archivo.includes('/etapas/') && !propuestaIA.test(archivo) && !archivo.endsWith('/v7a-modernizacion-visual/plan.md'))) && !porPlan(archivo))
      errores.push(ctx.crear({archivo,linea:1,tipo:'plan-sin-etapa',clave:archivo,
        real:'Registrar la clave y los requisitos de '+archivo+' en el programa',accion:'humano'}));
  }
  ctx.avisar?.('Programa · '+programa.length+' hitos · '+fases.length+' pares de plan y spec');
  return errores;
}

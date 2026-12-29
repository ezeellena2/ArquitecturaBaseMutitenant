/** Usa el mismo índice o commit que el resto de las reglas. No examina los planes ajenos al cambio. */
import { posix } from 'node:path';
import { esPlan } from '../comun/planes.mjs';
import { enlaces, secciones } from '../comun/markdown.mjs';
import { adoptado, catalogo, estado, evaluar, plantilla, resumen, terminado } from '../alinear-etapas/preguntas.mjs';
import { existeArchivo } from '../alinear-etapas/premisas.mjs';
import { git } from '../comun/git.mjs';
import { leerRecurso } from './recursos.mjs';

const ficha = archivo => /^docs\/features\/(?!README\.md$)[^/]+\.md$/.test(archivo);

export async function revisarPremisas(raiz,revision,cambios) {
  const salida = [];
  const planes = new Map();
  function aviso(archivo,real,aviso=false,linea=1) {
    salida.push({archivo,linea,tipo:'documentacion',aviso,real:'Premisas · '+real});
  }
  for (const {archivo,antes,despues} of cambios) {
    if (esPlan(archivo)) {
      if (!despues && (!adoptado(antes) || terminado(antes))) continue;
      if (antes && terminado(antes) && estado(antes)===estado(despues)) continue;
      if (estado(despues)==='insumo' && !adoptado(antes)) continue;
      if (antes && !adoptado(antes) && !adoptado(despues)) {
        const inicio = estado(despues)==='en curso' && estado(antes)!=='en curso';
        aviso(archivo,'plan anterior al formato, completá los diez pasos con premisas.mjs --actualizar',!inicio && !terminado(despues));
        continue;
      }
      planes.set(archivo,despues);
    } else if (!antes && archivo.endsWith('/spec.md') && !terminado(despues)) {
      const ruta = posix.join(posix.dirname(archivo),'plan.md');
      if (!planes.has(ruta)) planes.set(ruta,await leerRecurso(raiz,revision,ruta));
      if (!planes.get(ruta)) aviso(archivo,'falta el plan de la nueva especificación');
    }
  }

  // Una ficha nueva puede apuntar a un plan ya existente. Las subpáginas no crean otro plan.
  for (const {archivo,antes,despues} of cambios) {
    if (antes || !ficha(archivo) || !secciones(despues).some(s=>s.titulo==='Carpetas')) continue;
    const vinculo = enlaces(despues).map(e=>posix.join(posix.dirname(archivo),e.ruta)).find(esPlan);
    if (vinculo && !planes.has(vinculo)) planes.set(vinculo,await leerRecurso(raiz,revision,vinculo));
    if (!vinculo && await leerRecurso(raiz,revision,plantilla))
      aviso(archivo,'enlazá el plan de la funcionalidad desde la ficha nueva');
  }
  if (!planes.size) return salida;
  const lista = catalogo(await leerRecurso(raiz,revision,plantilla));
  for (const [archivo,texto] of planes) {
    if (!adoptado(texto)) {
      aviso(archivo,'falta el plan con diez pasos. Usá premisas.mjs antes de programar o retirar el plan');
      continue;
    }
    const destinos = new Map();
    const resultado = evaluar(texto,lista,estado(texto)==='cerrado',(ruta,linea)=>{
      if (!ruta.startsWith('front/')) destinos.set(ruta,linea);
      else if (!revision && !existeArchivo(raiz,ruta)) aviso(archivo,'no se encontró '+ruta,false,linea);
      else aviso(archivo,'contrastá '+ruta+' con el PR del front',true,linea);
    });
    if (destinos.size) {
      const args = revision ? ['ls-tree','-z','--name-only',revision] : ['ls-files','-z'];
      const rutas = await git(raiz,['--literal-pathspecs',...args,'--',...destinos.keys()]);
      for (const ruta of rutas.split('\0')) destinos.delete(ruta);
      for (const [ruta,linea] of destinos) resultado.errores.push({linea,real:'no se encontró '+ruta});
    }
    if (estado(texto)==='insumo') aviso(archivo,'un insumo no sustituye el cierre');
    const cuenta = resumen(resultado);
    if (resultado.errores.length || resultado.avisos.length || !texto.includes('> '+cuenta))
      aviso(archivo,cuenta.slice('Premisas · '.length)+(texto.includes('> '+cuenta)?'':' · actualizá el encabezado con --actualizar'),true);
    for (const e of resultado.errores) aviso(archivo,'🔴 '+e.real,false,e.linea);
    for (const a of resultado.avisos) aviso(archivo,'🟡 '+a.real,true,a.linea);
  }
  return salida;
}

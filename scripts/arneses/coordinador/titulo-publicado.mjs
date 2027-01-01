// Una clave interna al inicio de un título en negrita. Fuera de esa supresión, conservar la fuente y el MDX.
import { lineas } from '../comun/markdown.mjs';
import { git } from '../comun/git.mjs';
import { controlar, describir } from '../reglas/cambio.mjs';

export function sinClave(key,texto) {
  const prefijo='**'+key+' · ';
  const filas=lineas(texto).filter(l=>l.contenido.startsWith(prefijo));
  if (filas.length!==1 || filas[0].codigo || /[\0\uFFFD]/.test(texto) ||
      !/^[\p{L}\d][\p{L}\d ,:¿?¡!()–-]*\.\*\*(?: |$)/u.test(filas[0].contenido.slice(prefijo.length)))
    throw new Error('Se requiere un único título en negrita con la clave del ticket, fuera de código.');
  const limpio=texto.replace(filas[0].contenido,()=> '**'+filas[0].contenido.slice(prefijo.length));
  if (new RegExp('\\b'+key+'\\b','i').test(limpio)) throw new Error('La clave sigue visible en la ficha.');
  return limpio;
}

export async function comprobarTitulo(back,key,path,padre,hijo,antes,despues) {
  if (sinClave(key,antes)!==despues) throw new Error('Solo puede retirarse la clave del título publicado.');
  const { convert }=await import('../../docs-site/build.mjs');
  const pagina=path.slice('docs/'.length);
  if (sinClave(key,convert(antes,pagina))!==convert(despues,pagina))
    throw new Error('El título convertido para Mintlify no conserva la página.');
  await git(back,['diff','--check',padre,hijo,'--']);
  const hallazgos=await controlar(back,[padre,hijo]);
  if (hallazgos.length) throw new Error(hallazgos.map(describir).join('\n'));
}

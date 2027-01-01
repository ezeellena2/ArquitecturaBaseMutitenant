// Una página del manual ya entregada. La huella acordada cubre la fuente completa, incluidos espacios y saltos.
import { secciones } from '../comun/markdown.mjs';
import { git } from '../comun/git.mjs';
import { controlar, describir } from '../reglas/cambio.mjs';
import { comprobarCommit } from '../../docs-site/impacto.mjs';
import { huellaIndividual } from './devolucion.mjs';

export function acuerdo(args) {
  const [ejemplo,prueba,esperada]=args;
  if (args.length!==3 || !/^[0-9a-f]{64}$/.test(esperada)) throw new Error('Falta la huella acordada del manual.');
  if (![ejemplo,prueba].every(n=>/^[1-9]\d{0,5}$/.test(n)) || Number(ejemplo)>=Number(prueba))
    throw new Error('Indicá las dos líneas del ejemplo y la prueba, en orden.');
  return {ejemplo:Number(ejemplo),prueba:Number(prueba),esperada};
}

function parrafos(texto,{ejemplo,prueba}) {
  const filas=texto.split('\n');
  const apartados=secciones(texto);
  const error=new Error('Solo dos párrafos de texto del manual, en Paso a paso y al inicio de Para probar.');
  // El bloque de enlaces usa un número literal de columnas. La comparación íntegra conserva también ese bloque.
  const contenido=texto.replace(/^<CardGroup cols=\{\d+\}>$/gm,'<CardGroup>');
  if (/[\r\0\uFFFD{}]|<!--|-->|<\/?(?:pre|code|script|style)\b/i.test(contenido)) throw error;
  return [ejemplo,prueba].map((n,i)=>{
    const titulo=i?'Para probar':'Paso a paso';
    const partes=apartados.filter(s=>s.titulo===titulo);
    const fila=partes[0]?.lineas.find(l=>l.n===n);
    if (partes.length!==1 || !fila || fila.codigo || filas[n-2]!=='' || filas[n]!=='' ||
        (i && n!==partes[0].linea+2)) throw error;
    const sangria=fila.contenido.match(/^ */)[0];
    if (sangria && (i || sangria!=='    ' ||
        !/^  <Step title="[^"]+">$/.test(filas.slice(0,n-1).findLast(l=>/^  <\/?Step\b/.test(l))??'')))
      throw error;
    // No admitir enlaces, expresiones, etiquetas, listas, ni formato salvo palabras en negrita.
    const frase=fila.contenido.slice(sangria.length);
    const simple=frase.replace(/\*\*([\p{L}\d]+(?: [\p{L}\d]+)*)\*\*/gu,'$1');
    if (!/^\p{L}[\p{L}\d ,¿?¡!.]+\.$/u.test(simple) || /\w\.\w/.test(simple) ||
        filas.indexOf(fila.contenido)!==filas.lastIndexOf(fila.contenido)) throw error;
    return {sangria,contenido:fila.contenido};
  });
}

export function comprobarOrigen(texto,datos) {
  if (huellaIndividual(texto)===datos.esperada) throw new Error('La huella debe corresponder al manual corregido.');
  return parrafos(texto,datos);
}

export async function cotejarTexto(antes,despues,datos) {
  const origen=comprobarOrigen(antes,datos);
  if (huellaIndividual(despues)!==datos.esperada) throw new Error('La huella del manual no coincide con el acuerdo.');
  const final=parrafos(despues,datos);
  const reemplazar=texto=>texto.split('\n').map(l=>{
    const i=origen.findIndex(p=>p.contenido===l);
    return i<0?l:final[i].contenido;
  }).join('\n');
  if (origen.some((p,i)=>p.sangria!==final[i].sangria || p.contenido===final[i].contenido) ||
      reemplazar(antes)!==despues) throw new Error('Solo pueden cambiar las dos líneas del manual acordadas.');
  const { foldTesting }=await import('../../docs-site/build.mjs');
  const pagina=foldTesting(antes);
  if (pagina===antes || !origen.every(p=>pagina.split('\n').includes(p.contenido)) ||
      reemplazar(pagina)!==foldTesting(despues)) throw new Error('La conversión del manual para Mintlify difiere.');
}

export async function comprobarManual(roots,ficha,hijo,antes,despues,entrega) {
  const {padre,manual}=ficha;
  await cotejarTexto(antes,despues,manual);
  const back=roots.back;
  await git(back,['diff','--check',padre,hijo,'--']);
  const hallazgos=await controlar(back,[padre,hijo]);
  if (hallazgos.length) throw new Error(hallazgos.map(describir).join('\n'));
  // El hijo por sí solo es documental. El conjunto debe seguir cubriendo el producto entregado.
  const mensaje=await git(back,['log','-1','--format=%B',padre]);
  await comprobarCommit(roots,'back',entrega.verde.bases.back,hijo,mensaje,entrega);
  return 'manual de Mintlify · líneas '+manual.ejemplo+' y '+manual.prueba+' · '+manual.esperada;
}

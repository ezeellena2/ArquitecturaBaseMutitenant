import { git } from '../comun/git.mjs';

// Un puerto nuevo del núcleo que otras áreas podrían usar se declara como pieza común (docs/rules/integrarse-con-lo-comun.md).
// CommonPieceIntegrationTests controla las piezas declaradas, pero no se entera de una que nadie declaró: por eso se avisa acá.
const puerto = /^src\/[^/]+\.Application\/Interfaces\/(?:[^/]+\/)*I[A-Z]\w*(?:Source|Sink|Channel|Participant|Contributor|Observer)\.cs$/;
const lista = ':(glob)tests/*/CommonPieces.txt';

export async function revisarPiezas(raiz, revisiones, altas) {
  const puertos = altas.filter(ruta => puerto.test(ruta));
  if (!puertos.length || (await git(raiz,['diff','--name-only',...revisiones,'--',lista])).trim()) return [];
  return puertos.map(archivo => ({archivo, linea:1, tipo:'integrarse-con-lo-comun', aviso:true,
    real:'Si otras áreas lo pueden usar, declaralo como pieza común y contestá por todas en CommonPieces.txt.'}));
}

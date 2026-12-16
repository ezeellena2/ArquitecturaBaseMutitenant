import { finDeclaracion } from './operaciones.mjs';
import { esControlador } from './http.mjs';

const libres = 'textos-libres', datos = 'datos-personales';

export function revisarTextos(archivo,codigo,buscar,marcar) {
  buscar(/\b(?:HasMaxLength|MaxLength|MaximumLength|Length|StringLength)\s*\(\s*\d+/g,libres,
    'Usá el límite compartido de Domain en la validación y en EF. Consultá TextLimitsTests.');
  if (archivo.includes('.Api/'))
    buscar(/\[\s*(?:property\s*:\s*)?RawText(?:Attribute)?\s*\]\s*(?:public\s+)?(?:required\s+)?string\s*\??\s+\w*(?:Name|Title|Description|Comment|Notes?|Message|Text)\b/g,libres,
      'RawText omite la limpieza del JSON. Verificá si hace falta conservar el contenido literal.',true);
  if (esControlador(archivo) || /\.Application\/.*Services\//.test(archivo))
    buscar(/\b(?:request|input)\s*\.\s*\w*(?:Name|Title|Description|Comment|Notes?|Message|Text)\s*[!?]?\.\s*Trim\s*\(\s*\)/g,libres,
      'Revisá si el conversor JSON ya limpió el texto. Para otras entradas usá TextNormalizer.',true);
  buscar(/\bIStringLocalizer\b/g,'textos-y-traducciones',
    'Usá el envoltorio de recursos del tema y agregá la clave en español e inglés.');

  if (archivo.includes('.Infrastructure/')) {
    buscar(/\b(?:_?(?:context|db|database|dbContext)\s*\.\s*(?:Users|LegalAcceptances)|Set\s*<\s*(?:ApplicationUser|LegalAcceptance)\s*>\s*\(\s*\))\s*\.\s*(?:Remove(?:Range)?|(?:Where\s*\([^;{}]*?\)\s*\.\s*)?ExecuteDelete(?:Async)?)\s*\(/g,
      datos,'Conservá la identidad anonimizada y la prueba de aceptación legal. Retirá los metadatos personales en la baja.');
    if (/\/Persistence\/(?:Readers|Repositories)\//.test(archivo))
      buscar(/\bmethod\.(?:Value|NormalizedValue)\s*==/g,datos,
        'La búsqueda global por valor de un método de ingreso corresponde a Identity. Consultá IdentityStorageAccessTests.');
    if (archivo.includes('/Modules/'))
      buscar(/\b_?(?:context|db|database|dbContext)\s*\.\s*(?:(?:Users|LoginMethods|LoginCodes|LegalAcceptances)\b|Set\s*<\s*(?:ApplicationUser|LoginMethod|LoginCode|LegalAcceptance)\s*>)/g,
        datos,'Revisá el acceso a identidad desde un módulo. Pedí los datos mínimos por el puerto del núcleo.',true);
  }

  if (!codigo.includes('AccountDeletionParticipant')) return;
  for (const tipo of codigo.matchAll(/\bclass\s+\w+[^;{}]*:\s*[^;{}]*\bI?AccountDeletionParticipant\b/g)) {
    const cuerpo = codigo.slice(tipo.index,finDeclaracion(codigo,tipo.index));
    for (const m of cuerpo.matchAll(/\b(?:_?\w*[Tt]enantScope\s*\.\s*Enter|ExecuteInTransactionAsync)\s*\(/g))
      marcar(tipo.index+m.index,m[0].length,datos,
        'El participante de baja usa el alcance y la transacción de quien lo llama. No abras otros.');
  }
}

import { finDeclaracion } from './operaciones.mjs';
import { argumentos } from './valores.mjs';

const campo = /(?<tipo>string|(?:System\.)?String|int|long)(?:\s*\?\s*|\s+)(?<nombre>\w+)/.source;
const propiedad = new RegExp(String.raw`\b(public|private|internal|protected)\s+(?:(?:required|virtual|override|new|sealed|readonly)\s+)*${campo}(?=\s*(?:\{|=>))`,'g');
const parametro = new RegExp(String.raw`^${campo}(?=\s*(?:=|$))`);

// Los tipos de entrada pueden recibir texto. El test de arquitectura distingue
// los tipos por nombre, incluso cuando comparten archivo con la respuesta.
function propiedades(codigo, modelo, dominio, marcar) {
  const entradas = [];
  if (modelo) {
    for (const m of codigo.matchAll(/\b(?:record(?:\s+(?:class|struct))?|class|struct)\s+\w+(?:Request|Query)\b/g))
      entradas.push([m.index,finDeclaracion(codigo,m.index)]);
  }
  function revisar(m, inicio, publica) {
    const {tipo,nombre} = m.groups;
    const texto = tipo === 'string' || tipo === 'String' || tipo === 'System.String';
    if (texto && publica && nombre.endsWith('Email') && !entradas.some(([a,b]) => a <= inicio && inicio <= b))
      marcar(inicio,m[0].length,'emails','Usá Email para la propiedad. Convertí la entrada con EmailInput.Parse o ParseOptional.');
    if (texto && !modelo && /Phone(?:Number)?$/.test(nombre))
      marcar(inicio,m[0].length,'telefonos','Usá PhoneNumber para la propiedad y resolvé la entrada con IPhoneNumberParser.');
    if (dominio && /(?:TaxId|Cuit|Cuil|Dni|CUIT|CUIL|DNI)$/.test(nombre))
      marcar(inicio,m[0].length,'identificacion-fiscal','Si es un documento, usá TaxId con país y tipo. Conservá los ceros iniciales del número.',true);
  }

  for (const m of codigo.matchAll(propiedad)) revisar(m,m.index,m[1] === 'public');

  // Solo el constructor posicional de un record genera propiedades públicas.
  for (const record of codigo.matchAll(/\brecord(?:\s+(?:class|struct))?\s+\w+\s*\(/g)) {
    let desde = record.index + record[0].length;
    for (const arg of argumentos(codigo,desde)?.args ?? []) {
      const inicio = codigo.indexOf(arg,desde);
      desde = inicio + arg.length;
      const declaracion = arg.replace(/^(?:\[[^\]]*\]\s*)+/, '');
      const m = parametro.exec(declaracion);
      if (m) revisar(m,desde - declaracion.length,true);
    }
  }
}

export function revisarContactos(archivo,codigo,buscar,marcar) {
  if (!/Email|Phone|TaxId|Cuit|Cuil|Dni/i.test(codigo)) return;
  const dominio = archivo.includes('.Domain/');
  const modelo = archivo.includes('.Application/Models/');
  if (dominio || modelo || archivo.includes('.Infrastructure/Identity/'))
    propiedades(codigo,modelo,dominio,marcar);

  buscar(/\bTaxId\s*\.\s*Restore\s*\(\s*(?:request|input|command|dto)\s*\./gi,
    'identificacion-fiscal','Reservá Restore para datos persistidos. Para una entrada nueva resolvé el tipo habilitado y usá TaxId.Create.',true);
  if (!archivo.includes('.Application/')) return;
  buscar(/\b\w*email\s*\??\.\s*(?:Trim\s*\(\s*\)\s*\??\.\s*)?ToLower(?:Invariant)?\s*\(|\.\s*EmailAddress\s*\(|\bRegex\s*\.\s*IsMatch\s*\(\s*(?:\w+\s*\.\s*)*\w*email\b/gi,
    'emails','Revisá la validación o normalización manual. Usá ValidEmail o EmailInput para conservar las reglas de Email.Create.',true);
  buscar(/\bPhoneNumberUtil\s*\.|\bPhoneNumber\s*\.\s*Create\s*\(\s*(?:request|input|command|dto)\s*\.|\bRegex\s*\.\s*IsMatch\s*\(\s*(?:\w+\s*\.\s*)*\w*phone(?:number)?\b/gi,
    'telefonos','Si es texto ingresado por una persona, usá IPhoneNumberParser con país y uso. PhoneNumber.Create solo comprueba el formato.',true);
}

import { finDeclaracion } from './operaciones.mjs';

const fecha = 'fechas-y-zonas';
const numero = 'numeros-y-moneda';

// El código ya tiene en blanco comentarios y literales. Una coma dentro de otra
// llamada o atributo no separa argumentos. Solo se consideran listas completas.
export function argumentos(codigo, inicio) {
  let nivel = 0, desde = inicio;
  const args = [];
  for (let i = inicio; i < codigo.length; i++) {
    const c = codigo[i];
    if (!nivel && (c === ';' || c === '}')) return;
    if (!nivel && (c === ',' || c === ')')) {
      args.push(codigo.slice(desde,i).trim());
      if (c === ')') return {args, fin:i+1};
      desde = i+1;
    } else if ('([{'.includes(c)) nivel++;
    else if (')]}'.includes(c)) nivel--;
  }
}

function logs(codigo, marcar) {
  for (const m of codigo.matchAll(/\b(?:\w*[Ll]ogger|_?log|LoggerExtensions)\s*\??\.\s*Log(?:Trace|Debug|Information|Warning|Error|Critical)?\s*\(/g)) {
    const llamada = argumentos(codigo,m.index+m[0].length);
    marcar(m.index,llamada ? llamada.fin-m.index : m[0].length,'logs',
      'Usá un método generado con [LoggerMessage]. Para una excepción usá ExceptionLog.Write.');
  }
  // En un método generado el nombre del argumento es una pista, no prueba que contenga un secreto.
  for (const m of codigo.matchAll(/\bLog\w+\s*\(\s*(?:\w*[Ll]ogger|_?log)\s*,/g)) {
    const llamada = argumentos(codigo,m.index+m[0].length);
    if (llamada?.args.some(arg => /^(?:\w+\s*:\s*)?(?:request|ex|exception|(?:\w+\.)*(?:password|token|accessToken|refreshToken|email|phone|phoneNumber|secret)|(?:ex|exception|error)\.(?:Message|Data|ToString\(\)))$/i.test(arg)))
      marcar(m.index,llamada.fin-m.index,'logs','Revisá los argumentos. Omití secretos y pedidos completos, usá PersonalDataMask para datos personales y ExceptionLog.Write para excepciones.',true);
  }
}

function fechas(buscar) {
  buscar(/\b(?:DateTime\s*\.\s*(?:Now|UtcNow|Today)|DateTimeOffset\s*\.\s*(?:Now|UtcNow))\b/g,
    fecha,'Usá el TimeProvider inyectado. Para un día civil aplicá la zona del contexto al instante UTC.');
  buscar(/\bTimeZoneInfo\s*\.\s*Local\b|\.\s*(?:ToLocalTime|GetLocalNow)\s*\(/g,
    fecha,'Verificá la zona del contexto con ITimeZoneService. La zona del servidor puede ser distinta.',true);
  buscar(/\bpublic\s+(?:System\.)?DateTime\s*\??\s+\w+(?<!Utc)\b(?=\s*(?:\{|=>))/g,
    fecha,'Si representa un instante, usá UTC y el sufijo Utc. Para una fecha civil usá DateOnly.',true);
}

function propiedades(codigo, marcar) {
  for (const clase of codigo.matchAll(/\bclass\s+\w+[^;{}]*:\s*(?:[\w.]+\.)?Entity\b/g)) {
    const cuerpo = codigo.slice(clase.index,finDeclaracion(codigo,clase.index));
    for (const p of cuerpo.matchAll(/\bpublic\s+(?:virtual\s+)?(?:System\.)?(double|float|Single|Double|decimal)\s*\??\s+(\w+)\s*(?:\{|=>)/g)) {
      if (p[1] !== 'decimal')
        marcar(clase.index+p.index,p[0].length,numero,'Usá decimal con precisión explícita en EF. Para un importe usá Money.');
      else if (/^(?:Amount|Price|UnitPrice|Balance)$/.test(p[2]) && !/\b(?:Currency|CurrencyCode|Money)\b/.test(cuerpo))
        marcar(clase.index+p.index,p[0].length,numero,'Si es un importe, conservá su moneda junto con el monto y operá con Money.',true);
    }
  }
}

function redondeos(archivo, codigo, marcar) {
  for (const m of codigo.matchAll(/\b(decimal|Decimal|Math)\s*\.\s*Round\s*\(/g)) {
    const llamada = argumentos(codigo,m.index+m[0].length);
    if (!llamada) continue;
    const {args,fin} = llamada;
    const monto = /\b(?:amount|price|cost|total|subtotal|balance)\b/i.test(args[0]);
    const escalaFija = /^(?:(?:digits|decimals)\s*:\s*)?\d+$/.test(args[1] ?? '');
    if (monto && escalaFija && args.length === 3) {
      marcar(m.index,fin-m.index,numero,'Si es dinero, usá Money.Round con los decimales del catálogo aunque ya indiques el modo de redondeo.',true);
      continue;
    }
    if (/\bMidpointRounding\s*\.\s*ToEven\b/.test(args.at(-1))) {
      if (!archivo.endsWith('.Domain/Forms/FormFormulaEvaluator.cs'))
        marcar(m.index,fin-m.index,numero,'Revisá el redondeo al par. Las fórmulas de Formularios lo usan de forma explícita. Money usa AwayFromZero.',true);
      continue;
    }
    // El segundo argumento también puede ser una variable de tipo MidpointRounding.
    const escala = args.length === 2 && /^(?:\w+\.)*(?:digits|decimals|minorUnits|precision|scale)$/i.test(args[1]);
    if (args.length !== 1 && !escala && !(args.length === 2 && /^(?:(?:digits|decimals)\s*:|\d+$)/.test(args[1]))) continue;
    const decimal = m[1] !== 'Math' || /^[-+]?\d[\d_]*(?:\.\d+)?[mM]$/.test(args[0]);
    if (decimal || monto)
      marcar(m.index,fin-m.index,numero,'Indicá MidpointRounding al redondear decimales. Para dinero usá Money.Round con los decimales del catálogo.',!decimal || escala);
  }
}

export function revisarFormato(archivo, valor, posicion, codigo, marcar) {
  if (/\.(?:Application\/Common\/Formatting\/(?:DisplayFormatter|VersionWireFormatter)|Api\/Json\/(?:UtcDateTime|DateOnly|TimeOnly)Converter)\.cs$/.test(archivo)) return;
  const llamada = /\.\s*ToString\s*\(\s*$/.exec(codigo.slice(0,posicion));
  if (!llamada) return;
  marcar(llamada.index,posicion+valor.length-llamada.index,/[dMyHh]/.test(valor) ? fecha : numero,
    'Si es texto para una persona, usá DisplayFormatter con su cultura y zona. Revisá los formatos técnicos en NoManualFormattingTests.',true);
}

export function revisarValores(archivo, codigo, buscar, marcar) {
  if (codigo.includes('Log')) logs(codigo,marcar);
  if (/DateTime|TimeZoneInfo|ToLocalTime|GetLocalNow/.test(codigo)) fechas(buscar);
  if (archivo.includes('.Domain/') && codigo.includes('Entity')) propiedades(codigo,marcar);
  if (codigo.includes('Round')) {
    redondeos(archivo,codigo,marcar);
    buscar(/\b(?:money|price|amount|balance)\s*\.\s*Round\s*\(\s*(?:minorUnits\s*:\s*)?\d+\s*\)/gi,
      numero,'Si es dinero, pasá a Round los decimales de la moneda del catálogo.',true);
  }
}

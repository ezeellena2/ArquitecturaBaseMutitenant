const permisos = 'Usá HasPermission, HasCompanyPermission o HasPlatformPermission según el alcance.';
const validar = 'Validá el pedido en Application con IRequestValidator antes de abrir la transacción.';
const respuesta = 'Devolvé el Result con ToActionResult, ToCreatedResult o ToAcceptedResult para conservar code y traceId.';

export function esControlador(archivo) {
  return /\.Api\//.test(archivo) && (archivo.includes('/Controllers/') || archivo.endsWith('Controller.cs'));
}

// El código ya tiene comentarios y contenido de literales en blanco. Las comillas permiten
// distinguir un mensaje escrito a mano de un recurso sin copiar su contenido al informe.
export function revisarHttp(archivo, codigo, buscar, marcar) {
  const api = /\.Api\//.test(archivo);
  const controlador = esControlador(archivo);
  const aplicacion = /\.Application\//.test(archivo);
  const servicio = aplicacion && archivo.includes('/Services/') && !archivo.includes('/Interfaces/');

  if (/Authorize|IsInRole|Has\w*Permission/.test(codigo)) {
    buscar(/\.\s*IsInRole\s*\(/g, 'permisos', permisos);
    for (const m of codigo.matchAll(/(?:\[|,)\s*(?:[\w.]+\.)?Authorize(?:Attribute)?\s*\(([^;\])]+)\)/g)) {
      if (m[0].startsWith(',') && codigo.lastIndexOf('[', m.index) <= codigo.lastIndexOf(']', m.index)) continue;
      if (/^\s*AuthenticationSchemes\s*=/.test(m[1]) && !/\b(?:Roles|Policy)\s*=/.test(m[1])) continue;
      if (m[1].trim()) marcar(m.index, m[0].length, 'permisos', permisos);
    }
    if (controlador) buscar(/\bHas(?:Company|Platform)?Permission(?:Attribute)?\s*\(\s*"/g,
      'permisos', 'Usá la constante del catálogo y comprobá que el permiso exista en ese alcance.', true);
  }

  if (controlador || (api && archivo.includes('/Contracts/'))) {
    buscar(/\b(?:IRequestValidator|IValidator\s*<|TryValidateModel\s*\(|ModelState\s*\.\s*IsValid|(?:\w*Validator|validator)\s*\.\s*Validate(?:Async)?\s*\()/g,
      'validacion', validar);
    buscar(/\[\s*(?:property\s*:\s*)?(?:Required|StringLength|MinLength|MaxLength|Range|RegularExpression|EmailAddress|Phone)(?:Attribute)?\s*[\](]/g,
      'validacion', validar);
  }
  if (aplicacion && codigo.includes('WithMessage')) {
    buscar(/\.\s*WithMessage\s*\(\s*(?:(?:\w+|\([^()]*\))\s*=>\s*)?"/g, 'validacion',
      'Usá un mensaje localizado de ValidationTexts en lugar del texto literal.');
    buscar(/\.\s*WithMessage\s*\(\s*(?:(?:\w+|\([^()]*\))\s*=>\s*)?\$+"/g, 'validacion',
      'Comprobá que la interpolación use un recurso traducido.', true);
  }
  if (servicio) {
    buscar(/\bnew\s+[\w.]*RequestValidator\s*\(/g, 'validacion', validar);
    if (!/\bIAssistantAction(?:Preparation)?Source\b/.test(codigo))
      buscar(/\bIValidator\s*</g, 'validacion', 'Revisá la inyección de IValidator con InjectedValidatorTests.', true);

    for (const m of codigo.matchAll(/\bthrow\s+new\s+(?:[\w.]+\.)?(\w*Exception)\b/g)) {
      if (m[1] === 'ConcurrencyConflictException' || /(?:\b_\s*=>|\bdefault\s*:)\s*$/.test(codigo.slice(0,m.index))) continue;
      marcar(m.index, m[0].length, 'result-y-errores',
        'Si es una regla de negocio, devolvé un Error del dominio. Revisá la excepción con BusinessExceptionTests.', true);
    }
  }

  if (controlador) {
    const protocolo = /\[\s*OwnProtocol(?:Attribute)?\s*\]/.test(codigo);
    const errorManual = /(?<![\w.])(?:this\s*\.\s*)?(BadRequest|Problem|ValidationProblem|UnprocessableEntity|Conflict|Unauthorized|NotFound)\s*\(([^;)]*)\)/g;
    for (const m of codigo.matchAll(errorManual)) {
      if (protocolo && m[1] === 'NotFound' && !m[2].trim()) continue;
      marcar(m.index, m[0].length, 'result-y-errores', respuesta);
    }
    buscar(/(?<![\w.])(?:this\s*\.\s*)?StatusCode\s*\(\s*(?:[45]\d\d\b|StatusCodes\.Status[45]\d\d\w*)\s*,/g,
      'result-y-errores', respuesta);
  }
}

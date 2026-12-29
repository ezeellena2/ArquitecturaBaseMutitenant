const permisos = 'Usá HasPermission, HasAnyPermission, HasCompanyPermission o HasPlatformPermission según el alcance.';
const validar = 'Validá el pedido en Application con IRequestValidator antes de abrir la transacción.';
const respuesta = 'Devolvé el Result con ToActionResult, ToCreatedResult o ToAcceptedResult para conservar code y traceId.';

export function esControlador(archivo) {
  return /\.Api\//.test(archivo) && (archivo.includes('/Controllers/') || archivo.endsWith('Controller.cs'));
}

// API y multitenancy comparten este diagnóstico. En Plataforma una organización sí
// puede ser el recurso administrado. El acceso activo nunca se elige por la URL.
function revisarRutas(codigo,texto,marcar) {
  const patron = /(?:\[|,)\s*(?:[\w.]+\.)?(?:Route|Http(?:Get|Post|Put|Patch|Delete|Head|Options))(?:Attribute)?\s*\(\s*(?:template\s*:\s*)?@?"[^"]*"(?=\s*[,)])/g;
  const plataforma = /\bAccess\s*\(\s*(?:Access\.)?Platform\b/.test(codigo);
  for (const m of codigo.matchAll(patron)) {
    const inicio = m.index + m[0].indexOf('"') + 1;
    const ruta = texto.slice(inicio,m.index+m[0].length-1).replace(/^~?\/+/,'').toLowerCase();
    if (/^api\/platform\/tenants(?:\/|$)/.test(ruta)) continue;
    if (/^(?:api\/)?(?:business|consumer)(?:\/|$)/.test(ruta) ||
        /(?:^|\/)tenants?(?:\/|$)/.test(ruta) ||
        (!plataforma && /\{tenant(?:id|_id)?(?:[:}?=])/.test(ruta)))
      marcar(m.index,m[0].length,'api-http','Declará el acceso con Access. El tenant activo sale del claim, no de la ruta.');
  }
}

// El código ya tiene comentarios y contenido de literales en blanco. Las comillas permiten
// distinguir un mensaje escrito a mano de un recurso sin copiar su contenido al informe.
export function revisarHttp(archivo, codigo, buscar, marcar, texto) {
  const api = /\.Api\//.test(archivo);
  const controlador = esControlador(archivo);
  const aplicacion = /\.Application\//.test(archivo);
  const servicio = aplicacion && archivo.includes('/Services/') && !archivo.includes('/Interfaces/');
  if (controlador) {
    revisarRutas(codigo,texto,marcar);
    buscar(/\b(?:detail|message)\s*[:=]\s*(?:\w+\s*\.\s*)*\w*error\s*\.\s*Description\b/gi,
      'result-y-errores','Si es un error de negocio, resolvé el texto por código con el mapper de ProblemDetails.',true);
  }
  if (archivo.endsWith('.Domain/Authorization/Permissions.cs')) {
    for (const m of codigo.matchAll(/\bconst\s+string\s+\w+\s*=\s*"/g)) {
      if (/^tenant\./i.test(texto.slice(m.index+m[0].length,m.index+m[0].length+7)))
        marcar(m.index,m[0].length,'permisos','Quitá el prefijo tenant. El alcance de organización lo declara el catálogo.');
    }
  }
  if (archivo.includes('.Domain/') && codigo.includes('Error'))
    buscar(/\b(?:new\s+Error|Error\s*\.\s*(?:Failure|Validation|UnprocessableEntity|Unauthorized|Forbidden|NotFound|Conflict|TooManyRequests|ServiceUnavailable))\s*\(\s*[^,;]+,\s*(?:[dD]escription\s*:\s*)?\$+@?"/g,
      'result-y-errores','El respaldo puede llegar al usuario. Evitá interpolar datos en Description y comprobá el recurso del código.',true);
  if (aplicacion && archivo.includes('/Validation/') && archivo.endsWith('Validator.cs')) {
    buscar(/\bI\w*(?:Repository|Reader|DbContext|UnitOfWork)\b|\b\w*DbContext\b/g,'validacion',
      'Si consultás persistencia, resolvé existencia y unicidad en el servicio dentro de la transacción.',true);
    buscar(/\bIPhoneNumberParser\b|\bRuleFor\s*\([^;()]*\.\s*\w*Phone(?:Number)?\s*\)\s*(?:\.\s*\w+\([^;()]*\)\s*)*\.\s*(?:Matches|Must|MustAsync|PhoneNumber)\s*\(/gi,
      'validacion','El servicio interpreta el teléfono con IPhoneNumberParser. El validador puede comprobar si es obligatorio.',true);
  }

  if (/Authorize|IsInRole|Has\w*Permission/.test(codigo)) {
    buscar(/\.\s*IsInRole\s*\(/g, 'permisos', permisos);
    for (const m of codigo.matchAll(/(?:\[|,)\s*(?:[\w.]+\.)?Authorize(?:Attribute)?\s*\(([^;\])]+)\)/g)) {
      if (m[0].startsWith(',') && codigo.lastIndexOf('[', m.index) <= codigo.lastIndexOf(']', m.index)) continue;
      if (/^\s*AuthenticationSchemes\s*=/.test(m[1]) && !/\b(?:Roles|Policy)\s*=/.test(m[1])) continue;
      if (m[1].trim()) marcar(m.index, m[0].length, 'permisos', permisos);
    }
    if (controlador) buscar(/\bHas(?:Any|Company|Platform)?Permission(?:Attribute)?\s*\(\s*"|\bHasAnyPermission(?:Attribute)?\s*\(\s*[\w.]+\s*,\s*"/g,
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

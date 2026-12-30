export function revisarPruebas(archivo,codigo,buscar,marcar) {
  buscar(/\busing\s+(?:static\s+|\w+\s*=\s*)?(?:global::)?(?:Moq|NSubstitute|FluentAssertions)\b/g,
    'tests','Usá dobles escritos a mano y las aserciones de xUnit.');
  for (const m of codigo.matchAll(/(?:\[|,)\s*(?:Xunit\.)?(?:Fact|Theory)(?:Attribute)?\s*\(([^;\]]*)\)/g)) {
    const skip = /\bSkip\s*=(?!=)/.exec(m[1]);
    if (!skip || /\bSkip(?:Unless|When)\s*=/.test(m[1])) continue;
    const pos = m.index+m[0].indexOf('(')+1+skip.index;
    const mensaje = 'Quitá Skip para que se ejecute la prueba. Si depende de una condición, declarala con SkipWhen o SkipUnless.';
    if (!marcar(pos,skip[0].length,'tests',mensaje))
      marcar(m.index,m[0].length,'tests',mensaje);
  }
  buscar(/\[\s*(?:Xunit\.)?(?:Fact|Theory)(?:Attribute)?\b[^\]]*\]\s*(?:\[[^\]]*\]\s*)*public\s+(?:static\s+)?async\s+void\b/g,
    'tests','Devolvé Task o ValueTask para que xUnit espere la prueba y registre sus fallos.');
  if (!/Tests(?:\.\w+)*\.cs$/.test(archivo)) return;
  // Un sufijo de prueba puede coincidir con un correo o un identificador del mismo JSON.
  buscar(/\bAssert\s*\.\s*DoesNotContain\s*\(\s*\w*(?:phone|taxDigits|taxId|cuit|telefono)\s*\[\s*\^\s*\d+\s*\.\.\s*\]\s*,\s*(?:(?:\w+\.)*(?:raw|body|json)\b|JsonSerializer\.Serialize\s*\()/gi,
    'tests','Revisá el sufijo por campo. Probá la coincidencia en un dato permitido y la fuga en otro campo del mismo JSON.',true);
  buscar(/\bThread\s*\.\s*Sleep\s*\(/g,'tests',
    'Esperá una señal del escenario con cancelación. Un tiempo fijo puede fallar con otra carga.',true);
  buscar(/\bDateTime(?:Offset)?\s*\.\s*(?:UtcNow|Now|Today)\b/g,'tests',
    'Si el resultado depende del instante, fijá el reloj con FakeTimeProvider.',true);
  buscar(/\bAssert\s*\.\s*Equal\s*\([^;]*\bConsumerCountAsync\s*\(/g,'tests',
    'El broker agrega o saca al consumidor un instante después. Esperá la cuenta por su condición y con un tope.',true);
  // Una fila liberada es transitoria. Revisar solo las aserciones sobre la marca, no las de archivos activos.
  if (archivo.includes('.Api.IntegrationTests/') &&
      /\bSet\s*<\s*(?:Platform)?StoredFile\s*>\s*\(\s*\)[^;]*\bSingleAsync\s*\(/.test(codigo) &&
      !/\bSignalQueue\s*\.\s*Install\s*\([^;]*\btypeof\s*\(\s*DeleteStoredFiles\s*\)/.test(codigo))
    buscar(/\bAssert\s*\.\s*(?:NotNull|Equal)\s*\([^;]*\.\s*ReleasedAtUtc\b[^;]*\)/g,'tests',
      'Si exigís la fila liberada, controlá DeleteStoredFiles con SignalQueue y comprobá la marca antes de entregar el mensaje.',true);
  // Limitá el aviso a llamadas esperadas directamente. Una expresión de Hangfire o
  // una llamada que prueba argumentos inválidos puede tener un token vacío deliberado.
  buscar(/\bawait\s+(?!Assert\b)[\w.]+\s*\([^;()]*\bCancellationToken\s*\.\s*None\b/g,'tests',
    'Revisá si podés propagar TestContext.Current.CancellationToken a la operación.',true);
}

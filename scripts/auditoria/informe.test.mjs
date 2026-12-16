import test from 'node:test';
import assert from 'node:assert/strict';
import { html, csv } from './informe.mjs';

test('el informe local escapa texto activo y neutraliza fórmulas en CSV', () => {
  const datos={hallazgos:[{id:'A01.1',motivo:'=2+2',propuesta:'</script><img onerror=x>'}]};
  assert.doesNotMatch(html(datos),/<img onerror=x>/);
  assert.match(csv(datos),/"'=2\+2"/);
});

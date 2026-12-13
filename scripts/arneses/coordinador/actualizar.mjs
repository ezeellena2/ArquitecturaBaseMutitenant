import { mkdir, rename, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { preparar } from './cola.mjs';
import { consultar } from './fuentes.mjs';

async function importar() {
  let texto = '';
  process.stdin.setEncoding('utf8');
  for await (const parte of process.stdin) texto += parte;
  let entrada;
  try { entrada = JSON.parse(texto.replace(/^\uFEFF/, '')); }
  catch { throw new Error('Entrada JSON inválida.'); }
  return preparar(entrada.issues, entrada.prs);
}

try {
  const args = process.argv.slice(2);
  if (args.length && (args.length !== 1 || args[0] !== '--stdin')) throw new Error('Opción inválida.');
  const datos = await (args.length ? importar() : consultar());
  const dir = join(import.meta.dirname, '../../../.local/arneses/coordinador');
  await mkdir(dir, {recursive:true});
  const temporal = join(dir, 'entrada-' + process.pid + '.tmp');
  await writeFile(temporal, JSON.stringify(datos), { flag:'wx', mode:0o600 });
  await rename(temporal, join(dir,'entrada.json'));
  console.log(datos.fecha, datos.tickets.length, 'tickets y', datos.prs.length, 'PR abiertos.');
} catch (error) {
  console.error(error.message);
  process.exitCode = 1;
}

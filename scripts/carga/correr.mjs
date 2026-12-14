#!/usr/bin/env node
// Prueba de carga manual (E18, KAN-728). Nunca en CI ni contra producción: levanta el entorno aislado del recorrido, siembra
// volumen, corre los escenarios de k6 de a uno y lo apaga siempre, también si algo falla. Uso y metas: README.md.
import { spawn, spawnSync } from 'node:child_process';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { api, levantarEntorno, raiz } from './lib/entorno.mjs';
import { codigoDeSalida, informe, seccion } from './lib/informe.mjs';
import { argumentosK6, leerArgumentos, ordenDeSiembra, tokensPorVencer, validarRespuesta } from './lib/orden.mjs';

const carpetaEscenarios = path.join(path.dirname(fileURLToPath(import.meta.url)), 'escenarios');

function k6(ejecutable, args) {
  return new Promise((resolve, reject) => {
    const proceso = spawn(ejecutable, args, { stdio: 'inherit', windowsHide: true });
    proceso.once('error', reject);
    proceso.once('exit', (codigo) => resolve(codigo ?? 1));
  });
}

// Ctrl+C también le llega a k6, que corta su escenario; el runner termina el paso en curso y apaga el entorno igual.
let cortado = false;
process.on('SIGINT', () => {
  if (!cortado) console.error('Cortando: se termina el paso en curso y se apaga el entorno aislado.');
  cortado = true;
});

async function principal() {
  const opciones = leerArgumentos(process.argv.slice(2));
  if (spawnSync(opciones.k6, ['version'], { stdio: 'ignore' }).status !== 0)
    throw new Error('No encontré k6. Instalalo (README.md) o pasá su ruta con --k6=<ruta>.');
  const entorno = await levantarEntorno({ build: opciones.build });
  const secciones = [];
  try {
    console.log('Sembrando organizaciones, operadores y volumen…');
    let datos = validarRespuesta(await entorno.orden('load', ordenDeSiembra(opciones.volumen), 30 * 60_000), opciones.volumen);
    const archivoDatos = path.join(entorno.carpeta, 'carga-datos.json');
    await writeFile(archivoDatos, JSON.stringify(datos), { mode: 0o600 });
    for (const escenario of opciones.escenarios) {
      if (cortado) break;
      if (tokensPorVencer(datos.issuedAtUtc, Date.now())) {
        datos = validarRespuesta(await entorno.orden('load', { kind: 'tokens' }, 10 * 60_000), opciones.volumen);
        await writeFile(archivoDatos, JSON.stringify(datos), { mode: 0o600 });
      }
      const resumen = path.join(entorno.carpeta, `resumen-${escenario}.json`);
      console.log(`Escenario ${escenario}…`);
      await entorno.orden('load', { kind: 'poolStart' });
      let codigo = 1;
      let muestreo = null;
      try {
        codigo = await k6(opciones.k6, argumentosK6({ escenario, carpetaEscenarios, api, datos: archivoDatos, resumen }));
      } finally {
        try { muestreo = await entorno.orden('load', { kind: 'poolStop' }); }
        catch { console.error('No se pudo leer el muestreo de los pools de conexiones.'); }
      }
      let data = null;
      try { data = JSON.parse(await readFile(resumen, 'utf8')); } catch { data = null; }
      secciones.push(seccion(escenario, data, muestreo, codigo));
    }
  } finally {
    await entorno.apagar();
  }
  const fecha = new Date().toISOString();
  const texto = informe({ fecha, volumen: opciones.volumen, secciones });
  const carpeta = path.join(raiz, '.local', 'carga');
  await mkdir(carpeta, { recursive: true });
  const archivo = path.join(carpeta, `informe-${fecha.replaceAll(':', '-')}.md`);
  await writeFile(archivo, texto);
  console.log(`\n${texto}\nInforme: ${archivo}`);
  if (cortado) console.error('La corrida se cortó: el informe no cubre todos los escenarios pedidos.');
  return codigoDeSalida({ pedidos: opciones.escenarios, secciones, cortado });
}

principal().then((codigo) => { process.exitCode = codigo; }, (error) => {
  console.error(error instanceof Error ? error.message : String(error));
  process.exitCode = 1;
});

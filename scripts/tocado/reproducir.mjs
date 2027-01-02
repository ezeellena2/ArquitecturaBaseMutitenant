// En una corrida roja, deja en el resumen de GitHub qué falló y el comando que lo repite en la PC.
import { appendFileSync, existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const INTEGRACION = 'Api.IntegrationTests';
const FALLAS_A_LA_VISTA = 15;
const entidades = { '&lt;': '<', '&gt;': '>', '&quot;': '"', '&apos;': "'", '&amp;': '&' };
const legible = (t) => t.replace(/&(?:lt|gt|quot|apos|amp);/g, (e) => entidades[e]).replace(/&#x?[0-9a-f]+;/gi, ' ');

/** Los casos que fallaron en un informe de xUnit. */
export function fallasDe(xml) {
  const fallas = [];
  for (const [, atributos, cuerpo] of xml.matchAll(/<test\s([^>]*\bresult="Fail"[^>]*)>([\s\S]*?)<\/test>/g)) {
    const valor = (nombre) => legible(new RegExp(`\\b${nombre}="([^"]*)"`).exec(atributos)?.[1] ?? '');
    const mensaje = /<message>(?:<!\[CDATA\[)?([\s\S]*?)(?:\]\]>)?<\/message>/.exec(cuerpo)?.[1] ?? '';
    fallas.push({ clase: valor('type'), metodo: valor('method'), mensaje: legible(mensaje).trim().split(/\r?\n/)[0].slice(0, 300) });
  }
  return fallas;
}

/** El comando que corre una clase en la PC: compila, pide su turno si hace falta y muestra solo lo que falla. */
export function comandoDeClase(clase) {
  const proyecto = /^ArquitecturaBaseMultitenant\.((?:\w+\.)?(?:UnitTests|IntegrationTests)|ArchitectureTests)\./.exec(clase)?.[1];
  if (!proyecto) return null;
  return `node scripts/arneses/verificar.mjs ${proyecto === INTEGRACION ? '--integracion' : `--proyecto ${proyecto}`} --clase ${clase}`;
}

const PASOS = {
  reglas: ['Una regla del cambio no se cumple', 'node scripts/arneses/reglas/cambio.mjs --desde origin/main'],
  generador: ['Falló el generador de datos de referencia', 'npm --prefix scripts/datos-de-referencia test'],
  arneses: ['Falló una prueba de los scripts', 'node --test "scripts/arneses/**/*.test.mjs" "scripts/tocado/*.test.mjs" "scripts/cobertura/*.test.mjs" "scripts/carga/*.test.mjs" "scripts/calificacion/*.test.mjs"'],
  restaurar: ['No se pudieron bajar las dependencias, o una tiene una falla conocida', 'dotnet restore ArquitecturaBaseMultitenant.slnx'],
  compilar: ['No compila', 'dotnet build ArquitecturaBaseMultitenant.slnx'],
  contrato: ['El contrato publicado quedó viejo: compilá y commiteá docs/contracts', 'dotnet build ArquitecturaBaseMultitenant.slnx'],
  dependencias: ['Una dependencia de npm tiene una falla conocida', 'npm --prefix scripts/datos-de-referencia audit --audit-level=high'],
};

export function explicar({ pasos, informes = [], archivos = '' }) {
  const rotos = Object.entries(pasos).filter(([, p]) => p.outcome === 'failure').map(([id]) => id);
  const lineas = ['### Qué falló y cómo repetirlo en la PC', ''];
  const agregar = (titulo, comando) => lineas.push(`**${titulo}**`, '', '```bash', comando, '```', '');
  for (const id of rotos) {
    if (PASOS[id]) agregar(...PASOS[id]);
    else if (id === 'formato') {
      const lista = archivos.split('\n').filter(Boolean);
      agregar('Hay archivos sin formatear', `dotnet format ArquitecturaBaseMultitenant.slnx${lista.length && lista.length <= 30 ? ` --include ${lista.join(' ')}` : ''}`);
    }
  }
  if (rotos.includes('rapidos') || rotos.includes('integracion')) {
    const fallas = informes.flatMap(fallasDe);
    if (!fallas.length) lineas.push('Las pruebas se cortaron sin decir cuál falló: mirá el paso «Mostrar los tests colgados» o el final del registro.', '');
    for (const f of fallas.slice(0, FALLAS_A_LA_VISTA)) lineas.push(`- \`${f.clase.split('.').at(-1)}.${f.metodo}\`: ${f.mensaje.replaceAll('`', "'")}`);
    if (fallas.length > FALLAS_A_LA_VISTA) lineas.push(`- y ${fallas.length - FALLAS_A_LA_VISTA} más`);
    const comandos = [...new Set(fallas.map((f) => comandoDeClase(f.clase)).filter(Boolean))];
    if (comandos.length) lineas.push('', '```bash', ...comandos.slice(0, FALLAS_A_LA_VISTA), '```', '');
  }
  if (!rotos.length) lineas.push('El trabajo se cortó antes de probar: mirá su registro.', '');
  return lineas.join('\n');
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const carpeta = join(process.cwd(), 'TestResults');
  const informes = existsSync(carpeta) ? readdirSync(carpeta).filter((n) => n.endsWith('.xml')).map((n) => readFileSync(join(carpeta, n), 'utf8')) : [];
  const texto = explicar({ pasos: JSON.parse(process.env.PASOS), informes, archivos: process.env.ARCHIVOS });
  appendFileSync(process.env.GITHUB_STEP_SUMMARY, `${texto}\n`);
  console.log(texto);
}

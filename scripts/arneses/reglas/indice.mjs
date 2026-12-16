import { execFileSync } from 'node:child_process';
import { mkdir, mkdtemp, rm } from 'node:fs/promises';
import { pathToFileURL } from 'node:url';
import { join } from 'node:path';

// Un commit parcial puede dejar hasta otro cuerpo del mismo método en el disco.
export async function conIndice(raiz, ejecutar) {
  const git = (...args) => execFileSync('git',args,{cwd:raiz,maxBuffer:16*1024*1024});
  const fuera = git('ls-files','--modified','--others','--exclude-standard','-z','--',
    'src','tests','*.props','*.targets','*.slnx','global.json','NuGet.config','docs/contracts');
  if (!fuera.length) return ejecutar(raiz);
  return conCopia(raiz,'pruebas-',ejecutar);
}

// El formateador recorre una carpeta mínima, incluso con un commit parcial.
export async function conFuentesPreparadas(raiz, ejecutar) {
  const rutas = (...args) => execFileSync('git',args,{cwd:raiz,encoding:'utf8',maxBuffer:16*1024*1024})
    .split('\0').filter(Boolean);
  const archivos = rutas('diff','--cached','--name-only','--diff-filter=ACMR','-z','--','*.cs');
  if (!archivos.length) return;
  const configs = rutas('ls-files','-z','--','.editorconfig','**/.editorconfig')
    .filter(c=>archivos.some(a=>a.startsWith(c.slice(0,-'.editorconfig'.length))));
  return conCopia(raiz,'formato-',ejecutar,[...archivos,...configs]);
}

async function conCopia(raiz, prefijo, ejecutar, archivos) {
  await mkdir(join(raiz,'.local'),{recursive:true});
  const copia = await mkdtemp(join(raiz,'.local',prefijo));
  try {
    const destino = '--prefix='+copia.replaceAll('\\','/')+'/';
    execFileSync('git',['checkout-index',destino,...(archivos ? ['-z','--stdin'] : ['--all'])],
      {cwd:raiz,input:archivos && archivos.join('\0')+'\0'});
    return await ejecutar(copia);
  } finally {
    await rm(copia,{recursive:true,force:true,maxRetries:3});
  }
}

if (process.argv[1] && pathToFileURL(process.argv[1]).href === import.meta.url) {
  await conFuentesPreparadas(process.cwd(),cwd => {
    try {
      execFileSync('dotnet',['format','whitespace','.','--folder','--verify-no-changes'],{cwd,stdio:'inherit'});
    } catch (e) {
      console.error('pre-commit: no se pudo verificar el formato de los .cs preparados.',e.message);
      console.error('Revisá el SDK y el formato indicado, prepará las correcciones y volvé a commitear.');
      process.exitCode = 1;
    }
  });
}

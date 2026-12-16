import { execFileSync } from 'node:child_process';
import { mkdir, mkdtemp, rm } from 'node:fs/promises';
import { join } from 'node:path';

// Un commit parcial puede dejar hasta otro cuerpo del mismo método en el disco.
export async function conIndice(raiz, ejecutar) {
  const git = (...args) => execFileSync('git',args,{cwd:raiz,maxBuffer:16*1024*1024});
  const fuera = git('ls-files','--modified','--others','--exclude-standard','-z','--',
    'src','tests','*.props','*.targets','*.slnx','global.json','NuGet.config','docs/contracts');
  if (!fuera.length) return ejecutar(raiz);
  await mkdir(join(raiz,'.local'),{recursive:true});
  const copia = await mkdtemp(join(raiz,'.local','pruebas-'));
  try {
    git('checkout-index','--all','--prefix='+copia.replaceAll('\\','/')+'/');
    return await ejecutar(copia);
  } finally {
    await rm(copia,{recursive:true,force:true,maxRetries:3});
  }
}

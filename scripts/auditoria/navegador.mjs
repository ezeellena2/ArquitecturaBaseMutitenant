// Ejecutar después de scripts/tamano.mjs en el front del corte. Sin servidor ni solicitudes externas.
import { createRequire } from 'node:module';
import { resolve } from 'node:path';
import { writeFileSync } from 'node:fs';
import axe from 'axe-core';

const front = resolve(import.meta.dirname,'../../../ArquitecturaBaseMutitenantFront');
const proyecto = createRequire(resolve(front,'package.json'));
const {chromium} = proyecto('playwright');
const {referenceDataFixture} = proyecto('./src/test/mocks/handlers.ts');
const dir = resolve(front,'.local/tamano');
const origen = 'https://localtest.me:5174';
const browser = await chromium.launch({channel:'chrome',headless:true});
const muestras = [];
try {
  for (const width of [1440,390]) for (const idioma of ['es-AR','en-US']) {
    const p = await browser.newPage({viewport:{width,height:900},locale:idioma,serviceWorkers:'block'});
    p.setDefaultTimeout(15000);
    await p.addInitScript(c=>localStorage.setItem('arquitecturabasemt.culture',c),idioma);
    await p.route('**/*',async route=>{
      const url = new URL(route.request().url());
      if(url.origin!==origen) return route.abort();
      const path = url.pathname;
      if(path==='/api/reference-data') return route.fulfill({json:referenceDataFixture(idioma)});
      if(path==='/api/directory') return route.fulfill({json:{items:[],page:1,pageSize:10,totalCount:0,totalPages:0,hasPrevious:false,hasNext:false}});
      if(route.request().isNavigationRequest()) return route.fulfill({path:resolve(dir,'index.html')});
      if(/^\/(assets|brands)\/[\w.-]+$/.test(path)||path==='/favicon.svg')
        return route.fulfill({path:resolve(dir,path.slice(1))});
      return route.fulfill({status:404});
    });
    const tiempos=[], memoria=[];
    for (let i=0;i<5;i++) {
      await p.goto(origen+'/');
      await p.locator('a[href="/registro"]:visible').first().waitFor();
      await p.waitForFunction(lang=>document.documentElement.lang.startsWith(lang),idioma.slice(0,2));
      await p.evaluate(()=>document.fonts.ready);
      const [heap,ms] = await p.evaluate(()=>[performance.memory?.usedJSHeapSize,performance.now()]);
      tiempos.push(Math.round(ms));
      memoria.push(heap);
    }
    await p.keyboard.press('Tab');
    const foco = await p.evaluate(()=>document.activeElement!==document.body && document.activeElement.matches(':focus-visible'));
    const desborde = await p.evaluate(()=>document.documentElement.scrollWidth>innerWidth);
    await p.addScriptTag({content:axe.source});
    const problemas = await p.evaluate(async()=>{
      const {violations,incomplete,passes}=await window.axe.run();
      return {violaciones:violations.map(v=>({id:v.id,impacto:v.impact,nodos:v.nodes.length})),
        revisar:incomplete.length,aprobadas:passes.length};
    });
    muestras.push({width,idioma,tiempos,memoria,foco,desborde,...problemas});
    await p.close();
  }
  const archivo = process.argv[2];
  if (!archivo) throw new Error('Indicá la ruta de salida para las muestras.');
  writeFileSync(archivo,JSON.stringify({chrome:browser.version(),axe:axe.version,muestras},null,2),{flag:'wx'});
} finally {
  await browser.close();
}

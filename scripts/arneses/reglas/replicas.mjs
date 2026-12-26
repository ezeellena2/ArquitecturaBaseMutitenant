const fondo = 'trabajos-de-fondo';
const rabbit = 'rabbitmq';
const usarCola = 'Encolá el hecho con IMessageQueue en la unidad de trabajo y verificá la ruta RabbitMQ. Reservá IScheduledJob para calendario o rescates existentes.';

// El analizador ya identificó el literal. Solo se usa su posición y nunca se muestra el contenido.
export function revisarLiteral(archivo, valor, posicion, codigo, marcar) {
  if (/^@?"[tsup]:/.test(valor) &&
      !/\.Infrastructure\/(?:Caching\/CacheKeys|Persistence\/Extensions\/AdvisoryLockKeys)\.cs$/.test(archivo)) {
    marcar(posicion,valor.length,'cache','Revisá el alcance de la clave. Armala con CacheKeys o, para un lock, con AdvisoryLockKeys.',true);
  }
  if (/^"\s*\*(?:\/[1-4])?(?:\s+\S+){4}\s*"$/.test(valor) && codigo.includes('IScheduledJob')) {
    const cron = /\bCron\s*=>\s*$/.exec(codigo.slice(0,posicion));
    if (cron) marcar(cron.index, posicion + valor.length - cron.index, fondo,
      'Dejá al menos cinco minutos entre ejecuciones. Para reaccionar antes, encolá una señal.');
  }
}

function cache(archivo, buscar) {
  buscar(/\b(?:IMemoryCache|MemoryCache|MemoryDistributedCache)\b|\bAdd(?:Distributed)?MemoryCache\s*\(/g,
    'cache','Usá SharedCache desde una entrada del inventario. Las otras copias no invalidan una caché local.');
  if (!/\.Infrastructure\/Caching\//.test(archivo))
    buscar(/\b(?:HybridCache|IDistributedCache|IConnectionMultiplexer)\b|\bStackExchange\s*\.\s*Redis\b|\bAdd(?:HybridCache|StackExchangeRedisCache)\s*\(/g,
      'cache','Accedé a la caché por SharedCache. Los adaptadores de Redis van en Infrastructure/Caching.');
  if (!archivo.endsWith('.Infrastructure/Caching/CacheTagInvalidator.cs'))
    buscar(/\.\s*RemoveByTagAsync\s*\(/g, 'cache',
      'Revisá la invalidación manual. Para datos comunes usá CacheTagInvalidator al confirmar y para datos sensibles conservá las generaciones.',true);
}

function cuotas(buscar) {
  buscar(/\b(?:Use|Add)RateLimiter\s*\(|(?:\[|,)\s*(?:[\w.]+\.)?EnableRateLimiting(?:Attribute)?\b/g,
    'cuotas','Usá RateLimitMiddleware y el perfil compartido de la ruta en lugar de limitar pedidos por copia.');
  buscar(/\bnew\s+(?:System\.Threading\.RateLimiting\.)?(?:FixedWindow|SlidingWindow|TokenBucket)RateLimiter\s*\(/g,
    'cuotas','Si cuenta pedidos, usá la cuota compartida entre copias. Distinguí los límites locales de recursos.',true);
  buscar(/\bRateLimit(?:Attribute)?\s*\(\s*RateLimitProfile\s*\.\s*(?:Ip|PublicIp|Identity|Tenant)\b/g,
    'cuotas','Revisá si estás repitiendo un perfil general que ya cuenta el middleware en /api.',true);
}

function trabajos(archivo, buscar) {
  buscar(/\.\s*AddScheduledJob\s*<[^;{}()]+>\s*\(/g,fondo,
    'Confirmá que es mantenimiento por calendario o un rescate existente. Para pendientes nuevos usá una señal transaccional y verificá la ruta RabbitMQ.',true);
  buscar(/\bQueuedMessageFairness\s*\.\s*(?:PerOrganizationTurn|Bounded|PerItemUntilTurn)\s*\(/g,fondo,
    'Revisá transporte, reparto y reentrega. Para ráfagas por organización usá PerOrganizationTurn y probá el relevo en el mismo carril. Justificá los casos acotados.',true);
  buscar(/\bQueuedMessageDefinition\s*\.\s*For\s*</g,rabbit,
    'Dá de alta el mensaje en todos sus lugares en este cambio: la ruta de la base, recuperar-colas.sql y la tabla de trabajos de fondo.',true);
  buscar(/\bAddQueuedMessageCopySwitch\s*</g,rabbit,
    'Un mensaje de work con interruptor usa una cola propia que fuera de Development no crea nadie. Sumala a la guía de despliegue, o sacá el interruptor si el mensaje solo reparte.',true);
  buscar(/\bPeriodicTimer\b|\bSystem\s*\.\s*Threading\s*\.\s*Timer\b/g,fondo,usarCola);
  buscar(/\bnew\s+Timer\s*\(/g,fondo,'Si es System.Threading.Timer, reemplazalo por una señal o un trabajo recurrente.',true);
  if (/\.(?:Infrastructure|Api)\//.test(archivo)) {
    buscar(/:\s*(?:Microsoft\.Extensions\.Hosting\.)?BackgroundService\b/g,fondo,usarCola);
    buscar(/[:,]\s*(?:Microsoft\.Extensions\.Hosting\.)?IHostedService\b/g,fondo,
      'Comprobá la lista cerrada de servicios de arranque en BackgroundExecutionArchitectureTests.',true);
  }
  buscar(/\b(?:(?:BackgroundJob|RecurringJob|GlobalJobFilters)\s*\.|JobStorage\s*\.\s*Current\b)/g,
    fondo,'Evitá las API estáticas de Hangfire. '+usarCola);
  buscar(/\bDisableConcurrentExecution(?:Attribute)?\b|\bPrepareSchemaIfNecessary\s*=\s*true\b/g,
    fondo,'Usá el registro común de Hangfire con esquema instalado y exclusión por trabajo en el dispatcher.');
  buscar(/\b(?:SaveChangesAndFlushMessagesAsync|AutoApplyTransactions)\s*\(|\bAddDbContextWithWolverineIntegration\s*[(<]|(?:\[|,)\s*(?:Wolverine\.Attributes\.)?Transactional(?:Attribute)?\b/g,
    fondo,'La unidad de trabajo confirma los datos y los mensajes juntos. Encolá dentro de ExecuteInTransactionAsync.');
}

export function revisarReplicas(archivo, codigo, buscar) {
  if (/Cache|Redis|Multiplexer|RemoveByTagAsync/.test(codigo)) cache(archivo,buscar);
  if (/RateLimit/.test(codigo)) cuotas(buscar);
  if (/AddScheduledJob|QueuedMessageFairness|QueuedMessageDefinition|CopySwitch|Timer|HostedService|Background|RecurringJob|GlobalJobFilters|JobStorage|DisableConcurrentExecution|PrepareSchema|FlushMessages|Transaction|Wolverine/.test(codigo))
    trabajos(archivo,buscar);
}

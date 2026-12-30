// Qué pruebas de integración le corresponden a cada archivo, por la carpeta donde está.
//
// Tres respuestas posibles:
//   - un área: las clases de esa carpeta de Api.IntegrationTests («Legal», «Modules.Forms»). Es lo normal.
//   - lo común: lo usan todas las áreas (guardado, tenant, permisos, puertos entre módulos, arranque). Correr las 670
//     clases por cada cambio ahí es lo que hacía lento a cada PR, así que al subir corre COMUN: la persistencia, el
//     aislamiento, la seguridad y los contratos enteros, y uno o dos recorridos reales de cada área y de cada módulo.
//   - todo: solo lo que puede romper cualquier cosa sin que se note en el código (paquetes, SDK, proyectos, la base de
//     las pruebas). La pasada de la noche corre todo igual, así que lo que se escape acá se ve al día siguiente.
//
// Una carpeta sin destino corre todo y hace fallar destinos.test.mjs: hay que decidir acá a dónde va.

export const PRUEBAS = 'tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/';
export const MODULOS = ['Assistant', 'Forms', 'Helpdesk', 'Integrations', 'WhatsApp'];

/**
 * Corren con cualquier cambio de producto: aislamiento, permisos, rutas, arranque, modelo y el catálogo de mensajes y horarios,
 * que un módulo cambia sin que esas pruebas lo nombren. Suman menos de dos minutos.
 */
export const SIEMPRE = [
  'Contracts.ExplicitRouteInventoryTests', 'Contracts.OpenApiContractTests', 'Hosting.ServiceProviderValidationTests',
  'Hosting.BackgroundCatalogTests', 'Hosting.DispatchMessageReaderTests', 'Hosting.QueuedMessageRetryJitterTests',
  'Persistence.MessagingSchemaDriftTests',
  'Organization.PermissionAuthorizationTests', 'Persistence.ModelFiltersTests', 'Persistence.ModelSnapshotTests',
  'Persistence.TenantStampTests', 'Persistence.UnitOfWorkTests', 'Tenancy.AccessTests', 'Tenancy.CrossTenantIsolationTests',
  'Tenancy.PersonalIsolationTests', 'Tenancy.PublicAndSharedRowsTests', 'Tenancy.RlsBarrierTests',
  'Tenancy.RlsPolicyInventoryTests', 'Tenancy.RouteIsolationMatrixTests', 'Tenancy.RuntimeRoleTests',
  'Tenancy.StoredFileIsolationTests',
];

/** Lo representativo de un cambio común. Un nombre sin clase es la carpeta entera, sin sus pruebas de migraciones. */
export const COMUN = [
  'Tenancy', 'Persistence', 'Security', 'Contracts', 'Api', 'ErrorHandling', 'Json', 'Localization', 'Time',
  'Hosting.HealthCheckTests', 'Hosting.ScheduledJobClusterTests', 'Hosting.CacheOptionsValidatorTests',
  'Auth.ConnectTests', 'Auth.IngressJourneyTests', 'Auth.MeTests', 'Features.FeatureGateTests',
  'Files.StoredFileLifecycleTests', 'Identity.LoginMethodsTests', 'Legal.LegalAcceptanceTests',
  'Messaging.OutboxDispatcherTests', 'Messaging.OutboxRescueTests', 'Messaging.QueuedMessageRunnerTests',
  'Notifications.LiveNoticesMultiCopyTests', 'Organization.OrganizationUsersTests', 'Organization.RolesTests',
  'Platform.PlatformTenantAdministrationTests', 'PublicSite.PublicSiteTests',
  'Modules.Assistant.AssistantConversationIsolationTests', 'Modules.Assistant.AssistantToolsExecutionTests',
  'Modules.Forms.FormDefinitionIsolationTests', 'Modules.Forms.FormLifecycleTests',
  'Modules.Integrations.IntegrationListQueryCountTests',
  'Modules.WhatsApp.WhatsAppInboundTests', 'Modules.WhatsApp.WhatsAppOutboxTests',
];

/** Una migración nueva: todas las que comparan esquemas, permisos sembrados o el modelo contra el snapshot. */
export const MIGRACION = /Migration\w*Tests$|UpgradeTests$|^Persistence\.(?:Bootstrap|MessagingSchemaDrift|ModelSnapshot|SearchIndex|SortIndex|DbContextModel|RuntimeRoleTableGrants)Tests$|^Tenancy\.RlsPolicyInventoryTests$/;

// El nombre de la carpeta dice el tema en las cuatro capas: Domain/Legal, Application/Services/Legal, Api/Contracts/Legal.
// Sus subcarpetas heredan el tema.
const TEMAS = {
  Account: ['Identity', 'Auth'], Auth: ['Auth', 'Identity'], Authentication: ['Auth', 'Identity', 'Security'],
  Identity: ['Identity', 'Auth'], Personal: ['Identity'], Phones: ['Identity'], Profile: ['Identity'],
  Users: ['Identity', 'Auth', 'Organization'],
  Auditing: ['Organization', 'Platform'], Branding: ['Organization', 'Auth'], Companies: ['Organization'], Home: ['Organization'], Invitations: ['Organization'],
  Organization: ['Organization'], OrganizationSettings: ['Organization'], OrganizationUsers: ['Organization'],
  Roles: ['Organization'], Settings: ['Organization', 'Platform'],
  OpenRouter: ['Organization', 'Platform'],
  Platform: ['Platform'], Features: ['Features'], Legal: ['Legal'], Retention: ['Legal'],
  Files: ['Files'], Uploads: ['Files', 'Api'], Dns: ['PublicSite', 'Platform'], PublicSite: ['PublicSite'],
  Messaging: ['Messaging'], Queues: ['Messaging'], Notifications: ['Notifications'],
  Background: ['Hosting'], Hosting: ['Hosting', 'Security'], Scheduling: ['Hosting'],
  ErrorHandling: ['ErrorHandling'], Idempotency: ['Api'], Json: ['Json'], Localization: ['Localization'],
  OpenApi: ['Contracts'], ReferenceData: ['ReferenceData'], Resources: ['Localization'], Security: ['Security'], Time: ['Time'],
  Pdf: ['Modules.Forms'], Speech: ['Modules.Assistant'], Spreadsheets: ['Spreadsheets', 'Modules.Forms'],
};

// Lo que usan todas las áreas o une a los módulos entre sí.
const COMUNES = new Set([
  'AccessIndex', 'AssistantActions', 'Authorization', 'Caching', 'Capabilities', 'Common', 'Conventions', 'Conversations',
  'ConversationTopics', 'Engagement', 'Execution', 'Extensions', 'Help', 'Http', 'Interceptors', 'Mcp', 'Properties',
  'Quotas', 'RateLimiting', 'Reports', 'Request', 'RequestContext', 'Results', 'Rls', 'Seed', 'StructuredData', 'Tenancy',
  'ValueObjects',
]);

// Carpetas que solo agrupan: lo que está suelto ahí es común, pero una subcarpeta nueva tiene que declarar su destino.
const CONTENEDORES = new Set(['Configuration', 'Configurations', 'Contracts', 'Controllers', 'Integrations', 'Interfaces',
  'Models', 'Modules', 'Persistence', 'Services', 'Validation']);

// Carpetas planas, con archivos de todas las áreas: el tema sale del nombre del archivo.
const PLANAS = /\/(?:Repositories|Readers|BackgroundJobs|Interfaces\/Persistence|Interfaces\/Services|Persistence\/Configurations\/\w+)$/;
const NOMBRES = [
  [/WhatsApp/, ['Modules.WhatsApp']], [/Assistant/, ['Modules.Assistant']], [/^I?(?:Integration)/, ['Modules.Integrations', 'Organization']],
  [/Outbox|Message|Queue|Email/, ['Messaging']],
  [/Legal|AccountDeletion|ConsumerDataRetention/, ['Legal']],
  [/StoredFile/, ['Files']],
  [/PublicPage|PublicSite|^I?Directory/, ['PublicSite']],
  [/Feature/, ['Features']],
  [/Notification|Notice/, ['Notifications', 'Identity']],
  [/Platform|TenantProvisioning|TenantSlug|TenantDomain|PendingTenantOwner|TenantAdministration|TenantCounters|^I?Tenant(?:Configuration|Reader|Repository)$/, ['Platform']],
  [/Login|Account|Session|Google|Connect|Identity|Factor|Signup|^I?User|ApplicationUser|Profile|PersonalSpace/, ['Auth', 'Identity']],
  [/Compan|Member|Role|Invitation|Organization|Permission|TenantSettings|TenantAdminLock|TenantAdminReader|LastTenantAdmin|Home/, ['Organization']],
  [/ReferenceData/, ['ReferenceData']],
  [/Idempotency/, ['Api']],
  [/Audit|SecurityEvent/, ['Organization', 'Platform']],
  [/SafetyNet|Cleanup|Wakeup|StartupRecovery|KeyRing/, ['Hosting']],
];

const NADA = { areas: [], motivo: 'no cambia el producto' };
const comun = { areas: [], comun: true, motivo: 'lo usan todas las áreas' };
const todo = (motivo) => ({ areas: [], todo: true, motivo });
const tema = (areas, motivo) => ({ areas, motivo });

/** Los archivos de la raíz que cambian cómo se compila o qué bibliotecas entran en todo el producto. */
const DE_TODA_LA_SOLUCION = /^(?:global\.json|nuget\.config|Directory\.[\w.]+|[^/]+\.slnx|tests\/Directory\.Build\.props|(?:src\/[^/]+|tests\/[^/]+\.IntegrationTests)\/[^/]+\.csproj)$/i;

/**
 * El destino de un archivo: `areas` (carpetas de pruebas), `comun`, `todo`, `migracion` o nada.
 * `conocido: false` avisa que la carpeta no tiene destino.
 */
export function destinoDe(ruta) {
  if (/\.(?:md|mdx)$/i.test(ruta)) return NADA;
  if (DE_TODA_LA_SOLUCION.test(ruta)) return todo('cambia bibliotecas o la compilación de toda la solución');
  if (ruta.startsWith(PRUEBAS)) return ruta.slice(PRUEBAS.length).includes('/') ? { areas: [], prueba: true, motivo: 'es de las pruebas' } : todo('configura todas las pruebas');
  if (ruta.startsWith('tests/')) return NADA; // Las unitarias y las de arquitectura corren siempre.
  if (ruta.startsWith('docs/contracts/')) return tema(['Contracts'], 'contrato publicado');
  if (/^(?:tools|scripts\/despliegue|scripts\/datos-de-referencia)\//.test(ruta)) return { ...NADA, porNombre: true };
  if (/^(?:\.github\/workflows\/ci\.yml$|scripts\/tocado(?:\/|\.mjs$))/.test(ruta) && !ruta.endsWith('.test.mjs')) {
    return { ...comun, motivo: 'cambia cómo se eligen las pruebas' };
  }
  if (!ruta.startsWith('src/')) return NADA;
  return destinoDeProducto(ruta);
}

/** El módulo de un archivo de src, o undefined si es del núcleo. */
export function moduloDe(ruta) {
  const [, proyecto = '', carpeta, modulo] = ruta.split('/');
  return carpeta === 'Modules' ? modulo : proyecto.endsWith('.Domain') && MODULOS.includes(carpeta) ? carpeta : undefined;
}

function destinoDeProducto(ruta) {
  const [, proyecto, ...resto] = ruta.split('/');
  const capa = proyecto.split('.').at(-1);
  const archivo = resto.pop() ?? '';
  if (['AppHost', 'ServiceDefaults'].includes(capa)) return comun;
  if (!['Api', 'Application', 'Domain', 'Infrastructure'].includes(capa)) return desconocida(ruta);
  if (!resto.length) return comun; // Program, DependencyInjection y appsettings.
  if (resto.join('/').startsWith('Persistence/Migrations')) return { areas: [], migracion: true, motivo: 'es una migración' };

  const modulo = moduloDe(ruta);
  if (modulo) return MODULOS.includes(modulo) ? tema([`Modules.${modulo}`], `módulo ${modulo}`) : desconocida(ruta);

  if (PLANAS.test(`/${resto.join('/')}`)) {
    const nombre = archivo.split('.')[0];
    const areas = [...new Set(NOMBRES.filter(([patron]) => patron.test(nombre)).flatMap(([, destino]) => destino))];
    return areas.length ? tema(areas, `por su nombre, ${nombre}`) : comun;
  }
  for (let i = resto.length - 1; i >= 0; i--) {
    const carpeta = resto[i];
    if (Object.hasOwn(TEMAS, carpeta)) return tema(TEMAS[carpeta], `carpeta ${carpeta}`);
    if (COMUNES.has(carpeta)) return comun;
    if (CONTENEDORES.has(carpeta)) return i === resto.length - 1 ? comun : desconocida(ruta);
  }
  return desconocida(ruta);
}

function desconocida(ruta) {
  return { ...todo(`${ruta.slice(0, ruta.lastIndexOf('/'))} no tiene destino en scripts/tocado/destinos.mjs`), conocido: false };
}

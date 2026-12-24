// Estado documental explícito. Solo una verificación aceptada satisface una dependencia.
// Las claves de Jira vinculan alcance, nunca cierran etapas ni sustituyen los enlaces Blocks.
const filas = [];
const verificada = 'verificada';
const pendiente = 'pendiente';
const curso = 'en curso';
const codigo = 'código listo';
const externa = 'externa';
const pasos = (grupo) => (id, nombre, anteriores = '', estado = pendiente, tickets = [], plan, spec) =>
  filas.push({ grupo, id, nombre, requiere: anteriores.split(' ').filter(Boolean), estado,
    tickets: tickets.map(n => 'KAN-' + n), plan, spec });

const base = pasos('Base');
const iniciales = ['Esqueleto','Núcleo transversal','Persistencia y aislamiento','Identidad y cuenta',
  'Roles','Plataforma','Organización','Público y Personal','WhatsApp de Plataforma'];
iniciales.forEach((nombre,i) => base('E'+i,nombre,i ? 'E'+(i-1) : '',verificada));
base('E8b','Asistente','E8',verificada);
base('E11','WhatsApp de atención','E8b',verificada);
base('BASE12','Base de Formularios, ambas partes','E11',verificada);
base('MCP','Servidor MCP e integraciones','',verificada,[341]);
base('VIGENCIA','Vigencias de la cola de salida','',verificada,[475]);

const local = pasos('Cierre local');
local('AUD','Línea base local de auditoría con pendientes declarados','',verificada,[],undefined,'auditoria-tecnica');
local('REV-AUD','Auditoría · conciliar hallazgos y confirmar cierre local','AUD',verificada);
local('ARNESES','Arneses · confirmar cobertura y cierre de los controles transversales','',verificada);
local('ASIGNAR','Revisar la cola antes de habilitar nuevos tickets','REV-AUD RABBIT ARNESES');
local('ACCIONES','Acciones del asistente','BASE12',codigo);
local('COSTURAS','Costuras de módulos','BASE12',codigo);
local('EXTERNA','Verificación de la revisión externa','BASE12',codigo);
local('MENSAJERIA','Verificar la base de mensajería y agenda','',codigo);
local('TRABAJOS','Verificar la migración de 23 trabajos','MENSAJERIA',codigo,[398]);
local('PRE18','Costuras previas a E18, partes 1 a 3','E17',verificada);
const formularios = ['Catálogos','Campos de catálogo','Formularios','Respuestas y Excel','Datos y filtros',
  'Ciclo de vida y copia','Fotos y documentos','Condiciones, cálculos y líneas','Carga web',
  'Reglas, aprobación y PDF','Biblioteca','Asistente con casos','Varios asistentes','Documentos por WhatsApp'];
// E12 lleva pendientes diferidos a la integral por decisión 313, sin invalidar E13–E25.
local('E12',formularios[0],'BASE12',codigo);
formularios.slice(1).forEach((nombre,i)=>local('E'+(13+i),nombre,
  i===0 ? 'BASE12' : i===5 ? 'PRE18' : 'E'+(12+i),verificada));
local('PASADA','Iniciar revisión de arquitectura y prueba integral E12–E25',
  'E25 RABBIT REV-AUD',pendiente,[274]);
local('INTEGRAL','Completar el bloque y sus verificaciones diferidas · decisión 313',
  'PASADA E12 ACCIONES COSTURAS EXTERNA TRABAJOS');

const mq = pasos('RabbitMQ');
mq('M1','Transporte y contratos locales','',verificada);
mq('M2','Convivencia local','M1',verificada);
mq('M3','Difusiones y recuperación local con dobles','M2',verificada);
mq('M3-IA','Conciliar con el proveedor una interrupción anterior al commit','M3',externa);
mq('M4.7-A','Medición completa del asistente','M2',verificada);
mq('M4.7-B','Reservas bloqueadas y conciliación local','M2',verificada);
mq('M4.7-C','Acceso y entrega del asistente','M4.7-A',verificada);
mq('M4.7-D','Consumo por destinatario y recuperación individual','M2',verificada);
mq('M4','Entrega por familia con proveedores simulados','M3 M4.7-B M4.7-C M4.7-D',verificada);
mq('J1','Sustituir rescates de turnos y medios por eventos y revisar los restantes','M4',verificada,[],'10-mensajeria');
mq('J2','Separar recuperación del transporte y mantenimiento local','J1',verificada);
mq('J3','Comprobar la agenda y el reposo','J2',verificada);
// ADR 0083, enmienda R3. El retiro del transporte local precede al despliegue.
mq('R1','Corte local de las diez escuchas anteriores','M3',verificada);
mq('R2','Arranque local sin el entorno de Wolverine','R1',verificada);
mq('R3','Retiro de Wolverine y comprobación de las diez colas en CI','R2',verificada);
mq('RABBIT','Confirmar cierre local de mensajería y pendientes de destino','J3 R3',verificada);
mq('RETIRO-BD','Retirar tablas históricas en otra versión tras validar todas las bases','I2 R3');

const t = pasos('Traspaso 22');
t('T22','Alcance y diseño aprobados','',verificada,[],undefined,'ampliaciones-traspaso-22');
t('324','Visor de fotografías','T22 RABBIT',verificada,[664]);
t('320','Catálogos y borrado sin referencias','T22 RABBIT',pendiente,[],undefined,'ampliaciones-traspaso-22-parte-catalogos');
t('ENVIO','Identificar el envío tras un corte','RABBIT',verificada,[667]);
t('OPENAI','318 · capacidades y chat OpenAI','324 320');
t('318','Chat Gemini','OPENAI');
t('321','Plantillas fuera de ventana','ENVIO 324 320');
t('317','Conversación con texto y confirmación','321');
t('ADJUNTOS','Conversación con audio, foto y documentos','317');
t('HERRAMIENTAS','Contrato compartido de herramientas','MCP');
t('MCP-CLIENTE','Conexiones MCP salientes','HERRAMIENTAS',pendiente,[476]);
t('PERFIL','Medición de Excel y bandeja con carga','RABBIT',pendiente,[839,859]);
t('REV-IA','Revisión de consultas y escrituras de IA','M4.7-C',pendiente,[835,838]);
t('SQL-K0','Cinco comprobaciones y alcance por empresa','MCP T22',pendiente,[477,784],'2026-12-07-bases-externas-por-tunel');
t('SQL-K1','ADR y contrato de bases externas','SQL-K0');
t('322','Bases externas por empresa','SQL-K1 H01 H07');
t('SYNC','Sincronización de catálogos','INTEGRAL',pendiente,[803]);
t('SQL-CAT','Catálogos desde una consulta aprobada','322 SYNC',pendiente,[804]);
t('META','Alta de proveedor y demostraciones','',externa,[858]);

const op = pasos('E10 · operación');
op('H01','Límites de datos y transacciones','INTEGRAL',pendiente,[],'10-almacenamiento-hibrido');
op('K1','Contrato de despliegue','H01',pendiente,[],'10-contrato');
op('E10-PLAN','Despliegue y operación','INTEGRAL',pendiente,[],'10-despliegue');
op('INFRA','Infraestructura y copias · B11, B7, B4 y F3','K1',pendiente,[],'10-arranque-y-copias');
op('COSTOS','Antes de desplegar y promover, revisar KAN-842 y KAN-27 por imagen','PERFIL REV-IA');
op('AZURE','Primer despliegue autorizado','INFRA COSTOS',externa);
op('ARCHIVOS','Archivos privados y datos propios','INFRA');
op('CONTINUIDAD','Convivencia de versiones','ARCHIVOS');
op('BORDE','Borde, monitoreo y bots','CONTINUIDAD',pendiente,[],'10-borde-y-bots');
op('H02','Catálogo y asignación','H01');
op('H03','Provisión y migración','H01 H02');
op('H04','Resolución de destino','H02 H03');
op('H05','Persistencia por destino','H04');
op('H06','Protección entre copias','H05');
op('H07','Trabajo durable por origen','H05 H06');
op('H08','Herramienta de traslado y recuperación','H03 H06 H07');
op('H09','Compatibilidad integral','H05 H06 H07 H08');
op('H10','Operación híbrida','H03 H04 H05 H06 H07 H08 H09');
// JP desglosa la decisión 319 de E10. J1–J3 pertenecen al calendario de mensajería.
const jobs = pasos('E10 · Jobs de Plataforma');
jobs('JP0','Inventario estático por módulo, frecuencia y efecto','T22 J3',verificada);
jobs('JP1','Acordar operaciones por tarea y validar los cambios de diseño','JP0');
jobs('JP2','Cerrar el contrato de tareas, permisos y persistencia · K1','JP1 K1',pendiente,[],'10-tareas-de-plataforma');
jobs('JP3','Aplicar políticas al calendario por evento · B13','JP2');
jobs('JP4','Ejecución manual, historial y auditoría · B13','JP3');
jobs('JP5','Listado, horario e historial de Plataforma · F8','JP2');
jobs('JP6','Probar concurrencia, recuperación y consumo local','JP4 JP5');
jobs('JP7','Documentación, QA y cierre local · B5 y F4','JP6');
jobs('319','Tareas de Plataforma · validar convivencia con B6 antes de I1','JP7 CONTINUIDAD');
op('I1','Operación y pruebas en destino','H10 BORDE 319 META AZURE',externa,[654,854]);
op('I2','Reversión y verificación en destino','I1',externa);
op('E10','Cierre de operación','I2 E10-PLAN');
const ms = pasos('Módulos y suscripciones');
ms('MS-K0','Comprobaciones técnicas por operación','INTEGRAL',pendiente,[],'ms-modulos-y-suscripciones','modulos-y-suscripciones');
ms('MS-K1','Preparación contractual','INTEGRAL');
ms('MP','Ciclo con cuenta de prueba autorizada','MS-K1',externa,[789]);
ms('MS-BASE','Derechos y precios sobre datos estables','MS-K0 MS-K1 H07 RABBIT',pendiente,[786]);
ms('MS-PEDIDO','Pedido y prueba única','MS-BASE',pendiente,[787]);
ms('MS-TOPES','Topes y excepciones','MS-BASE',pendiente,[788]);
ms('MS-PRUEBA','Suscripción y conciliación en Prueba','MP MS-PEDIDO MS-TOPES',pendiente,[790]);
ms('RETENCION','Definición de retención','',pendiente,[573]);
ms('MS-BAJA','Exportación y conservación','MS-BASE RETENCION',pendiente,[791]);
ms('WA-EMERGENCIA','Apagado de emergencia en trabajos sin sesión','',pendiente,[497]);
ms('323','Reactivación y revisión de mensajes','MS-BAJA MS-PRUEBA WA-EMERGENCIA',pendiente,[825]);
ms('MS','Verificación de Módulos sin cobro real','323');

const avisos = pasos('Centro de avisos');
const fases = [
  ['cimientos','Preparación, identidad y contratos','E10 MS'],
  ['bandeja','Bandeja e historial','N0'],
  ['escalamientos','Recordatorios y escalamientos','N1'],
  ['correo','Correo y resúmenes','N2'],
  ['politicas','Políticas y aprobaciones','N3'],
  ['plataforma','Comunicaciones de Plataforma','N4'],
  ['clientes','Clientes y consentimiento','N5'],
  ['whatsapp','WhatsApp y conversaciones','N6'],
  ['secuencias','Eventos y secuencias','N7'],
  ['asistente-mcp','Asistente y MCP','N8'],
  ['fuentes-externas','Fuentes externas con dobles si falta el conector','N9'],
  ['canales','Canales adicionales','N4 N6 N8'],
  ['operacion','Resultados y cierre integral','N9 N10 N11'],
];
fases.forEach(([tema,nombre,antes],i)=>{
  const clave = 'n'+i+'-'+tema;
  avisos('N'+i,nombre,antes,pendiente,[],clave,clave);
});

const soporte = pasos('Soporte');
soporte('S1','Alta y visibilidad','N12',pendiente,[811],'soporte','soporte');
soporte('S2','Conversación y recepción de novedades','S1',pendiente,[812]);
soporte('S3','Video y consentimiento','S2',pendiente,[813]);
soporte('S4','Similares y adhesiones','S3',pendiente,[814]);
soporte('S5','Clasificación interna','S4',pendiente,[815]);
soporte('S6','Resolución e incidentes','S5',pendiente,[816]);
soporte('S7','Canal y verificación integral','S6');

const fiscal = pasos('E26 e integraciones');
fiscal('E26-K1','Contrato y plan de carpetas','INTEGRAL');
fiscal('E26','Carpetas de formularios y catálogos','E26-K1 E10 MS',pendiente,[785],'26-carpetas','26-carpetas');
fiscal('191','Selección previa de catálogo','E10 MS',pendiente,[793]);
fiscal('253','Selección por inicial en WhatsApp','191',pendiente,[794]);
fiscal('ARCA1','Conexión de cada empresa','S7 E26',pendiente,[795]);
fiscal('ARCA2','Motor de documentos','E19 E21 E22 E26 191',pendiente,[796]);
fiscal('ARCA3','Factura C y nota de crédito','ARCA1 ARCA2',pendiente,[797]);
fiscal('ARCA4','Facturas A y B','ARCA3',pendiente,[798]);
fiscal('ARCA5','Identidad de Plataforma','ARCA1',pendiente,[799]);
fiscal('ARCA6','Delegación guiada','ARCA5',pendiente,[800]);
fiscal('ARCA7','Delegación automática con ADR','ARCA6',pendiente,[801]);
fiscal('FACTURA','Facturación de Plataforma','MS-PRUEBA ARCA3 ARCA5',pendiente,[802]);
fiscal('COBRO','Cobros reales autorizados','MS FACTURA',externa);
fiscal('INTEGRACIONES','Integraciones de la decisión 76','E26',pendiente,[805]);
const otros = pasos('Otros desarrollos');
otros('MARCA','Marca por organización','INTEGRAL',pendiente,[806]);
otros('CONSUMO','Consumo de WhatsApp','E10',pendiente,[807]);
otros('PASE','Migración de clientes y módulos en uso','E10 MS MARCA',pendiente,[808]);
otros('BOT','Bot de desarrollo','',curso,[809]);
otros('IA','Acciones de ABM y reportes semánticos','ACCIONES',pendiente,[334]);

const visual = pasos('Modernización visual');
// Solo es el estado de revisión de los lienzos. No acredita código ni modifica el orden funcional.
const familias = {V0:'Suscribirme',V1:'Módulos y suscripciones',V2A:'Usuarios y roles',
  V2B:'Empresas y organizaciones',V2C:'Configuración y auditoría',V2D:'Plataforma y legales',
  V2E:'Inicio, navegación y avisos',V2F:'WhatsApp de Plataforma',V2G:'Asistente y campana',
  V3A:'WhatsApp, Mensajes y Asistente',V3B:'Notificaciones N1–N3'};
for (const [id,nombre] of Object.entries(familias)) visual(id,'Diseño aprobado · '+nombre,'',verificada);
visual('V3C','Diseño aprobado · Notificaciones N4–N6','V3B',verificada);
visual('V3D','Diseño aprobado · Notificaciones N7–N9','V3C',verificada);
visual('V3-RESTO','Diseño aprobado · Notificaciones N10–N12 y Soporte','V3D',verificada);
visual('V4','Diseño aprobado · Formularios y biblioteca','V3-RESTO',verificada);
visual('V5','Diseño aprobado · Público, ingreso y cuenta','V4',verificada);
visual('V6','Diseño aprobado · Bases externas, MCP y proveedores','V5',verificada);
visual('V7A','Mapa y contratos de adopción documentados','V6',verificada);

const interfaz = pasos('Implementación del front');
interfaz('V7B','Usuarios de Organización y navegación de Plataforma','BASE12 V7A',curso,[],'v7b-usuarios','v7b-usuarios');

// V7C puede adoptar el piloto integrado. La prueba de lector en teléfono queda en V7B.
interfaz('V7B-INTEGRADO','Integración del piloto de Usuarios y su manual','BASE12 V7A',verificada);
interfaz('V7C','Accesos, empresas y organizaciones','V7B-INTEGRADO',codigo,[],'v7c-accesos','v7c-accesos');
// La integración se comprobó en #49 y #140. Se conserva la prueba física pendiente en V7C.
interfaz('V7C-INTEGRADO','Integración de Accesos y su manual','V7B-INTEGRADO',verificada);
interfaz('V7D','Inicio, configuración y gestión','V7C-INTEGRADO',codigo,[],'v7d-inicio-configuracion','v7d-inicio-configuracion');
// #63 y #171 integraron Inicio y su manual. El dispositivo físico sigue diferido.
interfaz('V7D-INTEGRADO','Integración de Inicio y su manual','V7C-INTEGRADO',verificada);
interfaz('V7E','Identidad, cuenta y páginas públicas','V7D-INTEGRADO',codigo,[],'v7e-identidad-cuenta','v7e-identidad-cuenta');
// #66 y #176 integraron Identidad y cuenta. El control físico sigue diferido.
interfaz('V7E-INTEGRADO','Integración de Identidad y su manual','V7D-INTEGRADO',verificada);
interfaz('V7F','WhatsApp, Asistente e integraciones','V7E-INTEGRADO',curso,[],'v7f-comunicaciones','v7f-comunicaciones');
// Usa las listas compactas que #67 ya integró en WhatsApp. No espera las familias restantes de V7F.
interfaz('V7G','Formularios','V7E-INTEGRADO',curso,[],'v7g-formularios','v7g-formularios');

const piloto = pasos('IA por empresa · propuesta');
piloto('IA-DISENO','Revisar permisos de lectura, aislamiento y gasto','',curso);
piloto('IA-DAB','Contrastar DAB y D3 en el laboratorio aislado de SQL-K0','IA-DISENO T22 MCP');
piloto('IA-LECTURAS','Contrato de lecturas por empresa y definiciones revisadas','IA-DAB SQL-K1 H01 H07');
piloto('IA-ROUTER','Validación separada de privacidad, calidad, costo y residencia de OpenRouter','IA-DISENO');
piloto('IA-REAL','Piloto real con autorización y presupuesto','IA-ROUTER IA-LECTURAS',externa);

const docs = pasos('Documentación');
docs('MINT','Revisar manual, QA y navegación contra los dos repos','',curso);
docs('MINT-QA','Validar sitio, enlaces y recorridos de las páginas actualizadas','MINT');
docs('MINT-PUB','Publicación autorizada y comprobación del sitio','MINT-QA',externa);

export const programa = filas;

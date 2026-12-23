# V7E · Identidad, cuenta y páginas públicas

_Fecha de origen · 2026-12-23_

**Estado:** en curso · adopción progresiva de la decisión 332 sobre el producto vigente. El control físico anterior sigue diferido.

**Spec:** [Alcance, matriz y pruebas](spec.md)

## Forma de trabajo

La tabla E de V7A ordena 38 parejas y sus variantes. Verificar cada diferencia contra el código antes de cambiarlo. Un paso de un formulario comparte el marco con los demás. Evitar otra implementación por ancho o marca. Para cada cambio, prueba de conducta, compilación y comparación en navegador. La integración la coordina el punto 5.

| Tarea | Alcance | Estado |
|---|---|---|
| K0 y K1 | Inventario, dependencia y contrato vigente | Cotejados con V7D integrado. Sin cambios de contrato |
| B1 | Manual y contraste con servidor por entrega | Manual y capturas actualizados. Revisión e integración pendientes |
| F1 | E01–E09 · Marco de ingreso, código, segundo factor y sesión | Implementado. Ingreso y segundo factor con servidor. Retorno de Google simulado |
| F2 | E10–E19 · Registro y recuperación | Implementado. Alta personal y de organización y recuperación con servidor |
| F3 | E20–E24 · Invitación, términos y enlaces | Implementado. Invitación con servidor. Versiones y otros perfiles simulados |
| F4 | E25–E30 y E38 · Inicio personal, métodos, baja y preferencias | Implementado. Verificación de correo y cancelación de baja con servidor. Zona y perfiles simulados |
| F5 | E31–E33 · Navegación personal y avisos | Implementado. Avisos y regreso a Mi cuenta con servidor. Sin cambios del Asistente |
| F6 | E34–E37 · Sitio público y directorio | Implementado. Portada, búsqueda y regreso desde Privacidad con servidor. Subdominio con datos simulados |

## Contrato

### K0 · Dependencias y alternativas

Comprobar la integración de V7D y su manual. Resolver el plan y la spec desde el conductor con la prueba de bloqueo por integración ausente. Mantener el control físico separado. Usar el catálogo de marcas y AuthLayout para no crear formularios alternativos que pierdan el estado del desafío. Revisar antes de tocar cualquier anfitrión del Asistente con el responsable del punto 10.

### K1 · Operaciones autorizadas (R)

Comparar la [matriz](spec.md#matriz-por-operación) con las rutas del front y clientes existentes. Sin cambios de API, de generación de contrato, de configuración o de claves. Conservar los mensajes traducidos, estados de espera y errores del servicio. Comprobar el regreso desde códigos vencidos, invitaciones y términos sin ejecutar otra vez la mutación.

## Back

### B1 · Manual y verificación (R)

Contrastar con las fichas de Identidad, Personal y Sitio público. Verificar las guías de identidad y las páginas públicas que cambien. Actualizar sus imágenes y la sección Para probar con acciones y resultados observables en ambos tamaños. Comprobar impacto, validación y enlaces de Mintlify antes de enviar. Solo datos ficticios, buzón local y canales simulados cuando no haya un canal de prueba. No modificar servicios.

## Front

### F1 · Acceso y sesión (R)

Usar AuthLayout.tsx, BrandSelector, LoginPage, AccessTabs, AuthCodeStep, PlatformFactorStep, CallbackPage y SessionStatusPage. Verificar con AuthLayout.test.tsx, LoginPage.test.tsx y PlatformFactor.test.tsx. Contrastar el paisaje de Genérico, las portadas de las otras marcas, el ancho útil de la columna, el orden de tabulación y el foco al cambiar de paso. Probar traducción extensa, error visible, canal no disponible y retorno desde segundo factor sin mostrar secretos.

### F2 · Registro y recuperación (R)

Reutilizar el marco de F1 y los clientes de SignupPage, BusinessSignupPage y RecoverAccountPage. Comprobar sus pruebas y los estados del contacto anterior y nuevo. Distinguir invitación, verificación, alta pendiente y recepción de pedido. El reenvío respeta la espera informada y no cambia el destinatario sin volver al paso anterior.

### F3 · Invitaciones y accesos (R)

Partir de InvitationPage, AcceptTermsPage, OtherAccessPage y OrganizationUnavailablePage. Verificar cuenta distinta, invitación vencida, sustitución de versión, organización suspendida y regreso a cada acceso. Una lectura de documento no registra consentimiento. No ofrecer navegación de Plataforma al público.

### F4 · Cuenta y perfil personal (R)

Revisar PersonalHomePage y AccountPage y sus componentes. Aplicar el criterio de Usuarios a los métodos de ingreso. Evitar acciones duplicadas y conservar en el detalle solo datos autorizados. Probar verificación, último método, método administrado, chat sin acceso, cambio de idioma y zona, cancelación y borrado programado. Excluir la exportación prevista en E26.

### F5 · Continuidad personal (R)

Reutilizar PrivateLayoutFrame, los enlaces de perfil, el anfitrión personal y la campana ya integrada. No alterar las funciones del Asistente ni el canal de mensajería. Probar perfil sin empresa, empresa suspendida, aviso retirado y regreso con el perfil correspondiente. No repetir los casos de campana ya acreditados sin un cambio que los afecte.

### F6 · Público (R)

Comparar LandingPage, DirectoryPage, la página publicada y LegalDocumentPage. Conservar las dos acciones principales en el primer encuadre del teléfono. Verificar en el host correcto búsqueda, paginación, datos publicados, regreso desde Privacidad y ausencia de publicación. No acceder a DNS ni a proveedores reales.

## IA, reportes y MCP de la etapa

Conservar las facultades actuales y las exclusiones de Identidad. El formato visual no registra herramientas ni habilita acceso delegado a desafíos o credenciales.

## Revisión y cierre

Controlar en cada entrega desbordes, contraste, ayudas, doble clic, destino autorizado, regreso y datos obsoletos. Distinguir las lecturas de servidor de los casos sintéticos. El responsable de coordinación revisa, publica e integra tras los controles del conjunto.

## Verificación de la etapa v7e-identidad-cuenta

Contrato, galería de los cambios y recorridos locales en 1440 y 390. Contrastar Genérico, Nexobyte, Tower Travel y Del Sud también a 320 y 768, con comprobación del corte en 767. Español e inglés, foco y teclado. Mantener aparte lector real, zoom nativo y teléfono físico.

## Relación con otras etapas

Usa V7D integrado. E31 no adelanta V7F ni cambios del punto 10. Los avisos se limitan a la funcionalidad actual. V7G conserva las carpetas en E26 y V7H verifica el conjunto.

## Cambios al contrato

Ninguno.

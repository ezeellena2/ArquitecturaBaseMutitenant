# ADR 0078 · Avisos en vivo por SSE entre copias con respaldo sin Redis y retiro de sondeos del front

**Estado:** aceptada el 2026-12-08 por el usuario (`KAN-474`). **Código listo el 2026-12-09** en la Parte 3 previa a la E18. La [spec](../plans/formularios/rendimiento-y-avisos-sse.md) detalla el alcance y el [backlog](../backlog.md#verificación-de-la-etapa-2026-12-08-rendimiento-y-avisos-sse) conserva la verificación operativa.

## Contexto

- El front acumuló siete sondeos por reloj (`refetchInterval` de `1 s` a `30 s`) en WhatsApp de organización, Plataforma y espacio personal, en la reconciliación de turnos del Asistente y en el seguimiento de publicaciones de Formularios, además de no actualizar en vivo la campana entre pestañas o réplicas.
- Con decenas de operadores y miembros con pestañas abiertas, esos sondeos generan tráfico HTTP y consultas constantes en reposo aunque no haya cambios.
- La Api corre en varias copias detrás de balanceador y debe seguir funcionando cuando Redis no responde ([ADR 0058](0058-sin-redis-la-copia-sigue-en-el-trafico.md)), sin exponer tokens en URLs ni filtrar datos entre organizaciones, empresas o permisos quitados en vivo.

## Decisión

- **Un canal SSE autenticado por sesión activa:** `GET /api/live-notices` para los accesos `consumer` y `business` (con el bearer token en memoria enviado por `fetch` streaming, nunca `EventSource` con token en query string) y su par para `platform` con la cookie de sesión de Plataforma.
- **Publicación solo después del commit y sin datos personales:** los servicios registran avisos livianos en `ILiveNoticeOutbox` y se publican recién tras el commit de `IUnitOfWork` sobre Redis Pub/Sub particionado por alcance (`mt:live:t:{tenantId}`, `mt:live:u:{userId}`, `mt:live:p`). El sobre lleva solo tema, identificador opaco y `companyId` opcional: nunca nombres, textos, teléfonos ni correos; el cliente invalida la query de TanStack Query y relee por su ruta autorizada de siempre.
- **Autorización viva en el servidor:** antes de entregar un aviso a una conexión abierta, la Api verifica `(Access, TenantId, CompanyId)` y los permisos efectivos vigentes (desde `SharedCache`), cerrando el stream si la sesión, la membresía o la organización dejaron de ser válidas.
- **Respaldo automático sin Redis (`ADR 0058`):** mientras Redis está sano solo viajan avisos reales y un comentario de latido espaciado; únicamente cuando la suscripción a Redis cae o no está disponible, el servidor emite `event: resync` cada `30 s` para que las pantallas refresquen sus raíces activas sin volver a instalar `refetchInterval` fijos en los componentes.
- **Retiro total de sondeos por reloj:** se eliminan los siete `refetchInterval` existentes en `src/`, se conecta la campana y la guarda `datos-y-api-guard.test.ts` fija el techo de `refetchInterval` en `0`.

## Consecuencias

- **Back:** endpoints SSE, `ILiveNoticeOutbox` post-commit, suscriptor único de Redis Pub/Sub por réplica con multiplexación en memoria a las conexiones locales y prefijo de aplicación y ambiente. Los avisos del mismo tema y alcance se agrupan dentro de la transacción. El stream revalida antes de enviar avisos y latidos. Una interrupción recuperada de Redis vuelve a abrir el stream y refresca las consultas activas, incluso si ocurrió entre latidos. Respaldo `event: resync` a `30 s` sin Redis y `LiveNoticesMultiCopyTests`.
- **Front:** cliente SSE único en `shared/api/` atado al ciclo de vida del acceso y organización (`queryClient.clear()` reconecta el alcance), retiro de los 7 `refetchInterval`, actualización en vivo de la campana y techo `0` en `datos-y-api-guard.test.ts`.
- **Estándar:** adopta `P18` en [estandares.md](../architecture/estandares.md) usando SSE + Redis Pub/Sub en lugar de SignalR.

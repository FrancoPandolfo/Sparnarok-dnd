# Sparnarok: The Architect's Codex — Agent Workspace Rules

Este repositorio sigue las reglas completas definidas en `.agent-rules.md` y `.cursorrules`. Adicionalmente, para todos los planes, features y fixes futuros aplican obligatoriamente las siguientes directivas:

## Flujo de Trabajo Obligatorio: Planificar Antes de Implementar
Ante cualquier pedido de feature, mejora o cambio no trivial:
1. **No comenzar a editar código directamente.**
2. **Presentar primero un plan detallado** (alcance, arquitectura backend/frontend, UX, seguridad, performance y estrategia de tests) para confirmar que se entendió bien el requerimiento y permitir que el usuario lo revise, modifique o agregue alcance.
3. **Esperar aprobación explícita del usuario** antes de crear/modificar archivos de código.

## Manejo de Errores y Resiliencia en Todo Plan y Feature (ADR-0021)
Al diseñar cualquier plan o implementar un feature/fix, **siempre** incluir explícitamente:

1. **Backend HTTP (.NET 10):**
   - Respuestas de error uniformes RFC 7807 (`ProblemDetails` / `ValidationProblemDetails`) con `correlationId`, usando `ControllerLocalizationExtensions` y `GlobalExceptionHandler`.
   - Validadores FluentValidation localizados (`IStringLocalizer<SharedResource>` con paridad exacta en `SharedResource.resx`, `.es.resx` y `.en.resx`).
   - Propagación de `CancellationToken` y mapeo explícito de fallos de servicios externos (`UpstreamServiceException` 502/503) sin tragar excepciones.
2. **Backend SignalR (`LiveCombatHub` / `StashHub`):**
   - Lanzar `HubException` estructurados (`[CODE] mensaje localizado`) en lugar de retornos o no-ops silenciosos; nunca exponer métodos internos como `public` en un `Hub`.
3. **Frontend (React + TypeScript):**
   - Prohibido `catch` silenciosos, promesas `async` sin `try/catch`, y diálogos nativos `window.alert`/`window.confirm`.
   - Usar `fetchWithTimeout`, `safeLocalStorage*`, `getLocalizedErrorMessage`, `ToastProvider`/`ConfirmProvider`, estados de error inline con botón **Reintentar** y `AppErrorBoundary` en vistas/modales.
4. **Tests e I18N:**
   - Todo feature/fix debe probar también sus caminos de error (unitarios, integración y/o E2E Playwright) y mantener paridad `es`/`en` en backend y frontend (`i18nParity.test.ts`).

## Seguridad, Performance y Estándares de Auditoría
Directivas obligatorias incorporadas tras las auditorías de seguridad, rendimiento, UX y cobertura:

1. **Seguridad REST, MCP y Rate Limiting (Fail-Closed):**
   - Todo endpoint REST nuevo debe mapearse explícitamente en `PatRestScopeEnforcementMiddleware` y cubrirse en `PatRestScopeEnforcementMiddlewareTests`.
   - Endpoints públicos sensibles (auth, invitaciones, ingesta masiva) deben declarar `[EnableRateLimiting(...)]` (ej. `AuthPerIp` o `BulkImportPerUser`).
   - Toda herramienta MCP nueva debe tener test de integración JSON-RPC contra `/mcp` verificando tanto el camino feliz como el rechazo por scope insuficiente (`codex:read` vs `*:write`).
2. **Performance EF Core y Memoria en Backend:**
   - Consultas de solo lectura siempre con `.AsNoTracking()`.
   - Consultas con múltiples `.Include()` de colecciones siempre con `.AsSplitQuery()` para evitar explosión cartesiana.
   - Prohibido cargar grafos completos (ej. `GetAllByUserIdAsync`) para validar permisos o membresías: usar consultas SQL proyectadas con `.AsNoTracking().AnyAsync(...)`.
   - Todo estado en memoria de larga duración debe contar con TTL y limpieza periódica vía `BackgroundService`.
3. **Performance Frontend (Code Splitting):**
   - Toda vista secundaria o modal pesado nuevo debe cargarse con `React.lazy()` + `<Suspense>` y render condicional (`{isOpen && ...}`), manteniendo el chunk inicial `index.js` por debajo de `350 kB`.
4. **Accesibilidad, Testing y Responsividad:**
   - Todo botón de icono o cierre de modal (`.modal-close-btn`) debe llevar `aria-label` localizado (`t('common.close', 'Cerrar')`).
   - Envolver `AppErrorBoundary` a nivel de vista/modal raíz (`App.tsx`, `LiveSessionModal.tsx`), evitando importarlo dentro de subcomponentes testeados de forma aislada en Vitest con `defaultValue`.
   - Toda vista o modal nuevo debe incluirse en la auditoría responsive Playwright (`390×844` y `768×1024`) garantizando `scrollWidth <= clientWidth`.
5. **Higiene de Dependencias:**
   - Al agregar/actualizar paquetes o cerrar un hito, validar `0` vulnerabilidades con `dotnet list Sparnarok.slnx package --vulnerable --include-transitive` y `npm audit`.

# Sparnarok: The Architect's Codex — Agent Workspace Rules

Este repositorio sigue las reglas completas definidas en `.agent-rules.md` y `.cursorrules`. Adicionalmente, para todos los planes, features y fixes futuros aplica obligatoriamente la siguiente directiva:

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

# ADR-0021: Manejo Global de Errores (ProblemDetails RFC 7807, HubException, ErrorBoundary y Resiliencia en UI)

- **Estado:** Aceptado
- **Fecha:** 2026-12-11
- **Contexto:** Fase 12 — Arquitectura Global de Manejo de Errores y Resiliencia

## Contexto y Problema

Antes de la Fase 12, el manejo de errores en el ecosistema Sparnarok presentaba inconsistencias y fallos silenciosos en varias capas:

1. **Backend HTTP:** No existía un `IExceptionHandler` centralizado; excepciones inesperadas podían producir respuestas `500` crudas sin `correlationId`, algunos endpoints devolvían objetos anónimos `{ message = ... }` en lugar de `ProblemDetails` RFC 7807, fallos de upstream en Open5e devolvían `200 OK` con `ex.Message`, y ciertos `catch` vacíos ocultaban problemas de conectividad o deserialización.
2. **Backend SignalR:** Múltiples métodos de `LiveCombatHub` y `StashHub` ejecutaban `return;` silencioso ante falta de autorización, payloads inválidos o entidades inexistentes, y `PersistCombatStateAsync` tragaba excepciones de base de datos sin notificar al cliente.
3. **Validación de entrada y caché:** Faltaban límites de longitud/tamaño en campos clave (`AuthController.Register`, `UsersController.UpdateProfile`, `PartiesController.JoinByToken`, notas de sesión, CSVs y `limit` de Open5e), validación sintáctica de `DamageFormula` vía `DiceRoller`, verificación de membresía de `AssignedCreatureId`, y `Dnd5eApiClient` cacheaba listas vacías sin `SizeLimit`.
4. **Frontend React:** Faltaban `ErrorBoundary`, un sistema de notificaciones (`Toast`) y confirmaciones accesibles (`ConfirmDialog`) que reemplazaran `alert()` y `window.confirm()`, un interceptor global para sesiones expiradas (`401 Unauthorized`), parseo unificado de `ProblemDetails` con `correlationId`, y un indicador real del estado de conexión SignalR con reconexión manual.

## Decisión

1. **Contrato RFC 7807 centralizado en Backend (`GlobalExceptionHandler : IExceptionHandler`):**
   - Se registra `AddProblemDetails()` (inyectando `correlationId` en todas las respuestas `ProblemDetails`) y `AddExceptionHandler<GlobalExceptionHandler>()` ejecutado después de `CorrelationAndSecurityHeadersMiddleware` y `UseRequestLocalization`.
   - Mapeo determinista y localizado (`SharedResource*.resx` en `es`/`en`) con `extensions["correlationId"]` y `extensions["errorCode"]`:
     - `ArgumentException` / `FormatException` → `400 Bad Request` (`BAD_REQUEST`)
     - `UnauthorizedAccessException` → `403 Forbidden` (`FORBIDDEN`)
     - `KeyNotFoundException` → `404 Not Found` (`NOT_FOUND`)
     - `DbUpdateConcurrencyException` → `409 Conflict` (`CONCURRENCY_CONFLICT`)
     - Violación de índice único (`23505` Npgsql / `UNIQUE constraint failed` SQLite) → `409 Conflict` (`DUPLICATE_CONFLICT`)
     - `UpstreamServiceException` → `502 Bad Gateway` / `503 Service Unavailable` (`UPSTREAM_UNAVAILABLE` / `UPSTREAM_TIMEOUT`)
     - `BadHttpRequestException` (incl. `413 Payload Too Large`) → código correspondiente (`PAYLOAD_TOO_LARGE` / `BAD_REQUEST`)
     - Excepciones no controladas → `500 Internal Server Error` (`INTERNAL_ERROR`) con mensaje genérico localizado en Producción (sin filtrar stack traces ni `ex.Message`).
   - Fail-fast en Producción si fallan las migraciones al arrancar la aplicación (`Program.cs`).
2. **Errores explícitos en SignalR (`HubException`):**
   - `LiveCombatHub` y `StashHub` reemplazan los retornos silenciosos por `throw new HubException("[CODE] <mensaje localizado>")` y propagan fallos de persistencia (`[PERSISTENCE_ERROR]`).
3. **Validaciones de entrada y caché acotado:**
   - Validación de `DamageFormula` mediante `DiceRoller.IsValidFormula(...)` en `CreateActionRequestValidator` y `CreateCustomHeroRequestValidator` (cuando no se usa `ExpectedDpr`), límites de longitud en registro, perfil, onboarding y notas (`100_000` chars), `[RequestSizeLimit(5 MB)]` en CSV, rango `1..200` en Open5e sync, validación de pertenencia de `AssignedCreatureId` a la Party y `IMemoryCache` con `SizeLimit = 2048` sin cachear catálogos vacíos tras fallos externos.
4. **Resiliencia en Frontend React:**
   - `AppErrorBoundary` envolviendo la aplicación raíz y cada vista/modal principal (`BestiaryView`, `CombatSimulatorView`, `LiveSessionModal`, `PartyStashModal`), temado para Dark y Parchment.
   - `ToastProvider` y `ConfirmProvider` / `ConfirmDialog` accesibles (`role="alertdialog"`, tecla `Escape`), erradicando todos los `alert()` y `window.confirm()`, incorporando confirmación en `PartyXpPanel.handleResetXp` y alerta de cambios sin guardar en `SessionNotesEditor`.
   - `parseApiError()` en `apiClient.ts` parseando `ProblemDetails` y `ValidationProblemDetails` (incluyendo `correlationId` y `errorCode`), evitando confundir `502`/`503`/`504` con modo offline, e interceptor global `401 Unauthorized` que purga credenciales, detiene hubs SignalR, muestra toast localizado y abre `AuthModal`.
   - Estado real de conexión SignalR (`connected` | `reconnecting` | `disconnected` | `offline-local`) expuesto en `liveCombatHubService` y `stashHubService`, renderizado con botón manual de reconexión en `LiveSessionModal` y `PartyStashModal`.

## Consecuencias

- **Positivas:** Contrato uniforme y diagnosticable (`correlationId` + `errorCode`) extremo a extremo, cero fallos silenciosos en SignalR ni en acciones del Stash/Notas/Combate, experiencia accesible sin diálogos bloqueantes del navegador y recuperación limpia ante crashes de UI o sesiones vencidas.
- **Compensaciones:** Los clientes de SignalR deben manejar rechazos `HubException` en invocaciones no autorizadas (en lugar de esperar un no-op silencioso), lo cual ya queda cubierto con toasts en la capa React y verificado en las suites de pruebas.

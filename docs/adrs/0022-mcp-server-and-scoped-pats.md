# ADR-0022: Servidor MCP Nativo en .NET 10 y Personal Access Tokens con Scopes Granulares

## Estado
Aceptado

## Contexto
Los Dungeon Masters, jugadores y administradores de **Sparnarok: The Architect's Codex** desean interactuar con el Códice directamente desde asistentes de IA compatibles con el **Model Context Protocol (MCP)** (Antigravity, Claude Desktop, Cursor, Gemini CLI, VS Code) para:
- Cargar bestias/criaturas, armas y armaduras (individualmente o por lotes) desde texto o PDFs.
- Crear, leer, buscar y anexar **notas privadas de sesión** en Markdown sin pasar manualmente por la interfaz web.
- Armar encuentros, gestionar el **Party Stash** (con actualización en vivo por SignalR) y ejecutar simulaciones de Montecarlo para balancear combates.

Al mismo tiempo, no es seguro ni práctico pegar contraseñas ni JWTs de sesión interactivos en archivos locales de configuración `mcp.json`.

## Decisión

1. **Servidor MCP embebido en `Sparnarok.Api` (`ModelContextProtocol.AspNetCore` sobre .NET 10):**
   - Expuesto mediante transporte **Streamable HTTP** en modo **stateless** (`options.Stateless = true`) en la ruta `POST /mcp`, protegido por `.RequireAuthorization()` y `.RequireRateLimiting("McpPerToken")`.
   - Clientes MCP que solo soporten transporte `stdio` pueden conectarse sin infraestructura adicional mediante `npx -y mcp-remote <url>/mcp --header "Authorization: Bearer spk_live_..."`.
   - Se reutilizan directamente los repositorios EF Core, validadores FluentValidation, `IStringLocalizer<SharedResource>`, políticas `AdminOnly`, aislamiento RLS por usuario/Party y notificaciones SignalR (`IStashNotificationService`), sin duplicar DTOs ni pagar un segundo servicio de hosting.

2. **Personal Access Tokens (PAT) con Scopes Granulares y Autenticación Dual:**
   - Entidad `UserApiToken` persistida en PostgreSQL (`UserApiTokens`) almacenando únicamente `TokenPrefix` (primeros 16 caracteres) y `TokenHash` (SHA-256 hexadecimal en minúsculas). El secreto (`spk_live_...`, 256 bits de entropía criptográfica) se devuelve una única vez en `POST /api/v1/tokens`.
   - Validación en tiempo constante (`CryptographicOperations.FixedTimeEquals`), expiración opcional, revocación inmediata y verificación en tiempo real del rol `Admin` (`IJwtTokenService.IsAdminEmail`).
   - `PolicyScheme` dual (`JwtOrApiToken`) en `Program.cs` que enruta `Bearer spk_live_...` hacia `ApiTokenAuthenticationHandler` manteniendo intactos `JwtBearer` y SignalR.
   - Por seguridad, la gestión de PATs (`GET/POST/DELETE /api/v1/tokens`) exige una sesión JWT interactiva (rechaza PATs con `403 Forbidden`).

3. **Catálogo de 8 Scopes y 3 Primitivas MCP:**
   - Scopes: `codex:read`, `bestiary:write`, `catalog:admin` (exclusivo Admin), `notes:read`, `notes:write`, `parties:read`, `parties:write`, `simulation:run`.
   - 26 **Tools** (`BestiaryMcpTools`, `CatalogMcpTools`, `SessionNotesMcpTools`, `PartyAndSimulationMcpTools`), 5 **Resources** (`sparnarok://me`, `sparnarok://parties`, `sparnarok://party/{partyId}/notes`, `sparnarok://party/{partyId}/stash`, `sparnarok://bestiary/summary`) y 3 **Prompts** (`import_monsters_from_text`, `summarize_session_to_note`, `design_balanced_encounter`).

4. **Resiliencia, Rate Limiting y Manejo de Errores (ADR-0021):**
   - `McpToolExecutionHelper` unifica verificación de identidad/scopes, propagación de `CancellationToken`, trazabilidad con `correlationId`, logs estructurados de invocación/duración y sobres de error JSON (`IsError = true`, `code`, `message`, `correlationId`, `validationErrors`) sin exponer stack traces.
   - Rate limiter particionado por `TokenId` (60 req/min por defecto, configurable vía `Mcp:RateLimitPermitLimit` y `Mcp:RateLimitWindowSeconds`) devolviendo `429 Too Many Requests` con `Retry-After` y `ProblemDetails` RFC 7807.
   - Tope seguro de 5.000 iteraciones en `run_montecarlo_simulation`, lotes acotados (100 criaturas / 200 armas o armaduras) y confirmación explícita `confirm=true` para borrado de notas.

## Consecuencias
- **Positivas:** Integración nativa con clientes MCP modernos, seguridad por mínimo privilegio, revocación instantánea desde la UI (`UserProfileModal`), costo de despliegue cero y cobertura integral de tests unitarios, integración JSON-RPC y E2E Playwright.
- **Compensaciones:** Los tokens PAT requieren una consulta indexada por `TokenHash` en cada llamada (mitigada por índice único en PostgreSQL y actualización amortiguada de `LastUsedAtUtc` cada 1 minuto).

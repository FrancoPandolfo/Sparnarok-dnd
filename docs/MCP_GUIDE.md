# Guía de Uso: Servidor MCP de Sparnarok (`sparnarok-mcp`)

Sparnarok expone un servidor **Model Context Protocol (MCP)** sobre **Streamable HTTP** en `/mcp` para que puedas cargar bestias, armas, armaduras, gestionar tus notas privadas de sesión, administrar el Party Stash y ejecutar simulaciones de Montecarlo directamente desde tu asistente de IA.

- **Endpoint Producción:** `https://sparnarok-dnd.onrender.com/mcp`
- **Endpoint Desarrollo Local:** `http://localhost:5000/mcp` *(o el puerto configurado de `Sparnarok.Api`)*

---

## 1. Generar tu Personal Access Token (`spk_live_...`)

1. Inicia sesión en la interfaz web de Sparnarok.
2. Haz clic en **👤 Mi Perfil** en la barra superior.
3. Abre la pestaña **🔌 Integración MCP (API Tokens)**.
4. Elige un nombre descriptivo (ej. `Antigravity Laptop`), selecciona la expiración y marca únicamente los **scopes** que necesites.
5. Pulsa **+ Generar Token MCP** y copia el secreto (`spk_live_...`) inmediatamente — por seguridad **solo se muestra una vez**.
6. Puedes revocar cualquier token en cualquier momento con efecto inmediato.

---

## 2. Configurar tu Cliente MCP

### Opción A — Streamable HTTP (Antigravity, Cursor, VS Code, clientes MCP 2025+)

```json
{
  "mcpServers": {
    "sparnarok": {
      "url": "https://sparnarok-dnd.onrender.com/mcp",
      "headers": {
        "Authorization": "Bearer spk_live_TU_TOKEN_AQUI"
      }
    }
  }
}
```

### Opción B — Puente `stdio` con `mcp-remote` (Claude Desktop, Gemini CLI u otros hosts `stdio`)

```json
{
  "mcpServers": {
    "sparnarok": {
      "command": "npx",
      "args": [
        "-y",
        "mcp-remote",
        "https://sparnarok-dnd.onrender.com/mcp",
        "--header",
        "Authorization: Bearer spk_live_TU_TOKEN_AQUI"
      ]
    }
  }
}
```

*(En la pestaña **Integración MCP** de tu perfil tienes ambos bloques listos para copiar con tu token ya insertado.)*

---

## 3. Permisos (Scopes) Disponibles

| Scope | Elegibilidad | Capacidades |
| :--- | :--- | :--- |
| `codex:read` | Todos | Consultar bestiario, armas, armaduras y maestrías D&D 2024 |
| `bestiary:write` | Todos | Crear criaturas propias, agregar acciones, equipar armadura/escudo y crear héroes custom |
| `catalog:admin` | **Solo Admin** | Bulk upsert de bestias globales, armas, armaduras y sincronización Open5e |
| `notes:read` | Miembro de Party | Listar, buscar y leer **tus propias** notas privadas de sesión |
| `notes:write` | Miembro de Party | Crear, editar, anexar (`append`) y eliminar **tus propias** notas privadas |
| `parties:read` | Miembro de Party | Ver tus Partys, encuentros y el Party Stash |
| `parties:write` | Miembro / DM | Crear encuentros, agregar botín al Stash (con SignalR en vivo) y actualizar fondos (solo DM) |
| `simulation:run` | Todos | Ejecutar simulaciones de combate de Montecarlo (hasta 5.000 iteraciones vía MCP) |

---

## 4. Catálogo de Herramientas, Resources y Prompts

### Tools (26)
- **Bestiario:** `search_creatures`, `get_creature`, `create_creature`, `bulk_upsert_creatures`, `add_creature_action`, `equip_creature`, `create_custom_hero`.
- **Catálogo y Reglas:** `list_weapons`, `list_armors`, `list_weapon_masteries`, `upsert_weapons`, `upsert_armors`, `sync_open5e_catalog`.
- **Notas Privadas:** `list_my_parties`, `list_session_notes`, `get_session_note`, `create_session_note`, `update_session_note`, `append_to_session_note`, `delete_session_note`.
- **Encuentros, Stash y Simulador:** `list_encounters`, `create_encounter`, `get_party_stash`, `add_stash_item`, `update_party_funds`, `run_montecarlo_simulation`.

### Resources (5)
- `sparnarok://me`
- `sparnarok://parties`
- `sparnarok://party/{partyId}/notes`
- `sparnarok://party/{partyId}/stash`
- `sparnarok://bestiary/summary`

### Prompts (3)
- `import_monsters_from_text`
- `summarize_session_to_note`
- `design_balanced_encounter`

---

## 5. Límites y Seguridad
- **Rate Limiting:** 60 solicitudes por minuto por token (configurable mediante `Mcp:RateLimitPermitLimit` y `Mcp:RateLimitWindowSeconds`). Al superarlo devuelve HTTP `429 Too Many Requests` con header `Retry-After` y `ProblemDetails` RFC 7807.
- **Aislamiento RLS:** Las notas privadas solo son accesibles por su propietario (`OwnerUserId`), incluso frente a otros miembros o el DM de la misma Party.
- **No auto-escalación:** Un PAT no puede consultar, emitir ni revocar otros PATs (`403 Forbidden`).
